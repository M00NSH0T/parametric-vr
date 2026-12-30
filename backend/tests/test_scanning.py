"""Photogrammetry scans: sessions, photos with poses, coverage, and the fit/crop/export of a reconstruction."""
import base64
import io
import math

import numpy as np
import pytest
import trimesh
from fastapi.testclient import TestClient
from PIL import Image

from app import scanning
from app.main import app

client = TestClient(app)


@pytest.fixture(autouse=True)
def isolated(tmp_path, monkeypatch):
    monkeypatch.setattr(scanning, "ROOT", tmp_path / "scans")


def jpeg():
    buffer = io.BytesIO()
    Image.new("RGB", (64, 48), (120, 80, 40)).save(buffer, "JPEG")
    return base64.b64encode(buffer.getvalue()).decode()


def look_at(position, target):
    """Unity rotation (x, y, z, w) turning +z toward the target."""
    d = np.asarray(target, float) - np.asarray(position, float)
    d /= np.linalg.norm(d)
    z = np.array([0, 0, 1.0])
    axis = np.cross(z, d)
    s = np.linalg.norm(axis)
    angle = math.atan2(s, z @ d)
    axis = axis / s if s > 1e-9 else np.array([1.0, 0, 0])
    return [*(axis * math.sin(angle / 2)), math.cos(angle / 2)]


def frame(position, target=(0, 1, .5)):
    return {"image_b64": jpeg(), "position": list(position), "rotation": look_at(position, target),
            "intrinsics": {"fx": 50, "fy": 50, "cx": 32, "cy": 24, "width": 64, "height": 48}}


def test_photos_with_poses_build_coverage_and_find_the_object():
    scan = client.post("/scans", json={"name": "Bracket"}).json()
    sid = scan["scan_id"]
    assert scan["status"] == "capturing" and scan["frame_count"] == 0 and not scan["ready_to_build"]
    for k in range(8):
        a = k * math.tau / 8
        state = client.post(f"/scans/{sid}/frames", json=frame((.4 * math.sin(a), 1.25, .5 + .4 * math.cos(a)))).json()
    assert state["frame_count"] == 8
    assert state["coverage"]["directions_covered"] == 8 and state["coverage"]["high_views"] == 8
    assert np.allclose(state["estimated_center"], [0, 1, .5], atol=1e-3)
    too_few = client.post(f"/scans/{sid}/reconstruct", json={"quality": "fast"})
    assert too_few.status_code == 422 and "at least 12" in too_few.json()["detail"]
    bad = frame((0, 1, 0))
    bad["image_b64"] = base64.b64encode(b"not a jpeg").decode()
    assert client.post(f"/scans/{sid}/frames", json=bad).status_code == 422
    assert client.get("/scans").json()["scans"][0]["scan_id"] == sid
    assert client.get("/scans/" + "0" * 32).status_code == 404


def test_reconstruction_is_fitted_to_headset_positions_cropped_and_grounded(tmp_path):
    """A box 80 x 50 x 30 mm standing on a table, as COLMAP would return it: in its own arbitrary frame and scale."""
    scan = client.post("/scans", json={"name": "Box", "target_center": [.2, 1.025, 1.6], "target_radius": .15}).json()
    sid = scan["scan_id"]
    box = trimesh.creation.box(extents=[.08, .05, .03])
    box = box.subdivide().subdivide()
    table = trimesh.creation.box(extents=[.3, .002, .3])
    table.apply_translation([0, -.026, 0])
    clutter = trimesh.creation.icosphere(radius=.02)
    clutter.apply_translation([.6, 0, 0])  # outside the crop
    scene = trimesh.util.concatenate([box, table.subdivide().subdivide().subdivide(), clutter])
    unity = scene.vertices + [.2, 1.025, 1.6]
    right_handed = (scanning.FLIP @ unity.T).T
    # COLMAP frame: right-handed = s R v + t, with an arbitrary similarity.
    s, angle = 3.7, .9
    r = np.array([[math.cos(angle), -math.sin(angle), 0], [math.sin(angle), math.cos(angle), 0], [0, 0, 1]])
    t = np.array([.3, -.2, 1.1])
    sfm = ((r.T @ (right_handed - t).T) / s).T
    ply = tmp_path / "meshed.ply"
    # Mirroring z turns the outward faces inward; COLMAP's own meshes face outward in its right-handed frame.
    trimesh.Trimesh(vertices=sfm, faces=scene.faces[:, ::-1], process=False).export(ply)
    result = scanning.finish_mesh(sid, ply, s, r, t, keep_ground=False)
    assert result["size_mm"] == pytest.approx([80, 50, 30], abs=.6)
    assert result["center"] == pytest.approx([.2, 1.025, 1.6], abs=1e-3)
    assert result["ground_height"] == pytest.approx(1.0, abs=.004)
    glb = client.get(f"/scans/{sid}/mesh")
    assert glb.status_code == 200 and glb.content[:4] == b"glTF"
    loaded = trimesh.load(io.BytesIO(glb.content), file_type="glb", force="mesh")
    assert loaded.extents * 1000 == pytest.approx([80, 50, 30], abs=.6)
    assert loaded.volume > 0  # faces still point outward after the axis change


