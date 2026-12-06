"""Microcontroller car: rear TT drive, servo-steered front axle, camera, Arduino UNO and a 2S pack.

Scene: 100 x 160 x 5 mm plate; two Adafruit 3777 TT motors at the rear with 65 mm library wheels;
an Adafruit 1143 micro servo upside down under the nose with a steering_axle component on its spline
and the front wheels on its stub axles; a PiCowbell camera (adafruit-5945) on the nose, an UNO and
a 2S 1000 mAh pack on top. Every mate is "auto".
Expected: straight speed v = 2 pi r n = 0.408 m/s at throttle 1; turning radius of the rear-axle
centre R = L / tan(delta), with L the wheelbase read back from the scene (wheels snap onto the real
motor shafts) and delta the servo angle actually reached. Camera frames are saved as PNGs by the
workbench (in its exports folder) at rest and in the full-lock turn.

usage: python car_steered.py [--clear]
"""
import math
import time

import numpy as np

import bridge as b

R_WHEEL, Y_AXLE, CHASSIS_Y, Z_FRONT, Z_REAR, RPM = 0.0325, 0.0325, 0.0437, 0.06, -0.06, 120
TOP = CHASSIS_Y + 0.005
MAX_STEER_DEG = 30


def circle(points):
    """Least-squares circle through (x, z) points: (radius, worst residual)."""
    x, z = np.array(points)[:, 0], np.array(points)[:, 1]
    c = np.linalg.lstsq(np.c_[2 * x, 2 * z, np.ones(len(x))], x * x + z * z, rcond=None)[0]
    r = math.sqrt(c[2] + c[0] ** 2 + c[1] ** 2)
    return r, float(np.abs(np.hypot(x - c[0], z - c[1]) - r).max())


b.prepare_workspace()
rep = b.Report("car_steered")
chassis = b.create("box", {"width": 100, "depth": 160, "height": 5})
b.pose(chassis, [0, CHASSIS_Y, 0])
rear = []
for sx in (-1, 1):
    tt = b.hardware("adafruit-3777")
    b.pose(tt, [sx * 0.035, Y_AXLE, Z_REAR], [0.5, 0.5, 0.5, 0.5])
    b.mate(tt, chassis, "auto", [sx * 0.035, CHASSIS_Y, Z_REAR], [0, 1, 0], [0, -1, 0])
    w, _ = b.component("wheel")
    b.pose(w, [sx * 0.040, Y_AXLE, Z_REAR], b.qaxis([0, 0, 1], -90 * sx))
    b.mate(w, tt, "auto", [sx * 0.053, Y_AXLE + 0.0027, Z_REAR], [0, -1, 0], [0, 1, 0])
    rear.append(w)
# Steering: servo upside down under the nose, spline pointing down onto the axle hub.
servo = b.hardware("adafruit-1143")
b.pose(servo, [0, CHASSIS_Y, Z_FRONT - 0.00515], [0, 0, 1, 0])
b.mate(servo, chassis, "auto", [0, CHASSIS_Y, Z_FRONT - 0.00515], [0, 1, 0], [0, -1, 0])
y_beam = CHASSIS_Y - 0.0267 - 0.0005 - 0.009
axle, _ = b.component("steering_axle", {"op1_boss_z": round((Y_AXLE - y_beam) * 1000, 2)})
b.pose(axle, [0, y_beam, Z_FRONT])
b.mate(axle, servo, "auto", [0.0025, y_beam + 0.0075, Z_FRONT], [-1, 0, 0], [1, 0, 0])
for sx in (-1, 1):
    w, _ = b.component("wheel")
    b.pose(w, [sx * 0.040, Y_AXLE, Z_FRONT], b.qaxis([0, 0, 1], -90 * sx))
    b.mate(w, axle, "auto", [sx * 0.053, Y_AXLE + 0.0026, Z_FRONT], [0, -1, 0], [0, 1, 0])
