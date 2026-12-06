"""Drive a running Unity workbench through the backend's MCP endpoint (shared by the live benchmarks).

Environment:
  PVR_BACKEND_URL  backend base URL, default http://127.0.0.1:8001 (the project server on this PC)
  PVR_RUNTIME_ID   which workbench to drive when more than one is connected

Commands are queued by the backend and acknowledged by Unity about 2 s later; `run` waits for that.
The app posts a snapshot about once a second, so motion is read from distinct snapshots
(`distinct_snapshots`) or from the 250 Hz motion CSV (`record`). The CSV is written by Unity on the
machine running the workbench, so CSV-based checks need the desktop editor, not a headset.
"""
from __future__ import annotations

import csv
import json
import math
import os
import sys
import time
import urllib.request
from pathlib import Path

BASE = os.environ.get("PVR_BACKEND_URL", "http://127.0.0.1:8001").rstrip("/")
RUNTIME = os.environ.get("PVR_RUNTIME_ID", "")
EXPORTS = Path(os.path.expandvars(r"%USERPROFILE%\AppData\LocalLow\ParametricVR\Parametric VR\exports"))
RESULTS = Path(__file__).resolve().parents[1] / "output" / "live_benchmarks"
CATALOG = Path(__file__).resolve().parents[1] / "app" / "data" / "hardware" / "catalog.json"
G = 9.81
# Tools that are not queued for a runtime, so take no runtime_id.
_NO_RUNTIME = {"workshop_result", "workshop_inspect", "cad_component"}


def call(tool: str, args: dict | None = None):
    """One MCP tools/call; returns the tool's structured result."""
    args = dict(args or {})
    if RUNTIME and tool.startswith("workshop_") and tool not in _NO_RUNTIME:
        args.setdefault("runtime_id", RUNTIME)
    body = json.dumps({"jsonrpc": "2.0", "id": 1, "method": "tools/call",
                       "params": {"name": tool, "arguments": args}}).encode()
    req = urllib.request.Request(BASE + "/mcp/", body, {"Content-Type": "application/json",
                                                        "Accept": "application/json, text/event-stream"})
    with urllib.request.urlopen(req, timeout=300) as r:
        data = json.loads(r.read().decode())
    res = data.get("result", data)
    if isinstance(res, dict) and res.get("isError"):
        raise RuntimeError(f"{tool}: {res.get('content', [{}])[0].get('text', '')[:800]}")
    if isinstance(res, dict) and res.get("structuredContent") is not None:
        return res["structuredContent"].get("result", res["structuredContent"])
    if isinstance(res, dict) and res.get("content"):
        txt = res["content"][0].get("text", "")
        try:
            return json.loads(txt)
        except ValueError:
            return txt
    return res


def run(tool: str, args: dict | None = None):
    """Call a workshop_* tool and wait for Unity's acknowledgement; returns its result."""
    out = call(tool, args)
    if not (isinstance(out, dict) and out.get("command_id")):
        return out
    cid = out["command_id"]
    for _ in range(600):
        time.sleep(0.4)
        out = call("workshop_result", {"command_id": cid})
        if out.get("status") not in ("queued", "pending", "running", "delivered"):
            break
    if out.get("status") != "completed":
        raise RuntimeError(f"{tool} {json.dumps(args)[:200]} -> {out.get('status')}: {out.get('error')}")
    return out.get("result")


def snap() -> dict:
    """The connected workbench's latest snapshot."""
    if RUNTIME:
        r = call("workshop_inspect", {"runtime_id": RUNTIME})
        if not r.get("online"):
            raise RuntimeError(f"runtime {RUNTIME} is not online")
        return r["snapshot"]
    live = [r for r in call("workshop_inspect")["runtimes"] if r["online"]]
    if len(live) != 1:
        raise RuntimeError(f"{len(live)} workbenches are online; connect exactly one or set PVR_RUNTIME_ID")
    return live[0]["snapshot"]


def models() -> list[dict]:
    return snap()["models"]


def model(id: str) -> dict | None:
    return next((m for m in models() if m["id"] == id), None)


def _new_part(before: set[str]) -> dict:
    created = [m for m in models() if m["id"] not in before]
    if not created:
        raise RuntimeError("the command produced no part")
    return created[0]


def prepare_workspace() -> None:
    """Every benchmark builds its own scene. Refuse to delete existing parts unless --clear was given."""
    existing = models()
    if existing and "--clear" not in sys.argv:
        sys.exit(f"The workspace has {len(existing)} part(s). This benchmark deletes every part before it builds "
                 "its scene: save your work, then run again with --clear.")
    for m in existing:
        run("workshop_delete", {"model_id": m["id"]})


def create(template: str, dims_mm: dict | None = None) -> dict:
    before = {m["id"] for m in models()}
    run("workshop_create", {"template": template})
    m = _new_part(before)
    for k, v in (dims_mm or {}).items():
        run("workshop_dimension", {"model_id": m["id"], "parameter": k, "value": v, "unit": "mm"})
    return model(m["id"])


def component(kind: str, values: dict | None = None) -> tuple[dict, dict]:
    """Generate a parametric component on the backend and import it; returns (part, generator output)."""
    out = call("cad_component", {"kind": kind, "values": values or {}})
    before = {m["id"] for m in models()}
    run("workshop_import_model", {"model_id": out["id"] if "id" in out else out["model_id"]})
    return model(_new_part(before)["id"]), out


def hardware(part_id: str) -> dict:
    before = {m["id"] for m in models()}
    run("workshop_insert_hardware", {"part_id": part_id})
    return _new_part(before)