def test_alignment_recovers_scale_and_reports_agreement():
    rng = np.random.default_rng(3)
    headset = rng.normal(size=(20, 3))
    angle = .4
    r = np.array([[1, 0, 0], [0, math.cos(angle), -math.sin(angle)], [0, math.sin(angle), math.cos(angle)]])
    sfm = ((r.T @ (headset - [1, 2, 3]).T) / .25).T
    scale, rotation, translation = scanning.umeyama(sfm, headset)
    assert scale == pytest.approx(.25) and np.allclose(rotation, r)
    assert np.allclose((scale * (rotation @ sfm.T)).T + translation, headset)


def test_build_needs_colmap(monkeypatch):
    monkeypatch.setattr(scanning, "colmap_path", lambda: None)
    sid = client.post("/scans", json={}).json()["scan_id"]
    for k in range(12):
        a = k * math.tau / 12
        client.post(f"/scans/{sid}/frames", json=frame((.4 * math.sin(a), 1.25, .5 + .4 * math.cos(a))))
    response = client.post(f"/scans/{sid}/reconstruct", json={"quality": "fast"})
    assert response.status_code == 503 and "COLMAP" in response.json()["detail"]


def test_held_masks_keep_the_turning_part_and_drop_the_room_and_hands():
    """HSET-40: with the head still, the room behind stays the same from photo to photo while the held part changes;
    only the part is kept, and the hand (tracked capsules) is blacked out."""
    import numpy as np
    from app.scanning import held_masks
    rng = np.random.default_rng(3)
    h, w = 480, 640

    def blocks(rows, cols):   # 8-pixel blocks: photo-like texture rather than per-pixel noise
        return np.kron(rng.random((-(-rows // 8), -(-cols // 8), 3)) * 255, np.ones((8, 8, 1)))[:rows, :cols].astype(np.uint8)
    room = blocks(h, w)
    k = {"fx": 500.0, "fy": 500.0, "cx": 320.0, "cy": 240.0, "width": w, "height": h}
    images, frames = [], []
    for i in range(5):
        picture = room.copy()
        picture[160:320, 240:400] = blocks(160, 160)   # the part, turned a little each photo
        images.append(picture)
        frames.append({"position": [0, 0, -.4], "rotation": [0, 0, 0, 1], "intrinsics": k, "world_rotation": [0, 0, 0, 1],
                       "grip": 0, "hands": [[.06, -.07, .4, .09, -.1, .4, .01]]})
    keeps, features = held_masks(images, frames, np.zeros(3), .25)
    part = np.zeros((h, w), bool)
    part[160:320, 240:400] = True
    near = np.zeros((h, w), bool)
    near[130:350, 210:430] = True
    assert features[2][part].mean() > .7                    # the part is kept for matching
    assert keeps[2][part].mean() > .95                       # and for the surface
    assert keeps[2][~near].mean() < .02                      # the room behind it is blacked out
    assert not keeps[2][240 + 100, 320 + 85]                 # the hand at about (395, 340) is blacked out