cam = b.hardware("adafruit-5945")
b.pose(cam, [0, TOP + 0.0105, 0.068], [0.70710678, 0, 0, 0.70710678])
b.mate(cam, chassis, "auto", [0, TOP, 0.0688], [0, -1, 0], [0, 1, 0])
uno = b.hardware("arduino-uno-r3-pcb")
b.pose(uno, [0, TOP, -0.01])
b.mate(uno, chassis, "auto", [0, TOP, -0.01], [0, -1, 0], [0, 1, 0])
pack, _ = b.component("lipo_battery", {"cells": 2, "capacity": 1000, "length": 70, "width": 30, "height": 15})
b.pose(pack, [0, TOP, -0.06])
b.mate(pack, chassis, "auto", [0, TOP, -0.06], [0, -1, 0], [0, 1, 0])

# Real geometry: auto mate snaps the wheels onto the actual TT shafts, so read where they ended up.
ms = {m["id"]: m for m in b.models()}
z_rear = sum(ms[w["id"]]["position_m"][2] for w in rear) / 2
x_rear = sum(ms[w["id"]]["position_m"][0] for w in rear) / 2
wheelbase = ms[axle["id"]]["position_m"][2] - z_rear
axle_local = [x_rear, Y_AXLE - CHASSIS_Y, z_rear]            # rear-axle centre in the chassis frame
print(f"wheelbase {wheelbase * 1000:.1f} mm")
rep.data["wheelbase_m"] = wheelbase

for w in rear:
    b.drive(w, "motor", RPM, 0.08)
b.drive(axle, "servo", 0, 0.22)
b.physics("gravity_on")
b.physics("run")
time.sleep(1.5)
b.run("workshop_camera", {"action": "start", "model_id": cam["id"]})
rep.data["frames"] = [b.run("workshop_camera", {"action": "capture"}).get("path")]
start = b.vehicle("start")
print(f"test drive: {start.get('kind')}, active {start.get('active')}")

b.vehicle("input", throttle=1, steer=0, hold_s=30)
time.sleep(1.0)
sm = b.distinct_snapshots([chassis["id"]], 3)
speed = math.dist(sm[0][1][chassis["id"]]["position_m"], sm[-1][1][chassis["id"]]["position_m"]) / (sm[-1][0] - sm[0][0])
rep.check("straight speed", 2 * math.pi * R_WHEEL * RPM / 60, speed, "m/s")

for steer in (1.0, 0.5):
    b.vehicle("input", throttle=1, steer=steer, hold_s=30)
    time.sleep(2.5)
    sm = b.distinct_snapshots([chassis["id"]], 7)
    pts = []
    for _, m in sm:
        c = m[chassis["id"]]
        a = np.array(c["position_m"]) + np.array(b.qrot(c["rotation_xyzw"], axle_local))
        pts.append((a[0], a[2]))
    r, worst = circle(pts)
    yaw = [b.yaw_deg(m[chassis["id"]]["rotation_xyzw"]) for _, m in sm]
    turn = sum((yaw[i + 1] - yaw[i] + 180) % 360 - 180 for i in range(len(yaw) - 1))
    report = b.vehicle("input", throttle=1, steer=steer, hold_s=30)
    delta = next(m for m in b.snap()["mates"] if m["a"] == axle["id"])["position"]
    rep.check(f"turning radius at steer {steer}", wheelbase / math.tan(math.radians(abs(delta))), r, "m",
              f"servo {delta:+.1f} deg of {MAX_STEER_DEG * steer:.0f} commanded; app's own radius "
              f"{report.get('turn_radius_m')}; {'right' if turn > 0 else 'left'} turn; fit residual {worst * 1000:.1f} mm")
    if steer == 1.0:
        rep.data["frames"].append(b.run("workshop_camera", {"action": "capture"}).get("path"))
print("camera frames (on the workbench machine):", rep.data["frames"])
b.run("workshop_camera", {"action": "stop"})
b.vehicle("stop")
b.physics("pause")
rep.save()
