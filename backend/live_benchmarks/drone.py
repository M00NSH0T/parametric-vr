"""Quadcopter from library parts: open-loop climb, altitude hold and pitch through Test drive / fly.

Scene: 150 x 150 x 4 mm plate (mass at an assumed 1250 kg/m^3), a flight-controller stack, a LiPo
placed so the craft balances, four brushless motors fixed on the plate 78 mm out on each axis, and a
propeller auto-mated on each motor shaft with a Rotor thrust drive (max thrust from the propeller
generator's notes). Part masses are read from the generator notes.
Expected:
  1 open loop, all four rotors at 1.25 x the part-sum hover throttle, set while paused and spinning
    the same way (see below): vertical acceleration a = (sum T - m g) / m, with m the app's mass
    (from its weight report)
  2 altitude hold: thrust = weight; collective = W / sum Tmax (part-sum mass)
  3 pitch stick 0.5 (10 degree command): horizontal acceleration = g tan(tilt reached)

usage: python drone.py [--clear]
"""
import math
import re
import time

import bridge as b

ARM = 0.078
Y0 = 0.05                                               # build in the air: no floor contact at start
OPEN_LOOP = 1.25


def grams(notes):
    m = re.search(r"≈\s*([\d.]+)\s*g", notes or "")
    return float(m.group(1)) if m else 0.0


def weld(moving, target, p):
    b.mate(moving, target, "auto", p, [0, -1, 0], [0, 1, 0])


def frame_samples(n):
    sm = b.distinct_snapshots([frame["id"]], n)
    return ([s[0] for s in sm], [s[1][frame["id"]]["position_m"] for s in sm],
            [b.tilt_deg(s[1][frame["id"]]["rotation_xyzw"]) for s in sm])


def set_rotors(percent_of_max):
    """Thrust drive target is percent of max thrust; its sign sets the spin direction."""
    for prop, sign in props:
        b.drive(prop, "thrust", sign * percent_of_max, tmax)


b.prepare_workspace()
rep = b.Report("drone")
frame = b.create("box", {"width": 150, "depth": 150, "height": 4})
b.pose(frame, [0, Y0, 0])
masses = {"frame": 0.150 * 0.150 * 0.004 * 1250 * 1000}
fc, out = b.component("fc_stack")
masses["fc"] = grams(out["notes"])
lipo, out = b.component("lipo_battery")
masses["lipo"] = grams(out["notes"])
z_fc = 0.035
z_lipo = -z_fc * masses["fc"] / masses["lipo"]          # balance the stack against the battery
b.pose(fc, [0, Y0 + 0.004, z_fc])
weld(fc, frame, [0, Y0 + 0.004, z_fc])
b.pose(lipo, [0, Y0 + 0.004, z_lipo])
weld(lipo, frame, [0, Y0 + 0.004, z_lipo])
props, tmax = [], None
for i, (sx, sz) in enumerate(((-1, -1), (1, 1), (-1, 1), (1, -1))):
    x, z = sx * ARM, sz * ARM
    motor, out = b.component("brushless_motor")
    masses[f"motor{i}"] = grams(out["notes"])
    b.pose(motor, [x, Y0 + 0.004, z])
    weld(motor, frame, [x, Y0 + 0.004, z])
    prop, out = b.component("propeller")
    masses[f"prop{i}"] = grams(out["notes"])
    tmax = float(re.search(r"thrust ≈\s*([\d.]+)\s*N", out["notes"]).group(1))
    b.pose(prop, [x, Y0 + 0.020, z])
    b.mate(prop, motor, "auto", [x + 0.0025, Y0 + 0.0235, z], [-1, 0, 0], [1, 0, 0])
    props.append((prop, 1 if i < 2 else -1))             # diagonal pairs spin opposite ways
mass_g = sum(masses.values())
weight = mass_g / 1000 * b.G
hover = weight / (4 * tmax)
print(f"part-sum mass {mass_g:.1f} g, weight {weight:.3f} N, {tmax} N max per rotor (T/W {4 * tmax / weight:.1f}), "
      f"hover throttle {hover:.4f}")
rep.data.update(masses_g=masses, tmax_n=tmax, hover_throttle=hover)

# 1 open loop: set all four rotors while paused so they start together. They all spin the same way
# here: the craft's angular momentum then holds it level (and it yaws from the unbalanced drag
# torque). With the usual opposite diagonal pairs nothing holds the attitude, and a centre of mass
# about 0.03 mm off the rotor centre tips it over within 3 s, as it would an unstabilised real quad.
for prop, _ in props:
    b.drive(prop, "thrust", 100 * OPEN_LOOP * hover, tmax)
b.physics("gravity_on")
b.physics("run")
t, p, tilt = frame_samples(4)
a_open, _ = b.quadratic_fit(t, [y for _, y, _ in p])
rep.data["open_loop"] = {"heights_m": [y for _, y, _ in p], "tilt_deg": tilt}
b.physics("pause")
b.physics("reset")
time.sleep(0.5)
set_rotors(0.0001)                                      # idle: keeps each rotor's spin direction
b.physics("run")
time.sleep(1.0)

# 2 altitude hold
start = b.vehicle("start")
print(f"test fly: {start.get('kind')}, active {start.get('active')}")
b.vehicle("input", throttle=0.6, hold_s=1.5)
time.sleep(1.6)
for _ in range(5):
    last = b.vehicle("input", throttle=0, hold_s=1.0)
    time.sleep(0.8)
m_app = last["weight_n"] / b.G
rep.check("open loop vertical acceleration", (4 * OPEN_LOOP * hover * tmax - last["weight_n"]) / m_app, a_open, "m/s^2",
          f"tilt {tilt[0]:.2f} -> {tilt[-1]:.2f} deg over {t[-1] - t[0]:.1f} s")
rep.check("hover thrust", last["weight_n"], last["thrust_n"], "N",
          f"altitude error {(last['altitude_m'] - last['altitude_target_m']) * 1000:.1f} mm")
rep.check("hover collective", hover, last["collective"], "",
          f"app mass {m_app * 1000:.1f} g vs part sum {mass_g:.1f} g")

# 3 pitch
b.vehicle("input", throttle=0, pitch=0.5, hold_s=8)
time.sleep(1.0)
t, p, tilt = frame_samples(5)
ax, _ = b.quadratic_fit(t, [q[0] for q in p])
ay, _ = b.quadratic_fit(t, [q[1] for q in p])
az, _ = b.quadratic_fit(t, [q[2] for q in p])
th = sum(tilt) / len(tilt)
rep.check("pitch: horizontal acceleration", b.G * math.tan(math.radians(th)), math.hypot(ax, az), "m/s^2",
          f"tilt {th:.2f} deg for a 10 deg command; vertical {ay:+.3f} m/s^2")
b.vehicle("input", throttle=0, pitch=0, hold_s=0.5)
b.vehicle("stop")
b.physics("pause")
rep.save()
