"""Servo step response: an anchored Adafruit 1143 micro servo with a crank disc as its horn.

The horn auto-mates onto the servo spline; a Servo drive (0.22 N m cap) steps 0 -> +30 -> -45 -> 0 deg.
Expected: the settled angle equals the target, and 90 % of each step takes
0.9 * |step| / (60 deg / rated s) at the catalog's rated speed (seconds_per_60deg, a typical value
for this motor class, not supplier-verified). Timing is read from the 250 Hz motion CSV.

usage: python servo_step.py [--clear]   (needs the desktop editor: reads the motion CSV)
"""
import math
import time

import bridge as b

PART = "adafruit-1143"
EFFORT = 0.22
TARGETS = (30, -45, 0)
PIVOT = (0.0, 0.0287, 0.00515)      # spline, Unity local frame (catalog pivot with glTF x negated)
BASE_Y = 0.05

b.prepare_workspace()
rep = b.Report("servo_step")
rated = b.catalog_output(PART)["seconds_per_60deg"]
servo = b.hardware(PART)
b.pose(servo, [0, BASE_Y, 0])
b.anchor(servo)
horn, _ = b.component("crank_disk", {"base_diameter": 30, "base_height": 3, "feature_1_diameter": 5,
                                     "feature_2_diameter": 3, "feature_2_height": 4, "feature_2_x": 10})
spline_y = BASE_Y + PIVOT[1]
b.pose(horn, [0, spline_y - 0.002, PIVOT[2]])
b.mate(horn, servo, "auto", [0.0025, spline_y - 0.0005, PIVOT[2]], [-1, 0, 0], [1, 0, 0])
b.drive(horn, "servo", 0, EFFORT)
b.physics("gravity_on")
b.physics("run")
time.sleep(1.5)

if not b.EXPORTS.is_dir():
    raise SystemExit(f"{b.EXPORTS} not found: this check needs the desktop editor as the workbench")
old = set(b.EXPORTS.glob("robot-motion-*.csv"))
b.physics("record")
time.sleep(0.5)
settled = {}
for target in TARGETS:
    b.drive(horn, "servo", target, EFFORT)
    time.sleep(1.5)
    settled[target] = next(m for m in b.snap()["mates"] if m["a"] == horn["id"])["position"]
b.physics("record")
b.physics("pause")
time.sleep(0.5)
new = sorted(set(b.EXPORTS.glob("robot-motion-*.csv")) - old, key=lambda p: p.stat().st_mtime)
rows = [r for r in b.read_csv(new[-1]) if r["part_id"] == horn["id"] and r["drive"] == "servo"]
t = [float(r["time_s"]) for r in rows]
a = [math.degrees(float(r["position_rad_or_m"])) for r in rows]
goal = [float(r["target"]) for r in rows]
w = [math.degrees(float(r["velocity_rad_s_or_m_s"])) for r in rows]
for i in range(1, len(rows)):
    if goal[i] == goal[i - 1]:
        continue
    start, target, a0 = t[i], goal[i], a[i]
    j = next((k for k in range(i, len(rows)) if abs(a[k] - a0) >= 0.9 * abs(target - a0)), None)
    window = range(i, min(len(rows), i + 300))
    overshoot = max(0.0, max((a[k] - target) * (1 if target > a0 else -1) for k in window))
    rep.check(f"step {a0:+.0f} -> {target:+.0f} deg: 90 % time", 0.9 * abs(target - a0) * rated / 60,
              t[j] - start if j is not None else None, "s",
              f"peak {max(abs(w[k]) for k in window):.0f} deg/s; overshoot {overshoot:.2f} deg")
for target, pos in settled.items():
    rep.check(f"settled angle at {target:+d} deg", None, pos, "deg", f"error {pos - target:+.2f} deg")
rep.data.update(rated_s_per_60=rated, csv=str(new[-1]))
rep.save()