def catalog_output(part_id: str) -> dict:
    """The catalog's output-shaft block (ratings, pivot) for a hardware part."""
    entries = json.loads(CATALOG.read_text(encoding="utf-8"))
    return next(e for e in entries if e["id"] == part_id).get("output", {})


def pose(m: dict, position_m, rotation_xyzw=(0, 0, 0, 1)) -> None:
    run("workshop_pose", {"model_id": m["id"], "position_m": list(position_m), "rotation_xyzw": list(rotation_xyzw)})


def anchor(m: dict, locked: bool = True) -> None:
    run("workshop_anchor", {"model_id": m["id"], "locked": locked})


def mate(moving: dict, target: dict, kind: str, point_m, moving_normal, target_normal, target_point_m=None) -> dict | None:
    """Mate two parts at a world point; returns the new mate (or None) and prints the kind the app chose."""
    before = {(x["a"], x["b"]) for x in snap()["mates"]}
    run("workshop_mate", {"moving_id": moving["id"], "target_id": target["id"], "kind": kind,
                          "moving_point_m": list(point_m), "target_point_m": list(target_point_m or point_m),
                          "moving_normal": list(moving_normal), "target_normal": list(target_normal)})
    s = snap()
    new = next((x for x in s["mates"] if (x["a"], x["b"]) not in before), None)
    got = new["kind"] if new else "none (" + s["status"][:80] + ")"
    print(f"  mate {moving['name']} -> {target['name']}: asked {kind}, got {got}")
    return new


def drive(m: dict, mode: str, target: float, effort: float | None = None) -> None:
    args = {"model_id": m["id"] if isinstance(m, dict) else m, "mode": mode, "target": target}
    if effort is not None:
        args["effort"] = effort
    run("workshop_drive", args)


def physics(action: str):
    return run("workshop_physics", {"action": action})


def vehicle(action: str, **kw):
    return run("workshop_vehicle", {"action": action, **kw})


def read_csv(path: Path) -> list[dict]:
    with open(path, newline="") as f:
        return list(csv.DictReader(f))


def record(seconds: float, gravity: bool = True) -> list[dict]:
    """Run physics with gravity on or off, record the 250 Hz motion CSV for `seconds`, pause; return its rows."""
    if not EXPORTS.is_dir():
        raise RuntimeError(f"{EXPORTS} not found: CSV recording needs the desktop editor as the workbench")
    old = set(EXPORTS.glob("robot-motion-*.csv"))
    physics("gravity_on" if gravity else "gravity_off")
    physics("run")
    physics("record")
    time.sleep(seconds)
    physics("record")
    physics("pause")
    time.sleep(0.5)
    new = sorted(set(EXPORTS.glob("robot-motion-*.csv")) - old, key=os.path.getmtime)
    if not new:
        raise RuntimeError("no motion CSV was written")
    return read_csv(new[-1])


def distinct_snapshots(ids: list[str], n: int) -> list[tuple[float, dict]]:
    """n snapshots with distinct simulation times: [(simulation_time_s, {id: model})]."""
    out, last = [], None
    while len(out) < n:
        s = snap()
        if s["simulation_time_s"] != last:
            last = s["simulation_time_s"]
            ms = {m["id"]: m for m in s["models"]}
            out.append((last, {i: ms[i] for i in ids}))
        time.sleep(0.1)
    return out


def quadratic_fit(ts, ys) -> tuple[float, float]:
    """Least-squares y = y0 + v t + a t^2 / 2; returns (a, v)."""
    import numpy as np
    c = np.polyfit(np.array(ts) - ts[0], np.array(ys), 2)
    return 2 * c[0], c[1]


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return [aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz]


def qaxis(axis, deg):
    n = math.sqrt(sum(c * c for c in axis))
    s = math.sin(math.radians(deg) / 2)
    return [axis[0] / n * s, axis[1] / n * s, axis[2] / n * s, math.cos(math.radians(deg) / 2)]


def qrot(q, v):
    x, y, z, w = q
    return qmul(qmul(q, [v[0], v[1], v[2], 0]), [-x, -y, -z, w])[:3]


def tilt_deg(q) -> float:
    """Angle between a body's up axis and world up."""
    x, y, z, w = q
    return math.degrees(math.acos(max(-1.0, min(1.0, 1 - 2 * (x * x + z * z)))))


def yaw_deg(q) -> float:
    x, y, z, w = q
    return math.degrees(math.atan2(2 * (w * y + x * z), 1 - 2 * (y * y + x * x)))


class Report:
    """Collects expected-vs-measured rows, prints them as a table and saves them with any raw data."""

    def __init__(self, name: str):
        self.name, self.rows, self.data = name, [], {}

    def check(self, label: str, expected: float | None, measured: float | None, unit: str = "", note: str = "") -> None:
        err = (measured / expected - 1) * 100 if expected and measured is not None else None
        self.rows.append({"check": label, "expected": expected, "measured": measured, "unit": unit,
                          "error_pct": err, "note": note})
        e = "n/a" if expected is None else f"{expected:.4g}"
        m = "n/a" if measured is None else f"{measured:.4g}"
        pct = "" if err is None else f"  ({err:+.1f} %)"
        print(f"  {label}: expected {e} {unit}, measured {m} {unit}{pct}{'  ' + note if note else ''}")

    def save(self) -> Path:
        RESULTS.mkdir(parents=True, exist_ok=True)
        path = RESULTS / f"{self.name}-{time.strftime('%Y%m%d-%H%M%S')}.json"
        path.write_text(json.dumps({"benchmark": self.name, "backend": BASE, "checks": self.rows, "data": self.data},
                                   indent=1, default=str), encoding="utf-8")
        print(f"saved {path}")
        return path
