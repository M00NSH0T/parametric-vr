"""Single-cylinder air motor from library parts, run on compressed air against a brake (a dyno).

Scene: library air cylinder (20 mm bore) and a 5 mm shaft anchored, piston, connecting rod and crank
disc; the cylinder is vertical with the crank above it on a shaft along +X. The default build has a
100 mm rod and a 120 x 16 mm crank disc as a flywheel (about 0.49 kg), which carries the crank
through dead centre under load; --no-flywheel uses a 60 mm rod and the small default disc (it stalls
at a dead centre as soon as it is braked, as a real single cylinder would).

Expected, steady state (flywheel ripple ignored, no inertia data needed): an ideally timed
double-acting cylinder does work F * 4R per revolution, so F * 4R = T_brake * 2 pi, with the app's
averaged law F = p A (1 - vbar / 2 m/s) and rpm = 60 vbar / (4R). This checks PhysX against the app's
own lumped pneumatic law, not a measured air motor. "Slider-crank rms" compares the recorded piston
position with the exact slider-crank position for the recorded crank angle.

usage: python air_motor.py [--clear] [--no-flywheel] [--seconds S] [KPA:BRAKE_NM ...]
       default cases 400:0.48 400:0.24 200:0.24 400:0, 7 s each
       (needs the desktop editor: reads the motion CSV)
"""
import math
import sys

import bridge as b

FLY = "--no-flywheel" not in sys.argv
args = [a for a in sys.argv[1:] if not a.startswith("--")]
seconds = 7.0
if "--seconds" in sys.argv:
    seconds = float(sys.argv[sys.argv.index("--seconds") + 1])
    args.remove(sys.argv[sys.argv.index("--seconds") + 1])
cases = [tuple(float(x) for x in a.split(":")) for a in args] or \
    ([(400, 0.48), (400, 0.24), (200, 0.24), (400, 0.0)] if FLY else [(400, 0.0)])

L, R, HC, Z0 = (0.100, 0.012, 1.53, 0.65) if FLY else (0.060, 0.012, 1.49, 0.65)
DISC_T = 0.016 if FLY else 0.006
PIN_C = DISC_T + 0.005        # crank pin centre along the crank axis (10 mm pin on the disc face)
BLOCK_Y = 1.40                # cylinder block placement height
BORE_CENTRE_Y = 1.43          # slider positions are reported from the bore centre (block at BLOCK_Y)
WRIST_TO_PISTON = 0.001       # wrist-pin axis to the piston's slider reference, from the 2026-12-06 runs
AREA = math.pi * 0.010 ** 2   # 20 mm bore


