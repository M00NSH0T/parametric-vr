"""Four-wheel-drive car without steering: straight-line speed and skid steer through Test drive.

Scene: four Adafruit 3777 TT motors fixed under a 100 x 160 x 5 mm plate, a 65 mm library wheel
auto-mated on each motor shaft, every wheel on a Rotary motor drive (120 rpm, 0.08 N m cap).
Expected: straight speed v = 2 pi r n = 0.408 m/s at throttle 1. Skid steer is qualitative: steer
alone should spin the car in place; throttle with steer should arc toward the stick.

usage: python car_4wd.py [--clear]
"""
import math
import time

import bridge as b

R_WHEEL, Y_AXLE, CHASSIS_Y, RPM = 0.0325, 0.0325, 0.0437, 120

b.prepare_workspace()
rep = b.Report("car_4wd")
chassis = b.create("box", {"width": 100, "depth": 160, "height": 5})
b.pose(chassis, [0, CHASSIS_Y, 0])
wheels = []
for sx in (-1, 1):
    for z in (-0.06, 0.06):
        tt = b.hardware("adafruit-3777")
        b.pose(tt, [sx * 0.035, Y_AXLE, z], [0.5, 0.5, 0.5, 0.5])
        b.mate(tt, chassis, "auto", [sx * 0.035, CHASSIS_Y, z], [0, 1, 0], [0, -1, 0])
        w, _ = b.component("wheel")
        b.pose(w, [sx * 0.040, Y_AXLE, z], b.qaxis([0, 0, 1], -90 * sx))
        b.mate(w, tt, "auto", [sx * 0.053, Y_AXLE + 0.0027, z], [0, -1, 0], [0, 1, 0])
        wheels.append(w)
for w in wheels:
    b.drive(w, "motor", RPM, 0.08)
b.physics("gravity_on")
b.physics("run")
time.sleep(1.0)
start = b.vehicle("start")
print(f"test drive: {start.get('kind')}, active {start.get('active')}")


def measure(throttle, steer):
    b.vehicle("input", throttle=throttle, steer=steer, hold_s=30)
    time.sleep(1.5)
    sm = b.distinct_snapshots([chassis["id"]], 4)
    t = [s[0] for s in sm]
    p = [s[1][chassis["id"]]["position_m"] for s in sm]
    yaw = [b.yaw_deg(s[1][chassis["id"]]["rotation_xyzw"]) for s in sm]
    turn = sum((yaw[i + 1] - yaw[i] + 180) % 360 - 180 for i in range(len(yaw) - 1)) / (t[-1] - t[0])
    path = sum(math.dist(p[i], p[i + 1]) for i in range(len(p) - 1)) / (t[-1] - t[0])
    return path, turn, math.dist(p[0], p[-1]), t[-1] - t[0]


speed, turn, _, _ = measure(1, 0)
rep.check("straight speed", 2 * math.pi * R_WHEEL * RPM / 60, speed, "m/s", f"yaw drift {turn:+.1f} deg/s")
_, turn, moved, span = measure(0, 1)
rep.check("steer only: yaw rate", None, turn, "deg/s", f"centre moved {moved * 100:.1f} cm in {span:.1f} s (spins in place)")
speed, turn, _, _ = measure(1, 0.5)
rep.check("throttle 1 + steer 0.5: yaw rate", None, turn, "deg/s",
          f"speed {speed:.3f} m/s; {'right' if turn > 0 else 'left'} turn (positive yaw turns right)")
b.vehicle("stop")
b.physics("pause")
rep.save()
