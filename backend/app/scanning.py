"""Measured 3D scanning from Quest passthrough photos (photogrammetry).

Owner, 2026-12-08: "I would prefer models be very accurate so we can design around them in CAD" and "please build
something using Quest photogrammetry as you recommend". Unlike the generative fallback (Meshy), this measures the
object: the headset walks around it taking photos and records where its camera was for each one; COLMAP on this PC
reconstructs the surface from the photos; the reconstruction is then fitted to the headset's own camera positions
(a similarity transform, so true scale and position come from the headset's tracking, not a guess), cropped to the
object, the table under it removed, and returned as a mesh in the headset's room coordinates, so it lands on the
real object. The fit's residual is reported as the pose agreement, a direct check on scale and alignment.

Frames: JPEG + camera position (Unity world, metres) + rotation (x, y, z, w) + pinhole intrinsics in pixels for the
uploaded image (top-left origin). Unity is left-handed (x right, y up, z forward); reconstruction works in a
right-handed frame with z flipped, and glTF output is (-x, y, z) of Unity, which glTFast maps back to Unity.
"""
from __future__ import annotations

import base64
import json
import logging
import math
import os
import re
import shutil
import subprocess
import threading
import time
import uuid
import warnings
from pathlib import Path

import numpy as np
from fastapi import APIRouter, HTTPException
from fastapi.responses import Response
from pydantic import BaseModel, Field

log = logging.getLogger("parametricvr.scanning")
router = APIRouter(prefix="/scans", tags=["Photogrammetry scanning"])
ROOT = Path(__file__).resolve().parent.parent / "output" / "scans"
LOCK = threading.RLock()
MAX_FRAMES = 160
MIN_FRAMES = 12
AZIMUTH_BINS = 12
WORKERS: dict[str, threading.Thread] = {}
STOPS: set[str] = set()
# Poisson depth, image size for dense matching, and how many neighbouring photos / refinement rounds each depth map
# uses. COLMAP's own default (20 photos, 5 rounds) took 21 minutes for 40 photos on an RTX 3060 (2026-12-09).
QUALITY = {
    "fast": {"depth": 10, "size": 960, "features": 6000, "sources": 8, "iterations": 3},
    "detailed": {"depth": 11, "size": 1280, "features": 8192, "sources": 12, "iterations": 5},
}


def colmap_path() -> str | None:
    """colmap.exe itself, not the COLMAP.bat wrapper: cmd.exe mis-parses the wrapper's arguments when a path has
    spaces (this checkout is under "C:\\Python Code"). colmap_env() supplies what the wrapper would set."""
    configured = os.environ.get("COLMAP_PATH")
    for candidate in ([configured] if configured else []) + [r"C:\Tools\colmap\bin\colmap.exe", shutil.which("colmap") or ""]:
        if not candidate:
            continue
        path = Path(candidate)
        if path.suffix.lower() == ".bat" and (path.parent / "bin" / "colmap.exe").exists():
            path = path.parent / "bin" / "colmap.exe"
        if path.exists():
            return str(path)
    return None


def colmap_env(exe: str) -> dict:
    env = dict(os.environ)
    bin_dir = Path(exe).parent
    plugins = bin_dir.parent / "plugins"
    env["PATH"] = str(bin_dir) + os.pathsep + env.get("PATH", "")
    if plugins.exists():
        env["QT_PLUGIN_PATH"] = str(plugins) + os.pathsep + env.get("QT_PLUGIN_PATH", "")
    return env


# ------------------------------------------------------------------ storage
def folder(scan_id: str) -> Path:
    if not re.fullmatch(r"[a-f0-9]{32}", scan_id or ""):
        raise HTTPException(404, "Unknown scan")
    return ROOT / scan_id


def read(scan_id: str) -> dict:
    path = folder(scan_id) / "scan.json"
    if not path.exists():
        raise HTTPException(404, "Unknown scan")
    return json.loads(path.read_text(encoding="utf-8"))


def write(scan: dict) -> None:
    path = folder(scan["scan_id"]) / "scan.json"
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(scan, indent=1), encoding="utf-8")
    tmp.replace(path)


def update(scan_id: str, **changes) -> dict:
    with LOCK:
        scan = read(scan_id)
        scan.update(changes)
        write(scan)
        return scan


# ------------------------------------------------------------------ geometry
FLIP = np.diag([1.0, 1.0, -1.0])  # Unity (left-handed) <-> right-handed working frame


def quat_to_matrix(q) -> np.ndarray:
    x, y, z, w = q
    n = math.sqrt(x * x + y * y + z * z + w * w) or 1.0
    x, y, z, w = x / n, y / n, z / n, w / n
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def camera_forward(frame: dict) -> np.ndarray:
    """Unity forward (+z) of the camera, in Unity world coordinates."""
    return quat_to_matrix(frame["rotation"]) @ np.array([0.0, 0.0, 1.0])


def estimate_target(frames: list[dict]) -> tuple[np.ndarray, float]:
    """Where the cameras all look: the point nearest every optical axis (least squares), and a crop radius."""
    a = np.zeros((3, 3))
    b = np.zeros(3)
    centres = []
    for f in frames:
        p = np.asarray(f["position"], float)
        d = camera_forward(f)
        d /= np.linalg.norm(d) or 1
        m = np.eye(3) - np.outer(d, d)
        a += m
        b += m @ p
        centres.append(p)
    centres = np.asarray(centres)
    try:
        target = np.linalg.solve(a + 1e-6 * np.eye(3), b)
    except np.linalg.LinAlgError:
        target = centres.mean(axis=0)
    distance = float(np.median(np.linalg.norm(centres - target, axis=1))) if len(centres) else .5
    return target, max(.05, min(.6, distance * .45))


