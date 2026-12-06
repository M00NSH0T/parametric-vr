"""Compound pendulum period and rotary-motor speed tracking in live PhysX.

Scene: a 40 mm anchored block with a 10 x 10 x 200 mm bar on a revolute mate, pivot 95 mm from the
bar's centre of mass. Released from 10 degrees.
Expected: T = 2 pi sqrt(I_pivot / (m g d)) (1 + theta0^2 / 16), with theta0 the measured amplitude;
the bar's density cancels. Then a Rotary motor drive holds 300, 600 and 1000 rpm without gravity.

usage: python pendulum_motor.py [--clear]   (needs the desktop editor: reads the motion CSV)
"""
import math

import bridge as b

L, W, D_PIVOT = 0.200, 0.010, 0.095

b.prepare_workspace()
rep = b.Report("pendulum_motor")
base = b.create("box", {"width": 40, "depth": 40, "height": 40})
b.pose(base, [0, 1.5, 0.65])
b.anchor(base)
bar = b.create("box", {"width": 10, "depth": 10, "height": 200})
b.pose(bar, [0, 1.325, 0.625])
pivot = [0, 1.52, 0.63]
mate = b.mate(bar, base, "revolute", pivot, [0, 0, 1], [0, 0, -1])
base = b.model(base["id"])
world_pivot = [base["position_m"][i] + mate["anchor_b_m"][i] for i in range(3)]

# Pendulum: rotate the bar 10 degrees about the pivot, release, record 5 s.
bar = b.model(bar["id"])
q = b.qaxis([0, 0, 1], 10)
rel = b.qrot(q, [bar["position_m"][i] - world_pivot[i] for i in range(3)])
b.run("workshop_pose", {"model_id": bar["id"], "position_m": [world_pivot[i] + rel[i] for i in range(3)],
                        "rotation_xyzw": b.qmul(q, bar["rotation_xyzw"])})
rows = b.record(5.0, gravity=True)
pts = [(float(r["time_s"]), float(r["position_rad_or_m"])) for r in rows if r["part_id"] == bar["id"]]
mean = sum(a for _, a in pts) / len(pts)
cross = []
for (t0, a0), (t1, a1) in zip(pts, pts[1:]):
    a0, a1 = a0 - mean, a1 - mean
    if (a0 < 0) != (a1 < 0):
        cross.append(t0 + (t1 - t0) * -a0 / (a1 - a0))
half = [y - x for x, y in zip(cross, cross[1:])]
T_meas = 2 * sum(half) / len(half) if half else None
first = max(abs(a - mean) for t, a in pts if t < pts[0][0] + 1.0)
last = max(abs(a - mean) for t, a in pts if t > pts[-1][0] - 1.0)
I_over_m = (L * L + W * W) / 12 + D_PIVOT ** 2
T_theory = 2 * math.pi * math.sqrt(I_over_m / (b.G * D_PIVOT)) * (1 + first ** 2 / 16)
rep.check("pendulum period", T_theory, T_meas, "s",
          f"amplitude {math.degrees(first):.2f} -> {math.degrees(last):.2f} deg over {pts[-1][0] - pts[0][0]:.1f} s")
rep.data["pendulum"] = {"crossings": len(cross), "amplitude_first_deg": math.degrees(first),
                        "amplitude_last_deg": math.degrees(last)}
b.physics("reset")

# Motor speed tracking: mean speed over the second half of each 2.5 s run.
for rpm in (300, 600, 1000):
    b.drive(bar, "motor", rpm, 0.5)
    rows = b.record(2.5, gravity=False)
    v = [float(r["velocity_rad_s_or_m_s"]) for r in rows if r["part_id"] == bar["id"]]
    tail = v[len(v) // 2:]
    meas = abs(sum(tail) / len(tail)) * 60 / (2 * math.pi)
    spread = (max(tail) - min(tail)) * 60 / (2 * math.pi)
    rep.check(f"motor speed at {rpm} rpm", rpm, meas, "rpm", f"spread {spread:.1f} rpm")
    b.physics("reset")
b.drive(bar, "off", 0)
rep.save()