def mat_to_quat(m):
    """Quaternion from a rotation matrix given as the images of local x, y, z."""
    (m00, m10, m20), (m01, m11, m21), (m02, m12, m22) = m
    t = m00 + m11 + m22
    if t > 0:
        s = math.sqrt(t + 1) * 2
        return [(m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, s / 4]
    if m00 > m11 and m00 > m22:
        s = math.sqrt(1 + m00 - m11 - m22) * 2
        return [s / 4, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s]
    if m11 > m22:
        s = math.sqrt(1 + m11 - m00 - m22) * 2
        return [(m01 + m10) / s, s / 4, (m12 + m21) / s, (m02 - m20) / s]
    s = math.sqrt(1 + m22 - m00 - m11) * 2
    return [(m02 + m20) / s, (m12 + m21) / s, s / 4, (m10 - m01) / s]


def build():
    blk, _ = b.component("cylinder_block")
    pis, _ = b.component("piston")
    rod, _ = b.component("connecting_rod", {"feature_2_x": L * 1000})
    crk, _ = b.component("crank_disk", {"base_diameter": 120, "base_height": 16} if FLY else {})
    shaft = b.create("cylinder", {"diameter": 5, "height": 30})
    b.pose(blk, [0, BLOCK_Y, Z0])
    q_shaft = b.qaxis([0, 0, 1], -90)                       # local up -> +X
    b.pose(shaft, [-0.030, HC, Z0], q_shaft)
    b.anchor(blk)
    b.anchor(shaft)
    b.pose(crk, [-PIN_C, HC, Z0], b.qmul(b.qaxis([1, 0, 0], 90), q_shaft))  # pin toward +Z: 90 degrees
    pin = [0, HC, Z0 + R]
    yw = HC - math.sqrt(L * L - R * R)                      # wrist on the cylinder axis
    u = [(v - p) / L for v, p in zip([0, yw, Z0], pin)]
    ex, ey = [-c for c in u], [1, 0, 0]
    ez = [ex[1] * ey[2] - ex[2] * ey[1], ex[2] * ey[0] - ex[0] * ey[2], ex[0] * ey[1] - ex[1] * ey[0]]
    b.pose(rod, [pin[0] - 0.002, pin[1], pin[2]], mat_to_quat((ex, ey, ez)))
    b.pose(pis, [0, yw - 0.008, Z0])
    bore_x = -PIN_C + DISC_T / 2                            # mid-thickness of the disc's shaft bore
    b.mate(crk, shaft, "auto", [bore_x, HC + 0.0025, Z0], [0, -1, 0], [0, 1, 0])
    b.mate(rod, crk, "auto", [0, HC + 0.0021, Z0 + R], [0, -1, 0], [0, 1, 0], [0, HC + 0.002, Z0 + R])
    b.mate(pis, rod, "revolute", [0, yw + 0.0016, Z0], [0, -1, 0], [0, -1, 0])
    b.mate(pis, blk, "auto", [0, yw, Z0 + 0.010], [0, 0, 1], [0, 0, -1], [0, yw, Z0 + 0.0102])
    return pis, crk


def dyno(pis, crk, kpa, brake):
    pA = kpa * 1000 * AREA
    b.drive(pis, "pneumatic", kpa, 0)
    if brake > 0:
        b.drive(crk, "motor", 0, brake)                     # 0 rpm with a torque cap = Coulomb brake
    else:
        b.drive(crk, "off", 0)
    rows = b.record(seconds, gravity=False)
    b.physics("reset")
    crank = [r for r in rows if r["part_id"] == crk["id"]]
    slider = [r for r in rows if r["part_id"] == pis["id"] and r["joint"] == "slider"]
    t = [float(r["time_s"]) for r in crank]
    beta = [float(r["position_rad_or_m"]) for r in crank]
    w = [float(r["velocity_rad_s_or_m_s"]) for r in crank]
    x = [float(r["position_rad_or_m"]) for r in slider]
    rms = min(math.sqrt(sum((xi - (HC - s * R * math.sin(bi) - math.sqrt(L * L - (R * math.cos(bi)) ** 2)
                                   + WRIST_TO_PISTON - BORE_CENTRE_Y)) ** 2 for bi, xi in zip(beta, x)) / len(x))
              for s in (1, -1))
    unwrapped = [beta[0]]
    for a0, a1 in zip(beta, beta[1:]):
        unwrapped.append(unwrapped[-1] + (a1 - a0 + math.pi) % (2 * math.pi) - math.pi)
    idx = [i for i, tt in enumerate(t) if tt > t[-1] - 1.0]  # last simulated second
    rpm = abs(unwrapped[idx[-1]] - unwrapped[idx[0]]) / (t[idx[-1]] - t[idx[0]]) * 60 / (2 * math.pi)
    ripple = [abs(w[i]) * 60 / (2 * math.pi) for i in idx]
    vbar = 2 * (1 - math.pi * brake / (2 * R * pA))
    pred = 60 * vbar / (4 * R)
    rep.check(f"{kpa:.0f} kPa, brake {brake} N m: speed", pred, rpm, "rpm",
              f"ripple {min(ripple):.0f}-{max(ripple):.0f}; slider-crank rms {rms * 1000:.2f} mm; "
              f"stroke {(max(x) - min(x)) * 1000:.1f} mm vs {2 * R * 1000:.0f}")
    rep.data[f"{kpa:.0f}kPa_{brake}Nm"] = {"rms_mm": rms * 1000, "stroke_mm": (max(x) - min(x)) * 1000,
                                           "ripple_rpm": [min(ripple), max(ripple)]}


b.prepare_workspace()
rep = b.Report("air_motor" + ("" if FLY else "_no_flywheel"))
piston, crank_disc = build()
for kpa, brake in cases:
    dyno(piston, crank_disc, kpa, brake)
rep.save()