def coverage(frames: list[dict], target) -> dict:
    """Photo counts in 12 directions around the object, split into low (< 25 deg up) and high views."""
    low = [0] * AZIMUTH_BINS
    high = [0] * AZIMUTH_BINS
    centre = np.asarray(target, float)
    for f in frames:
        v = np.asarray(f["position"], float) - centre
        horizontal = math.hypot(v[0], v[2])
        if horizontal < 1e-6 and abs(v[1]) < 1e-6:
            continue
        azimuth = (math.degrees(math.atan2(v[0], v[2])) + 360) % 360
        k = int(azimuth // (360 / AZIMUTH_BINS)) % AZIMUTH_BINS
        (high if math.degrees(math.atan2(v[1], horizontal)) >= 25 else low)[k] += 1
    covered = sum(1 for i in range(AZIMUTH_BINS) if low[i] + high[i] > 0)
    return {"low": low, "high": high, "directions_covered": covered, "directions": AZIMUTH_BINS,
            "high_views": sum(high)}


def umeyama(source: np.ndarray, target: np.ndarray) -> tuple[float, np.ndarray, np.ndarray]:
    """Similarity (scale, rotation, translation) taking source points onto target points (least squares)."""
    mu_s, mu_t = source.mean(axis=0), target.mean(axis=0)
    s0, t0 = source - mu_s, target - mu_t
    cov = t0.T @ s0 / len(source)
    u, d, vt = np.linalg.svd(cov)
    sign = np.eye(3)
    if np.linalg.det(u) * np.linalg.det(vt) < 0:
        sign[2, 2] = -1
    rotation = u @ sign @ vt
    variance = (s0 ** 2).sum() / len(source)
    scale = float(np.trace(np.diag(d) @ sign) / variance) if variance > 0 else 1.0
    translation = mu_t - scale * rotation @ mu_s
    return scale, rotation, translation


def read_colmap_images(text_path: Path) -> dict[str, np.ndarray]:
    """Camera centres by image name from a COLMAP images.txt (world-to-camera quaternion and translation)."""
    centres = {}
    lines = [l for l in text_path.read_text(encoding="utf-8", errors="replace").splitlines() if l and not l.startswith("#")]
    for line in lines[0::2]:
        parts = line.split()
        if len(parts) < 10:
            continue
        qw, qx, qy, qz, tx, ty, tz = map(float, parts[1:8])
        r = quat_to_matrix((qx, qy, qz, qw))
        centres[parts[9]] = -r.T @ np.array([tx, ty, tz])
    return centres


def project(points_cam: np.ndarray, k: dict) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Unity camera-local points (x right, y up, z forward) to pixels of the uploaded photo (column right, row down)."""
    z = points_cam[..., 2]
    with np.errstate(divide="ignore", invalid="ignore"):
        u = k["cx"] + k["fx"] * points_cam[..., 0] / z
        v = k["cy"] - k["fy"] * points_cam[..., 1] / z
    return u, v, z


CAMERA_DOWN = np.diag([1.0, -1.0, 1.0])   # Unity camera (y up) <-> COLMAP camera (y down)
COLMAP_MODELS = {0: "SIMPLE_PINHOLE", 1: "PINHOLE", 2: "SIMPLE_RADIAL", 3: "RADIAL", 4: "OPENCV"}


def pair_images(pair_id: int) -> tuple[int, int]:
    second = pair_id % 2147483647
    return (pair_id - second) // 2147483647, second


def matrix_to_qvec(r: np.ndarray) -> tuple[float, float, float, float]:
    """Rotation matrix to COLMAP's (w, x, y, z)."""
    w = math.sqrt(max(0.0, 1 + r[0, 0] + r[1, 1] + r[2, 2])) / 2
    x = math.copysign(math.sqrt(max(0.0, 1 + r[0, 0] - r[1, 1] - r[2, 2])) / 2, r[2, 1] - r[1, 2])
    y = math.copysign(math.sqrt(max(0.0, 1 - r[0, 0] + r[1, 1] - r[2, 2])) / 2, r[0, 2] - r[2, 0])
    z = math.copysign(math.sqrt(max(0.0, 1 - r[0, 0] - r[1, 1] + r[2, 2])) / 2, r[1, 0] - r[0, 1])
    n = math.sqrt(w * w + x * x + y * y + z * z) or 1.0
    return w / n, x / n, y / n, z / n


def colmap_pose(frame: dict) -> tuple[np.ndarray, np.ndarray]:
    """World-to-camera (R, t) in COLMAP's convention for a frame whose position / rotation are Unity coordinates; the
    world is the right-handed working frame (FLIP of Unity)."""
    camera_to_world = FLIP @ quat_to_matrix(frame["rotation"]) @ CAMERA_DOWN
    centre = FLIP @ np.asarray(frame["position"], float)
    r = camera_to_world.T
    return r, -r @ centre


def read_colmap_poses(text_path: Path) -> dict[str, tuple[np.ndarray, np.ndarray]]:
    poses = {}
    lines = [l for l in text_path.read_text(encoding="utf-8", errors="replace").splitlines() if l and not l.startswith("#")]
    for line in lines[0::2]:
        parts = line.split()
        if len(parts) < 10:
            continue
        qw, qx, qy, qz, tx, ty, tz = map(float, parts[1:8])
        poses[parts[9]] = (quat_to_matrix((qx, qy, qz, qw)), np.array([tx, ty, tz]))
    return poses


def epipolar_distance(xi: np.ndarray, xj: np.ndarray, fi: dict, fj: dict) -> np.ndarray:
    """Pixel distance of xj from the epipolar line of xi, for the two photos' tracked poses in the wrist frame."""
    ri, ti = colmap_pose(fi)
    rj, tj = colmap_pose(fj)
    r = rj @ ri.T
    t = tj - r @ ti
    tx = np.array([[0, -t[2], t[1]], [t[2], 0, -t[0]], [-t[1], t[0], 0]])
    ki, kj = fi["intrinsics"], fj["intrinsics"]
    inv = lambda k: np.linalg.inv(np.array([[k["fx"], 0, k["cx"]], [0, k["fy"], k["cy"]], [0, 0, 1]]))  # noqa: E731
    f = inv(kj).T @ tx @ r @ inv(ki)
    lines = (f @ np.c_[xi, np.ones(len(xi))].T).T
    return np.abs((lines * np.c_[xj, np.ones(len(xj))]).sum(axis=1)) / np.maximum(np.hypot(lines[:, 0], lines[:, 1]), 1e-12)


def on_hand(points: np.ndarray, frame: dict, pad: float = 4.0) -> np.ndarray:
    """Which pixels fall on the tracked hands' outline in this photo (whole hand, in front of or behind the part)."""
    k = frame["intrinsics"]
    hit = np.zeros(len(points), bool)
    for capsule in frame.get("hands") or []:
        a, b, r = np.asarray(capsule[:3], float), np.asarray(capsule[3:6], float), float(capsule[6])
        for f in np.linspace(0, 1, max(2, int(np.linalg.norm(b - a) / .004) + 1)):
            c = a + (b - a) * f
            if c[2] < .02:
                continue
            u, v, z = project(c, k)
            hit |= np.hypot(points[:, 0] - u, points[:, 1] - v) < k["fx"] * r / z + pad
    return hit


def drop_room_matches(db: Path, by_name: dict, out: Path, tolerance: float = 6.0, hand_tolerance: float = 12.0) -> tuple[int, int]:
    """HSET-40: removes matches that move exactly as the head's own turn predicts (the unmoving room seen past the part)
    and, between photos of different grips, matches that move exactly as the wrist moved (the hand: the part was
    re-held, so its own matches do not follow the wrist). Writes the rest as a raw match list for COLMAP to verify.
    Returns (kept, dropped)."""
    import sqlite3
    con = sqlite3.connect(str(db))
    try:
        names = dict(con.execute("select image_id, name from images"))
        points = {i: np.frombuffer(data, np.float32).reshape(rows, cols)[:, :2]
                  for i, rows, cols, data in con.execute("select image_id, rows, cols, data from keypoints where rows > 0")}
        lines, kept, dropped = [], 0, 0
        for pair_id, rows, data in con.execute("select pair_id, rows, data from matches where rows > 0").fetchall():
            i, j = pair_images(pair_id)
            if i not in points or j not in points:
                continue
            m = np.frombuffer(data, np.uint32).reshape(rows, 2)
            fi, fj = by_name[names[i]], by_name[names[j]]
            ki, kj = fi["intrinsics"], fj["intrinsics"]
            xi, xj = points[i][m[:, 0]], points[j][m[:, 1]]
            ray = np.stack([(xi[:, 0] - ki["cx"]) / ki["fx"], -(xi[:, 1] - ki["cy"]) / ki["fy"], np.ones(len(xi))], axis=1)
            turn = quat_to_matrix(fj["world_rotation"]).T @ quat_to_matrix(fi["world_rotation"])
            u, v, _ = project(ray @ turn.T, kj)
            room = np.hypot(u - xj[:, 0], v - xj[:, 1]) < tolerance
            if fi.get("grip", 0) != fj.get("grip", 0):
                # Across grips only the part links the photos: the hand sits the same way on the wrist in both, so its
                # matches would place the second grip as if the part had not been turned (seen in testing).
                room |= epipolar_distance(xi, xj, fi, fj) < hand_tolerance
                room |= on_hand(xi, fi) | on_hand(xj, fj)
            keep = m[~room]
            dropped += int(room.sum())
            if len(keep) >= 12:
                kept += len(keep)
                lines.append(f"{names[i]} {names[j]}")
                lines.extend(f"{a} {b}" for a, b in keep)
                lines.append("")
        con.execute("delete from matches")
        con.execute("delete from two_view_geometries")
        con.commit()
    finally:
        con.close()
    out.write_text("\n".join(lines) + "\n", encoding="utf-8")
    return kept, dropped


def write_known_model(db: Path, by_name: dict, names: set[str], folder: Path, poses: dict | None = None) -> int:
    """A COLMAP text model holding only camera poses for the photos in names: from poses where given, else from hand
    tracking (in the wrist frame)."""
    import sqlite3
    folder.mkdir(parents=True, exist_ok=True)
    con = sqlite3.connect(str(db))
    try:
        cameras = con.execute("select camera_id, model, width, height, params from cameras").fetchall()
        images = con.execute("select image_id, name, camera_id from images").fetchall()
    finally:
        con.close()
    with open(folder / "cameras.txt", "w", encoding="utf-8") as f:
        for camera_id, model, width, height, params in cameras:
            values = " ".join(f"{v:.10g}" for v in np.frombuffer(params, np.float64))
            f.write(f"{camera_id} {COLMAP_MODELS[model]} {width} {height} {values}\n")
    (folder / "rigs.txt").write_text("".join(f"{c[0]} 1 CAMERA {c[0]}\n" for c in cameras), encoding="utf-8")
    count = 0
    with open(folder / "images.txt", "w", encoding="utf-8") as fi, open(folder / "frames.txt", "w", encoding="utf-8") as ff:
        for image_id, name, camera_id in images:
            if name not in names:
                continue
            r, t = poses[name] if poses and name in poses else colmap_pose(by_name[name])
            q = " ".join(f"{v:.12g}" for v in matrix_to_qvec(r))
            tt = " ".join(f"{v:.12g}" for v in t)
            fi.write(f"{image_id} {q} {tt} {camera_id} {name}\n\n")
            ff.write(f"{image_id} {camera_id} {q} {tt} 1 CAMERA {camera_id} {image_id}\n")
            count += 1
    (folder / "points3D.txt").write_text("", encoding="utf-8")
    return count


def write_position_priors(db: Path, by_name: dict, names: set[str], std: float, positions: dict | None = None) -> int:
    """Camera positions (working frame, metres) as COLMAP pose priors for the photos in names: from positions where
    given, else hand-tracked."""
    import sqlite3
    con = sqlite3.connect(str(db))
    try:
        con.execute("delete from pose_priors")
        count = 0
        for image_id, name, camera_id in con.execute("select image_id, name, camera_id from images").fetchall():
            if name not in names:
                continue
            position = positions[name] if positions and name in positions else FLIP @ np.asarray(by_name[name]["position"], float)
            con.execute("insert into pose_priors (corr_data_id, corr_sensor_id, corr_sensor_type, position, position_covariance,"
                        " gravity, coordinate_system) values (?, ?, 0, ?, ?, NULL, 1)",
                        (image_id, camera_id, position.astype(np.float64).tobytes(), (np.eye(3) * std ** 2).astype(np.float64).tobytes()))
            count += 1
        con.commit()
    finally:
        con.close()
    return count


def join_grips(main_poses: dict, other_poses: dict, by_name: dict, main: int, frames: list[dict],
               angle_tolerance: float = 4.0, distance_tolerance: float = .02) -> tuple[dict, dict]:
    """HSET-40: camera poses for every photo in the main grip's metric wrist frame. Within one grip the part is fixed to
    the wrist, so a re-held grip's cameras are all known from tracking up to one rigid re-grip transform. Each photo of
    that grip that COLMAP registered to the part gives an estimate of it; the largest agreeing set (within 4 degrees and
    2 cm) is averaged and then applied to every photo of the grip, so a few wrongly registered photos cannot bend the
    part. A grip with fewer than 3 agreeing photos is left out. Returns (poses, {grip: agreeing photos})."""
    from scipy.spatial.transform import Rotation
    main_names = [n for n in main_poses if by_name[n].get("grip", 0) == main]
    centres = np.array([-main_poses[n][0].T @ main_poses[n][1] for n in main_names])
    tracked = np.array([FLIP @ np.asarray(by_name[n]["position"], float) for n in main_names])
    s, r0, t0 = umeyama(centres, tracked)

    def metric(pose):
        r, t = pose
        rr = r @ r0.T
        return rr, s * t - rr @ t0

    poses = {n: metric(main_poses[n]) for n in main_names}
    joined = {}
    for grip in sorted({f.get("grip", 0) for f in frames} - {main}):
        estimates = []
        for name, pose in other_poses.items():
            if by_name[name].get("grip", 0) != grip:
                continue
            r, t = metric(pose)
            rw, tw = colmap_pose(by_name[name])
            estimates.append((rw.T @ r, rw.T @ (t - tw)))
        best = []
        for q, u in estimates:
            agree = [(q2, u2) for q2, u2 in estimates
                     if np.degrees(np.arccos(np.clip((np.trace(q2 @ q.T) - 1) / 2, -1, 1))) < angle_tolerance
                     and np.linalg.norm(u2 - u) < distance_tolerance]
            if len(agree) > len(best):
                best = agree
        joined[grip] = len(best)
        if len(best) < 3:
            continue
        q = Rotation.from_matrix(np.array([b[0] for b in best])).mean().as_matrix()
        u = np.mean([b[1] for b in best], axis=0)
        for f in frames:
            if f.get("grip", 0) == grip:
                rw, tw = colmap_pose(f)
                poses[f["name"]] = (rw @ q, rw @ u + tw)
    return poses, joined


def held_sparse(exe: str, db: Path, images: Path, work: Path, frames: list[dict], log_file: Path, scan_id: str) -> Path:
    """HSET-40: the sparse model of a held part, anchored to hand tracking. Room matches are dropped and the rest verified.
    The grip held longest is triangulated at its tracked camera poses, then COLMAP's pose-prior mapper refines it with
    every camera held near its tracked position (4 mm): from photos alone a part that shows mostly one face at a time
    leaves the camera layout poorly fixed, and free bundle adjustment wandered 15-60 mm in tests, while the prior holds it
    to about 3 mm. Photos from other grips are then registered to the part."""
    by_name = {f["name"]: f for f in frames}
    kept, dropped = drop_room_matches(db, by_name, work / "matches_raw.txt")
    log.info("Held scan %s: %d matches kept, %d room matches dropped", scan_id, kept, dropped)
    if kept < 200:
        raise RuntimeError("Too little of the part was matched between photos; turn it more slowly and keep your fingers off its larger faces")
    run([exe, "matches_importer", "--database_path", str(db), "--match_list_path", str(work / "matches_raw.txt"), "--match_type", "raw"],
        log_file, scan_id)
    grips = [f.get("grip", 0) for f in frames]
    main = max(set(grips), key=grips.count)
    main_names = {f["name"] for f in frames if f.get("grip", 0) == main}
    known = work / "known"
    if write_known_model(db, by_name, main_names, known) < 6:
        raise RuntimeError("Too few photos with the part held one way; hold it steady for a full turn")
    write_position_priors(db, by_name, main_names, .004)
    fixed_lens = ["--Mapper.ba_refine_focal_length", "0", "--Mapper.ba_refine_extra_params", "0"]
    seed = work / "seed"
    seed.mkdir(exist_ok=True)
    run([exe, "point_triangulator", "--database_path", str(db), "--image_path", str(images), "--input_path", str(known),
         "--output_path", str(seed), "--Mapper.tri_complete_max_reproj_error", "8", "--Mapper.tri_merge_max_reproj_error", "8",
         "--Mapper.filter_max_reproj_error", "8", "--Mapper.tri_ignore_two_view_tracks", "0"], log_file, scan_id)
    refined = work / "refined"
    refined.mkdir(exist_ok=True)
    run([exe, "pose_prior_mapper", "--database_path", str(db), "--image_path", str(images), "--input_path", str(seed),
         "--output_path", str(refined), "--prior_position_std_x", ".004", "--prior_position_std_y", ".004",
         "--prior_position_std_z", ".004", "--overwrite_priors_covariance", "1", "--Mapper.abs_pose_min_num_inliers", "15",
         "--Mapper.min_num_matches", "12"] + fixed_lens, log_file, scan_id)
    if not (refined / "images.bin").exists():
        subs = [d for d in refined.iterdir() if d.is_dir() and (d / "images.bin").exists()]
        if not subs:
            raise RuntimeError("The part could not be pieced together from the photos; turn it more slowly with your head still")
        refined = max(subs, key=lambda d: (d / "images.bin").stat().st_size)
    if len(set(grips)) > 1:
        registered = work / "registered"
        registered.mkdir(exist_ok=True)
        run([exe, "image_registrator", "--database_path", str(db), "--input_path", str(refined), "--output_path", str(registered),
             "--Mapper.abs_pose_min_num_inliers", "12"] + fixed_lens, log_file, scan_id)
        texts = {}
        for model in (refined, registered):
            text = work / (model.name + "_text")
            text.mkdir(exist_ok=True)
            run([exe, "model_converter", "--input_path", str(model), "--output_path", str(text), "--output_type", "TXT"], log_file, scan_id)
            texts[model.name] = read_colmap_poses(text / "images.txt")
        poses, agreed = join_grips(texts[refined.name], texts[registered.name], by_name, main, frames)
        log.info("Held scan %s: re-grips joined from agreeing photos %s", scan_id, agreed)
        known_all = work / "known_all"
        write_known_model(db, by_name, set(poses), known_all, poses)
        joined = work / "joined"
        joined.mkdir(exist_ok=True)
        run([exe, "point_triangulator", "--database_path", str(db), "--image_path", str(images), "--input_path", str(known_all),
             "--output_path", str(joined), "--Mapper.tri_complete_max_reproj_error", "8", "--Mapper.tri_merge_max_reproj_error", "8",
             "--Mapper.filter_max_reproj_error", "8", "--Mapper.tri_ignore_two_view_tracks", "0"], log_file, scan_id)
        # The re-held grips' cameras come straight from tracking (a few millimetres and half a degree apart), too rough for
        # dense stereo to agree; refine every camera against the features, each held near its joined position.
        write_position_priors(db, by_name, set(poses), .004, {n: -r.T @ t for n, (r, t) in poses.items()})
        final = work / "final"
        final.mkdir(exist_ok=True)
        run([exe, "pose_prior_mapper", "--database_path", str(db), "--image_path", str(images), "--input_path", str(joined),
             "--output_path", str(final), "--prior_position_std_x", ".004", "--prior_position_std_y", ".004",
             "--prior_position_std_z", ".004", "--overwrite_priors_covariance", "1", "--Mapper.abs_pose_min_num_inliers", "15",
             "--Mapper.min_num_matches", "12"] + fixed_lens, log_file, scan_id)
        if (final / "images.bin").exists():
            return final
        subs = [d for d in final.iterdir() if d.is_dir() and (d / "images.bin").exists()]
        return max(subs, key=lambda d: (d / "images.bin").stat().st_size) if subs else joined
    return refined


def drop_hand_points(fused: Path, poses: dict, by_name: dict, units_per_metre: float, margin: float = .003) -> int:
    """HSET-40: removes fused points inside the tracked hands (capsules from every placed photo, carried into the model
    through that photo's solved pose, widened by margin metres so the rim of a fingertip goes too), then lone points with
    few neighbours, which the surface would otherwise bulge out to reach. Returns how many were removed."""
    raw = fused.read_bytes()
    end = raw.index(b"end_header") + len(b"end_header")
    end += 2 if raw[end:end + 2] == b"\r\n" else 1
    header = raw[:end].decode("ascii")
    types = {"float": "<f4", "double": "<f8", "uchar": "u1", "uint8": "u1", "int": "<i4", "uint": "<u4", "short": "<i2", "ushort": "<u2"}
    fields, count = [], 0
    for line in header.splitlines():
        parts = line.split()
        if parts[:2] == ["element", "vertex"]:
            count = int(parts[2])
        elif parts[:1] == ["property"] and count and len(parts) == 3:
            fields.append((parts[2], types[parts[1]]))
    data = np.frombuffer(raw[end:], dtype=np.dtype(fields), count=count)
    xyz = np.stack([data["x"], data["y"], data["z"]], axis=1).astype(np.float64)
    capsules = []
    for name, (r, t) in poses.items():
        for c in by_name.get(name, {}).get("hands") or []:
            a = r.T @ (CAMERA_DOWN @ np.asarray(c[:3], float) - t)
            b = r.T @ (CAMERA_DOWN @ np.asarray(c[3:6], float) - t)
            capsules.append((a, b, (float(c[6]) + margin) * units_per_metre))
    rounded = {}
    for a, b, rad in capsules:   # the same finger in many photos: keep one capsule per 3 mm cell
        key = tuple(np.round(np.concatenate([a, b]) * 333 / units_per_metre).astype(int))
        rounded[key] = (a, b, rad)
    inside = np.zeros(len(xyz), bool)
    for a, b, rad in rounded.values():
        ab = b - a
        length = float(ab @ ab) or 1e-12
        s_ = np.clip(((xyz - a) @ ab) / length, 0, 1)
        inside |= np.linalg.norm(xyz - (a + s_[:, None] * ab), axis=1) < rad
    if (~inside).sum() > 20:
        from scipy.spatial import cKDTree
        rest = np.flatnonzero(~inside)
        neighbours = cKDTree(xyz[rest]).query_ball_point(xyz[rest], .003 * units_per_metre, return_length=True)
        inside[rest[neighbours < 8]] = True
    if inside.any():
        kept = data[~inside]
        header = header.replace(f"element vertex {count}", f"element vertex {len(kept)}")
        fused.write_bytes(header.encode("ascii") + kept.tobytes())
    return int(inside.sum())


def held_masks(images: list[np.ndarray], frames: list[dict], grip_center: np.ndarray, radius: float,
               threshold: float = .12, edge: int = 10) -> tuple[list[np.ndarray], list[np.ndarray]]:
    """HSET-40: what to keep from photos of a part turned in the hand while the head stays still.

    Returns per photo (keep, feature). keep is what stays visible (the rest is blacked out): inside a disc round the grip,
    not on the tracked hands, and where the photo differs from the room behind. The room is the median of up to ten
    photos spread over the scan, each turned to this photo's view (the head's own small turns undone; a pure turn is
    enough because the room is far next to how far the head moves), compared with two pixels of slack. The turning part
    differs from that median, the unmoving room does not. feature is keep pulled in from its edges so COLMAP takes no
    features on the artificial black borders."""
    from scipy import ndimage
    from PIL import Image, ImageDraw
    n = len(frames)
    base_keeps, small = [], []
    for image, frame in zip(images, frames):
        h, w = image.shape[:2]
        k = frame["intrinsics"]
        rot = quat_to_matrix(frame["rotation"])                       # camera in the wrist (held part) frame
        centre_cam = rot.T @ (grip_center - np.asarray(frame["position"], float))
        rows, cols = np.mgrid[0:h, 0:w]
        disc = np.zeros((h, w), bool)
        if centre_cam[2] > .03:
            u0, v0, _ = project(centre_cam, k)
            r = k["fx"] * radius / centre_cam[2]
            disc = (cols - u0) ** 2 + (rows - v0) ** 2 <= r * r
        hands = Image.new("L", (w, h), 0)
        draw = ImageDraw.Draw(hands)
        for capsule in frame.get("hands") or []:
            a, b, r = np.asarray(capsule[:3], float), np.asarray(capsule[3:6], float), float(capsule[6])
            # Only the hand in front of the grip is blacked out: a palm or finger behind the part is hidden by it, and
            # blacking its outline would take the part with it. Hand seen beside the part is removed in 3D later.
            for f in np.linspace(0, 1, max(2, int(np.linalg.norm(b - a) / .004) + 1)):
                c = a + (b - a) * f
                if c[2] < .02 or (centre_cam[2] > .03 and c[2] > centre_cam[2] + .01):
                    continue
                uu, vv, zz = project(c, k)
                half = k["fx"] * r / zz + 3
                draw.ellipse([uu - half, vv - half, uu + half, vv + half], fill=255)
        hand = ndimage.binary_dilation(np.asarray(hands) > 0, iterations=4)
        base_keeps.append(disc & ~hand)
        half = Image.fromarray(image).resize((w // 2, h // 2), Image.BILINEAR)
        small.append(ndimage.gaussian_filter(np.asarray(half, np.float32) / 255, (1, 1, 0)))
    keeps, features = [], []
    for i, frame in enumerate(frames):
        h2, w2 = small[i].shape[:2]
        k = {key: frame["intrinsics"][key] * .5 for key in ("fx", "fy", "cx", "cy")}
        rows, cols = np.mgrid[0:h2, 0:w2].astype(np.float32)
        ray = np.stack([(cols - k["cx"]) / k["fx"], -(rows - k["cy"]) / k["fy"], np.ones_like(cols)], axis=-1)
        world_i = quat_to_matrix(frame.get("world_rotation") or [0, 0, 0, 1])
        others = [j for j in np.unique(np.linspace(0, n - 1, min(n, 11)).round().astype(int)) if j != i][:10]
        stack = []
        for j in others:
            kj = {key: frames[j]["intrinsics"][key] * .5 for key in ("fx", "fy", "cx", "cy")}
            turn = quat_to_matrix(frames[j].get("world_rotation") or [0, 0, 0, 1]).T @ world_i
            uj, vj, zj = project(ray @ turn.T, kj)
            warped = np.stack([ndimage.map_coordinates(small[j][..., c], [vj, uj], order=1, cval=np.nan) for c in range(3)], axis=-1)
            warped[zj <= 0] = np.nan
            stack.append(warped)
        moving = np.zeros((h2, w2), bool)
        if stack:
            with warnings.catch_warnings():
                warnings.simplefilter("ignore", RuntimeWarning)   # pixels no other photo sees stay unknown (NaN)
                room = np.nanmedian(np.stack(stack), axis=0)
            diff = np.full((h2, w2), np.inf, np.float32)
            for dy in range(-2, 3):
                for dx in range(-2, 3):
                    shifted = np.roll(room, (dy, dx), axis=(0, 1))
                    d = np.abs(small[i] - shifted).max(axis=2)
                    diff = np.minimum(diff, np.where(np.isnan(d), np.inf, d))
            moving = np.isfinite(diff) & (diff > threshold)
            moving = ndimage.binary_opening(moving, iterations=1)
            moving = ndimage.binary_closing(moving, iterations=4)
            moving = ndimage.binary_fill_holes(moving)
            moving = ndimage.binary_dilation(moving, iterations=4)
        full = np.asarray(Image.fromarray(moving.astype(np.uint8) * 255).resize(base_keeps[i].shape[::-1], Image.NEAREST)) > 0
        keep = base_keeps[i] & full      # a photo where nothing moved (or the hand hides the part) adds nothing
        keeps.append(keep)
        features.append(ndimage.binary_erosion(keep, iterations=edge))
    return keeps, features


def prepare_held(base: Path, work: Path, frames: list[dict], target: dict) -> tuple[Path, Path]:
    """Writes the blacked-out photos and COLMAP feature masks for a held scan; returns (images, masks) folders."""
    from PIL import Image
    images_dir, masks_dir = work / "images_held", work / "masks"
    images_dir.mkdir(parents=True, exist_ok=True)
    masks_dir.mkdir(parents=True, exist_ok=True)
    pictures = [np.asarray(Image.open(base / "images" / f["name"]).convert("RGB")) for f in frames]
    keeps, features = held_masks(pictures, frames, np.asarray(target["center"], float), float(target["radius"]))
    for frame, picture, keep, feature in zip(frames, pictures, keeps, features):
        out = picture.copy()
        out[~keep] = 0
        Image.fromarray(out).save(images_dir / frame["name"], quality=95)
        Image.fromarray((feature * 255).astype(np.uint8)).save(masks_dir / (frame["name"] + ".png"))
    return images_dir, masks_dir


def ground_height(heights: np.ndarray) -> float | None:
    """Height (Unity y) of a level support surface (table, floor) under the object: the densest level band of points,
    when it holds at least 8 % of them and lies in the lower 40 %. None when there is no such band."""
    if len(heights) < 60:
        return None
    histogram, edges = np.histogram(heights, bins=120)
    peak = int(np.argmax(histogram))
    if histogram[peak] < .08 * len(heights):
        return None
    plane = float((edges[peak] + edges[peak + 1]) / 2)
    if plane > np.percentile(heights, 40):  # a dense level band higher up is the object's own top
        return None
    return plane


# ------------------------------------------------------------------ reconstruction
def run(cmd: list[str], log_file: Path, scan_id: str, timeout: int = 3600) -> None:
    with open(log_file, "a", encoding="utf-8", errors="replace") as out:
        out.write("\n$ " + " ".join(cmd) + "\n")
        out.flush()
        process = subprocess.Popen(cmd, stdout=out, stderr=subprocess.STDOUT, cwd=str(log_file.parent), env=colmap_env(cmd[0]),
                                   creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        started = time.time()
        while process.poll() is None:
            if scan_id in STOPS:
                process.kill()
                raise RuntimeError("Stopped")
            if time.time() - started > timeout:
                process.kill()
                raise RuntimeError(f"{Path(cmd[1] if len(cmd) > 1 else cmd[0]).name} took too long")
            time.sleep(.5)
    if process.returncode != 0:
        tail = log_file.read_text(encoding="utf-8", errors="replace").strip().splitlines()[-4:]
        raise RuntimeError(f"{cmd[1] if len(cmd) > 1 else cmd[0]} failed: " + " | ".join(tail)[-400:])


def reconstruct(scan_id: str, quality: str, keep_ground: bool) -> None:
    base = folder(scan_id)
    work = base / "work"
    log_file = base / "colmap.log"
    settings = QUALITY[quality]
    exe = colmap_path()
    try:
        if exe is None:
            raise RuntimeError("COLMAP is not installed on the PC (expected C:\\Tools\\colmap or COLMAP_PATH)")
        scan = read(scan_id)
        frames = scan["frames"]
        if work.exists():
            shutil.rmtree(work, ignore_errors=True)
        (work / "sparse").mkdir(parents=True)
        db = work / "database.db"
        images = base / "images"
        held = scan.get("mode") == "held"
        if held:
            # The part fills a small patch of each photo: measure depth at full size, more thoroughly, keep points seen
            # in fewer photos, and trim the surface less, or there are too few points for a closed surface.
            settings = {**settings, "size": 1280, "sources": max(settings["sources"], 10), "iterations": 5, "depth": 9,
                        "trim": 5, "fusion_pixels": 8, "fusion_depth": .005, "fusion_reproj": 1}
        extra = []
        if held:
            update(scan_id, stage="Separating the part from your hands and the room", progress=.02)
            images, masks = prepare_held(base, work, frames, scan["target"])
            extra = ["--ImageReader.mask_path", str(masks)]
        first = frames[0]
        fx, fy, cx, cy = (first["intrinsics"][k] for k in ("fx", "fy", "cx", "cy"))
        # One shared camera, started from the headset's own calibration and refined by bundle adjustment.
        stage = lambda name, progress: update(scan_id, stage=name, progress=progress)  # noqa: E731
        stage("Finding features in the photos", .05)
        run([exe, "feature_extractor", "--database_path", str(db), "--image_path", str(images),
             "--ImageReader.camera_model", "SIMPLE_RADIAL", "--ImageReader.single_camera", "1",
             "--ImageReader.camera_params", f"{(fx + fy) / 2:.4f},{cx:.4f},{cy:.4f},0",
             "--SiftExtraction.max_num_features", str(settings["features"])] + extra
            + (["--SiftExtraction.peak_threshold", "0.004"] if held else []), log_file, scan_id)
        stage("Matching photos to each other", .15)
        run([exe, "exhaustive_matcher", "--database_path", str(db)], log_file, scan_id)
        stage("Solving camera positions", .25)
        if held:
            model = held_sparse(exe, db, images, work, frames, log_file, scan_id)
        # A part held in the hand fills a small patch of each photo, so it gives far fewer matches than a room-sized
        # scene; start and grow the model from fewer (still RANSAC-checked) matches.
        # Photos come every 10° of turn, so the first pair may be closer than the default 16°.
        small_part = ["--Mapper.init_min_num_inliers", "40", "--Mapper.abs_pose_min_num_inliers", "15",
                      "--Mapper.min_num_matches", "12", "--Mapper.init_min_tri_angle", "8"] if held else []
        if not held:
            run([exe, "mapper", "--database_path", str(db), "--image_path", str(images), "--output_path", str(work / "sparse")] + small_part,
                log_file, scan_id)
            models = sorted((p for p in (work / "sparse").iterdir() if p.is_dir()), key=lambda p: sum(f.stat().st_size for f in p.iterdir()), reverse=True)
            if not models:
                raise RuntimeError("The photos could not be connected; take more overlapping photos with the object in view")
            model = models[0]
        text_model = work / "sparse_text"
        text_model.mkdir(exist_ok=True)
        run([exe, "model_converter", "--input_path", str(model), "--output_path", str(text_model), "--output_type", "TXT"], log_file, scan_id)
        centres = read_colmap_images(text_model / "images.txt")
        by_name = {f["name"]: f for f in frames}
        names = [n for n in centres if n in by_name]
        if len(names) < max(6, len(frames) // 3):
            raise RuntimeError(f"Only {len(names)} of {len(frames)} photos could be placed; move slower and keep the object in view"
                               if not held else f"Only {len(names)} of {len(frames)} photos could be placed; turn the part more slowly, "
                               "keep it in view and keep your head still")
        placed_all = len(names)
        grips_taken = len({f.get("grip", 0) for f in frames})
        grips_joined = len({by_name[n].get("grip", 0) for n in names})
        world_from_wrist = None
        if held:
            # Size and position come from the grip held longest: while one grip lasts the part moves exactly with the wrist.
            grips = [by_name[n].get("grip", 0) for n in names]
            main = max(set(grips), key=grips.count)
            names = [n for n in names if by_name[n].get("grip", 0) == main]
            if len(names) < 6:
                raise RuntimeError("Too few photos were placed while holding the part one way; hold it steady for a full turn")
            first_held = by_name[names[0]]
            r_cam = quat_to_matrix(first_held["world_rotation"]) @ quat_to_matrix(first_held["rotation"]).T
            world_from_wrist = (r_cam, np.asarray(first_held["world_position"], float) - r_cam @ np.asarray(first_held["position"], float))
        source = np.array([centres[n] for n in names])
        target = np.array([FLIP @ np.asarray(by_name[n]["position"], float) for n in names])
        scale, rotation, translation = umeyama(source, target)
        residual = np.linalg.norm((scale * (rotation @ source.T)).T + translation - target, axis=1)
        rms_mm = float(np.sqrt((residual ** 2).mean()) * 1000)
        if held:
            # Place the part from the head, not the hand: at the first photo the camera's room pose comes from head
            # tracking (steady) and where the part sat in front of the camera comes from the photos themselves; the
            # wrist pose of a single photo carries the hand tracker's noise (about half a degree, which tilts an 80 mm
            # part by a millimetre or more).
            r_k, t_k = read_colmap_poses(text_model / "images.txt")[first_held["name"]]
            in_wrist = FLIP @ (rotation @ r_k.T) @ CAMERA_DOWN                     # camera turn in the Unity wrist frame
            at_wrist = FLIP @ (scale * (rotation @ (-r_k.T @ t_k)) + translation)  # camera position there
            r_cam = quat_to_matrix(first_held["world_rotation"]) @ in_wrist.T
            world_from_wrist = (r_cam, np.asarray(first_held["world_position"], float) - r_cam @ at_wrist)

        stage("Undistorting photos", .35)
        dense = work / "dense"
        run([exe, "image_undistorter", "--image_path", str(images), "--input_path", str(model), "--output_path", str(dense),
             "--output_type", "COLMAP", "--max_image_size", str(settings["size"])], log_file, scan_id)
        config = dense / "stereo" / "patch-match.cfg"
        if config.exists():
            config.write_text(re.sub(r"__auto__, *\d+", f"__auto__, {settings['sources']}", config.read_text(encoding="utf-8")),
                              encoding="utf-8")
        stage("Measuring depth in every photo (GPU)", .45)
        run([exe, "patch_match_stereo", "--workspace_path", str(dense), "--workspace_format", "COLMAP",
             "--PatchMatchStereo.max_image_size", str(settings["size"]), "--PatchMatchStereo.geom_consistency", "1",
             "--PatchMatchStereo.num_iterations", str(settings["iterations"])],
            log_file, scan_id, timeout=7200)
        stage("Fusing depth into a point cloud", .75)
        fused = dense / "fused.ply"
        run([exe, "stereo_fusion", "--workspace_path", str(dense), "--workspace_format", "COLMAP", "--input_type", "geometric",
             "--output_path", str(fused), "--StereoFusion.min_num_pixels", str(settings.get("fusion_pixels", 5)),
             "--StereoFusion.max_depth_error", str(settings.get("fusion_depth", .01)),
             "--StereoFusion.max_reproj_error", str(settings.get("fusion_reproj", 2))], log_file, scan_id)
        if held:
            removed = drop_hand_points(fused, read_colmap_poses(text_model / "images.txt"), by_name, 1 / scale)
            log.info("Held scan %s: %d hand points removed", scan_id, removed)
        stage("Building the surface", .85)
        meshed = dense / "meshed-poisson.ply"
        run([exe, "poisson_mesher", "--input_path", str(fused), "--output_path", str(meshed),
             "--PoissonMeshing.depth", str(settings["depth"]), "--PoissonMeshing.trim", str(settings.get("trim", 7))], log_file, scan_id)

        stage("Fitting to the headset's positions and cropping", .93)
        result = finish_mesh(scan_id, meshed, scale, rotation, translation, keep_ground or held, world_from_wrist)
        result.update(alignment_rms_mm=round(rms_mm, 1), scale=round(scale, 6), registered=placed_all, frames_total=len(frames),
                      grips=grips_taken, grips_joined=grips_joined, quality=quality, mode="held" if held else "table")
        update(scan_id, status="done", stage="Ready", progress=1.0, result=result, error="", finished_at=time.time())
    except Exception as exc:  # noqa: BLE001 - the headset shows why
        message = "Stopped" if scan_id in STOPS else str(exc)
        log.warning("Scan %s failed: %s", scan_id, message)
        update(scan_id, status="stopped" if scan_id in STOPS else "failed", error=message[:500], finished_at=time.time())
    finally:
        STOPS.discard(scan_id)
        WORKERS.pop(scan_id, None)


def finish_mesh(scan_id: str, mesh_path: Path, scale: float, rotation: np.ndarray, translation: np.ndarray, keep_ground: bool,
                world_from_wrist: tuple[np.ndarray, np.ndarray] | None = None) -> dict:
    import trimesh
    scan = read(scan_id)
    mesh = trimesh.load(str(mesh_path), process=False, force="mesh")
    vertices = (scale * (rotation @ np.asarray(mesh.vertices, float).T)).T + translation   # right-handed, metres
    unity = (FLIP @ vertices.T).T                                                            # Unity world
    faces = np.asarray(mesh.faces)
    centre, radius = (np.asarray(scan["target"]["center"], float), float(scan["target"]["radius"])) if scan.get("target") \
        else estimate_target(scan["frames"])
    inside = np.linalg.norm(unity - centre, axis=1) <= radius
    keep = inside[faces].all(axis=1)
    plane = None
    if not keep_ground and inside.any():
        plane = ground_height(unity[inside][:, 1])
        if plane is not None:
            # Drop faces lying in or under the support surface; faces rising from it (the object's sides) stay,
            # so the object keeps its full height down to where it stands.
            keep &= (unity[:, 1] > plane + .004)[faces].any(axis=1)
    colors = None
    visual = getattr(mesh, "visual", None)
    if visual is not None and getattr(visual, "kind", None) == "vertex":
        colors = np.asarray(visual.vertex_colors)
    cropped = trimesh.Trimesh(vertices=unity, faces=faces[keep], vertex_colors=colors, process=False)
    cropped.remove_unreferenced_vertices()
    parts = cropped.split(only_watertight=False)
    if len(parts):
        cropped = max(parts, key=lambda p: len(p.faces))
    if len(cropped.faces) == 0:
        raise RuntimeError("Nothing was left after cropping to the object; aim at the object and try again")
    if plane is not None:
        # Removing the table also takes the object's last few millimetres where the two surfaces merge; the object
        # stands on the table, so its lowest edge is pulled down onto the table plane to restore its full height.
        vertices_kept = np.array(cropped.vertices)
        vertices_kept[vertices_kept[:, 1] < plane + .004, 1] = plane
        cropped = trimesh.Trimesh(vertices=vertices_kept, faces=cropped.faces,
                                  vertex_colors=cropped.visual.vertex_colors if cropped.visual.kind == "vertex" else None, process=False)
    if world_from_wrist is not None:
        # A held scan was built in the hand's frame: put it where the part was in the hand at the first photo.
        turn, shift = world_from_wrist
        cropped = trimesh.Trimesh(vertices=(turn @ np.asarray(cropped.vertices).T).T + shift, faces=cropped.faces,
                                  vertex_colors=cropped.visual.vertex_colors if cropped.visual.kind == "vertex" else None, process=False)
    lo, hi = cropped.vertices.min(axis=0), cropped.vertices.max(axis=0)
    centre_unity = (lo + hi) / 2
    # glTF is (-x, y, z) of Unity, which is a half-turn about y of the right-handed frame COLMAP built the
    # faces in, so their winding still faces outward.
    local = cropped.vertices - centre_unity
    gltf = trimesh.Trimesh(vertices=np.column_stack([-local[:, 0], local[:, 1], local[:, 2]]), faces=cropped.faces,
                           vertex_colors=cropped.visual.vertex_colors if cropped.visual.kind == "vertex" else None, process=False)
    out = folder(scan_id) / "scan.glb"
    tmp = out.with_suffix(".tmp")
    tmp.write_bytes(gltf.export(file_type="glb"))
    tmp.replace(out)
    size = (hi - lo) * 1000
    return {"center": [float(v) for v in centre_unity], "size_mm": [round(float(v), 1) for v in size],
            "faces": int(len(cropped.faces)), "vertices": int(len(cropped.vertices)),
            "ground_height": plane, "crop_center": [float(v) for v in centre], "crop_radius": radius}


# ------------------------------------------------------------------ API
class Intrinsics(BaseModel):
    fx: float = Field(gt=10, lt=20000)
    fy: float = Field(gt=10, lt=20000)
    cx: float = Field(ge=0, lt=20000)
    cy: float = Field(ge=0, lt=20000)
    width: int = Field(gt=32, le=8192)
    height: int = Field(gt=32, le=8192)


class FrameIn(BaseModel):
    image_b64: str = Field(max_length=6_000_000)
    # Table scans: the camera in the room. Held scans: the camera in the holding wrist's frame, with the room pose in
    # world_position / world_rotation, the grip number (a new grip after turning the part over) and the hands as capsules
    # in the camera's own frame (x1, y1, z1, x2, y2, z2, radius; metres) so they can be blacked out.
    position: list[float] = Field(min_length=3, max_length=3)
    rotation: list[float] = Field(min_length=4, max_length=4)
    intrinsics: Intrinsics
    world_position: list[float] | None = Field(default=None, min_length=3, max_length=3)
    world_rotation: list[float] | None = Field(default=None, min_length=4, max_length=4)
    grip: int = Field(default=0, ge=0, le=20)
    hands: list[list[float]] = Field(default_factory=list, max_length=80)


class ScanCreate(BaseModel):
    name: str = Field(default="Scan", max_length=80)
    mode: str = Field(default="table", pattern="^(table|held)$")
    target_center: list[float] | None = Field(default=None, min_length=3, max_length=3)
    target_radius: float | None = Field(default=None, gt=.01, le=2)


class ReconstructIn(BaseModel):
    quality: str = Field(default="detailed", pattern="^(fast|detailed)$")
    keep_ground: bool = False


def public(scan: dict) -> dict:
    out = {k: v for k, v in scan.items() if k != "frames"}
    out["frame_count"] = len(scan.get("frames", []))
    frames = scan.get("frames", [])
    if frames:
        target = scan["target"]["center"] if scan.get("target") else estimate_target(frames)[0].tolist()
        out["coverage"] = coverage(frames, target)
        out["estimated_center"] = [float(v) for v in target]
    out["ready_to_build"] = len(frames) >= MIN_FRAMES
    out["colmap"] = colmap_path() is not None
    return out


@router.get("")
def list_scans() -> dict:
    scans = []
    if ROOT.exists():
        for path in sorted(ROOT.glob("*/scan.json"), key=lambda p: p.stat().st_mtime, reverse=True)[:30]:
            try:
                scans.append(public(json.loads(path.read_text(encoding="utf-8"))))
            except (OSError, ValueError):
                continue
    return {"scans": scans, "colmap": colmap_path() is not None}


@router.post("", status_code=201)
def create(req: ScanCreate) -> dict:
    scan_id = uuid.uuid4().hex
    if req.mode == "held" and req.target_center is None:
        raise HTTPException(422, "A held scan needs the grip centre (target_center, in the wrist's frame)")
    scan = dict(scan_id=scan_id, name=req.name.strip() or "Scan", status="capturing", stage="Taking photos", progress=0.0,
                frames=[], target=None, result=None, error="", created_at=time.time(), mode=req.mode)
    if req.target_center is not None:
        scan["target"] = {"center": req.target_center, "radius": req.target_radius or .2}
    (folder(scan_id) / "images").mkdir(parents=True, exist_ok=True)
    write(scan)
    return public(scan)


@router.get("/{scan_id}")
def state(scan_id: str) -> dict:
    return public(read(scan_id))


@router.post("/{scan_id}/target")
def set_target(scan_id: str, req: ScanCreate) -> dict:
    if req.target_center is None:
        raise HTTPException(422, "Give target_center")
    return public(update(scan_id, target={"center": req.target_center, "radius": req.target_radius or .2}))


@router.post("/{scan_id}/frames")
def add_frame(scan_id: str, frame: FrameIn) -> dict:
    with LOCK:
        scan = read(scan_id)
        if scan["status"] not in ("capturing", "failed", "stopped"):
            raise HTTPException(409, "This scan is being built; start a new scan to add photos")
        if len(scan["frames"]) >= MAX_FRAMES:
            raise HTTPException(409, f"A scan holds at most {MAX_FRAMES} photos")
        try:
            data = base64.b64decode(frame.image_b64, validate=True)
        except ValueError as exc:
            raise HTTPException(422, "Photo is not base64") from exc
        if not data.startswith(b"\xff\xd8"):
            raise HTTPException(422, "Photos must be JPEG")
        if not all(math.isfinite(v) for v in frame.position + frame.rotation + (frame.world_position or []) + (frame.world_rotation or [])):
            raise HTTPException(422, "Camera pose must be finite")
        if scan.get("mode") == "held" and (frame.world_position is None or frame.world_rotation is None):
            raise HTTPException(422, "A held scan's photos need the camera's room pose too")
        if any(len(c) != 7 or not all(math.isfinite(v) for v in c) for c in frame.hands):
            raise HTTPException(422, "Each hand capsule is seven finite numbers")
        name = f"frame_{len(scan['frames']):03d}.jpg"
        (folder(scan_id) / "images" / name).write_bytes(data)
        entry = {"name": name, "position": frame.position, "rotation": frame.rotation,
                 "intrinsics": frame.intrinsics.model_dump(), "at": time.time()}
        if scan.get("mode") == "held":
            entry.update(world_position=frame.world_position, world_rotation=frame.world_rotation, grip=frame.grip, hands=frame.hands)
        scan["frames"].append(entry)
        scan["status"] = "capturing"
        write(scan)
        return public(scan)


@router.post("/{scan_id}/reconstruct", status_code=202)
def build(scan_id: str, req: ReconstructIn) -> dict:
    with LOCK:
        scan = read(scan_id)
        if scan_id in WORKERS:
            return public(scan)
        if len(scan["frames"]) < MIN_FRAMES:
            raise HTTPException(422, f"Take at least {MIN_FRAMES} photos around the object first ({len(scan['frames'])} so far)")
        if colmap_path() is None:
            raise HTTPException(503, "COLMAP is not installed on the PC (expected C:\\Tools\\colmap or COLMAP_PATH)")
        scan = update(scan_id, status="reconstructing", stage="Starting", progress=0.0, error="", result=None, started_at=time.time())
        worker = threading.Thread(target=reconstruct, args=(scan_id, req.quality, req.keep_ground), daemon=True, name=f"scan-{scan_id[:8]}")
        WORKERS[scan_id] = worker
        worker.start()
    return public(scan)


@router.post("/{scan_id}/stop")
def stop(scan_id: str) -> dict:
    scan = read(scan_id)
    if scan_id in WORKERS:
        STOPS.add(scan_id)
    return public(scan)


@router.get("/{scan_id}/mesh")
def mesh(scan_id: str) -> Response:
    path = folder(scan_id) / "scan.glb"
    if not path.exists():
        raise HTTPException(404, "This scan has no mesh yet")
    return Response(content=path.read_bytes(), media_type="model/gltf-binary")
