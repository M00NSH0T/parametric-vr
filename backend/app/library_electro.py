"""Electromechanical and electronic library families: motors, servos, propulsion, boards,
sensors, controls, displays, connectors and power, as parametric CAD in realistic colours
(mm, Z up, part on z = 0).

Conventions the headset relies on: ``shaft_diameter`` + ``shaft_length`` = an output shaft
standing up from the top face (motors, servo splines, encoder and pot shafts);
``diameter`` = an outer pin (a can that slots into a clamp, a panel bushing);
``inner_diameter`` = a bore. Parts whose output sits off the body centre (servos,
28BYJ-48, TT and worm gearmotors, eccentric 37 mm gearmotors, KY-040) put the output axis
on the XY origin. Boards lie flat with components up; breadboard-style boards stand on
their header pins. Dimensions are the named part's datasheet values where known; presets
marked "approx." are typical values for the class.
"""
from math import pi

from .library_parts import (HELPERS as BASE_HELPERS, BLACK_OXIDE, ZINC, STAINLESS, STEEL, BRASS, ALUMINIUM,
                            NYLON_BLUE, BLACK, SILVER, GOLD, PCB_BLUE, WHITE)

PCB_GREEN = (.05, .40, .18)
TEAL = (0, .52, .58)
PCB_BLACK = (.10, .10, .11)
PCB_RED = (.70, .08, .08)
PCB_PURPLE = (.40, .16, .58)
CHIP = (.13, .13, .14)
COPPER = (.80, .45, .25)
RED = (.85, .10, .08)
YELLOW = (.96, .80, .10)
ORANGE = (.95, .45, .10)
SERVO_BLUE = (.20, .42, .88)
TERM_BLUE = (.12, .38, .82)
GLASS = (.04, .05, .07)
CERAMIC = (.86, .80, .66)
GREY = (.45, .46, .48)
DARK = (.22, .22, .24)
GREEN = (.10, .65, .25)
NATURAL = (.95, .94, .88)

_COLOURS = dict(BLACK_OXIDE=BLACK_OXIDE, ZINC=ZINC, STAINLESS=STAINLESS, STEEL=STEEL, BRASS=BRASS, ALUMINIUM=ALUMINIUM,
                NYLON_BLUE=NYLON_BLUE, BLACK=BLACK, SILVER=SILVER, GOLD=GOLD, PCB_BLUE=PCB_BLUE, WHITE=WHITE,
                PCB_GREEN=PCB_GREEN, TEAL=TEAL, PCB_BLACK=PCB_BLACK, PCB_RED=PCB_RED, PCB_PURPLE=PCB_PURPLE, CHIP=CHIP,
                COPPER=COPPER, RED=RED, YELLOW=YELLOW, ORANGE=ORANGE, SERVO_BLUE=SERVO_BLUE, TERM_BLUE=TERM_BLUE,
                GLASS=GLASS, CERAMIC=CERAMIC, GREY=GREY, DARK=DARK, GREEN=GREEN, NATURAL=NATURAL)

# Sandbox helpers (allowed names only). Shapes are painted children of one Compound.
HELPERS = BASE_HELPERS + "".join(f"{k} = {v!r}\n" for k, v in _COLOURS.items()) + '''
AMIN = (Align.CENTER, Align.CENTER, Align.MIN)
def box(w, d, h, x=0, y=0, z=0):
    return Pos(x, y, z) * Box(w, d, h, align=AMIN)
def rbox(w, d, h, r, x=0, y=0, z=0):
    b = Box(w, d, h, align=AMIN)
    r = min(r, w / 2 - .05, d / 2 - .05)
    if r > .05:
        b = fillet(b.edges().filter_by(Axis.Z), r)
    return Pos(x, y, z) * b
def cbox(w, d, h, c, x=0, y=0, z=0):
    b = Box(w, d, h, align=AMIN)
    c = min(c, w / 2 - .05, d / 2 - .05)
    if c > .05:
        b = chamfer(b.edges().filter_by(Axis.Z), c)
    return Pos(x, y, z) * b
def pcyl(d, h, x=0, y=0, z=0):
    return Pos(x, y, z) * Cylinder(d / 2, h, align=AMIN)
def xcyl(d, L, x=0, y=0, z=0):
    return Pos(x, y, z) * Rot(0, 90, 0) * Cylinder(d / 2, L)
def ycyl(d, L, x=0, y=0, z=0):
    return Pos(x, y, z) * Rot(90, 0, 0) * Cylinder(d / 2, L)
def blk(w, d, h, x, y, z, rgb, label=''):
    return paint(box(w, d, h, x, y, z), rgb, label)
def many(shapes, rgb, label=''):
    return paint(Compound(list(shapes)), rgb, label)
def grid(shape, nx, ny, px, py, x=0, y=0, z=0):
    nx = int(round(nx)); ny = int(round(ny))
    return [shape.moved(Location((x + (i - (nx - 1) / 2) * px, y + (j - (ny - 1) / 2) * py, z))) for i in range(nx) for j in range(ny)]
def drill(shape, pts, d, z=-50, h=100):
    tools = [Pos(px, py, z) * Cylinder(d / 2, h, align=AMIN) for px, py in pts]
    return shape - tools if tools else shape
def corners(w, d, inset):
    return [(sx * (w / 2 - inset), sy * (d / 2 - inset)) for sx in (-1, 1) for sy in (-1, 1)]
def pcb(w, d, t, rgb, holes=(), hd=3.2, r=.8, z=0):
    b = rbox(w, d, t, r)
    if hd > 0:
        b = drill(b, holes, hd)
    return paint(Pos(0, 0, z) * b, rgb, 'board')
def header(n, rows=1, x=0, y=0, z=0, above=6.0, below=3.0, along_y=False, pitch=2.54, female=False, rgb=BLACK, openings=False, hh=0):
    n = int(round(n)); rows = int(round(rows))
    nx, ny = (rows, n) if along_y else (n, rows)
    hh = hh or (8.5 if female else 2.5)
    body = box(nx * pitch, ny * pitch, hh, x, y, z)
    if female and openings:
        body = body - grid(Box(1, 1, 6, align=AMIN), nx, ny, pitch, pitch, x, y, z + hh - 5.9)
    if female:
        pin = Box(.64, .64, below + .5, align=AMIN)
    else:
        pin = Box(.64, .64, below + hh + above, align=AMIN)
    return [paint(body, rgb, 'header'), many(grid(pin, nx, ny, pitch, pitch, x, y, z - below), GOLD, 'pins')]
def ra_header(n, x, y, z, out=-1, pitch=2.54, length=6.0):
    n = int(round(n))
    body = box(2.54, n * pitch, 2.5, x, y, z)
    pins = grid(Box(length + 1.3, .64, .64, align=AMIN), 1, n, 1, pitch, x + out * (length + 1.3) / 2, y, z + .93)
    return [paint(body, BLACK, 'header'), many(pins, GOLD, 'pins')]
def devboard(w, d, t, rgb, n, gap, pin_len, holes=(), hd=0, r=.8):
    z0 = pin_len + 2.5 if pin_len > 0 else 0
    parts = [pcb(w, d, t, rgb, holes, hd, r, z0)]
    if pin_len > 0:
        for yy in (-gap / 2, gap / 2):
            parts += header(n, 1, 0, yy, pin_len, above=t + 1, below=pin_len)
    return parts, z0 + t
def breakout(w, d, t, rgb, pins, pin_len, holes=(), hd=0, r=.6):
    z0 = pin_len + 2.5 if pin_len > 0 else 0
    parts = [pcb(w, d, t, rgb, holes, hd, r, z0)]
    if pin_len > 0:
        parts += header(pins, 1, 0, -d / 2 + 1.4, pin_len, above=t + 1, below=pin_len)
    return parts, z0 + t
def usb(kind, x, y, z, rot=0):
    w, d, h = [(7.3, 8.94, 3.26), (5.6, 7.5, 2.6), (14, 13.1, 6.5), (9.2, 7.7, 3.9), (16, 12, 10.9)][int(round(kind)) - 1]
    s = box(w, d, h) - box(2, d - 1, h - .9, w / 2 - 1, 0, .45)
    return paint(Pos(x, y, z) * Rot(0, 0, rot) * s, SILVER, 'usb')
def barrel(x, y, z, rot=0):
    loc = Pos(x, y, z) * Rot(0, 0, rot)
    return [paint(loc * (box(14, 9, 11) - xcyl(6.4, 10, 2, 0, 6.5)), BLACK, 'dc jack'), paint(loc * xcyl(2, 8, 1, 0, 6.5), SILVER, 'centre pin')]
def ecap(dia, h, x, y, z, rgb=DARK):
    return [paint(pcyl(dia, h - .3, x, y, z), rgb, 'capacitor'), paint(pcyl(dia * .9, .3, x, y, z + h - .3), SILVER, 'capacitor top')]
def trimpot(x, y, z, rot=0, s=1):
    loc = Pos(x, y, z) * Rot(0, 0, rot)
    return [paint(loc * box(9.5 * s, 4.8 * s, 10 * s), TERM_BLUE, 'trimpot'), paint(loc * pcyl(2.2 * s, .8, 3.2 * s, 0, 10 * s), BRASS, 'adjust screw')]
def terminal(n, x, y, z, rot=0, pitch=5.08, dep=7.6, h=10.0, rgb=TERM_BLUE):
    n = int(round(n))
    s = box(n * pitch, dep, h) - grid(Box(pitch * .62, 3, 3.4, align=AMIN), n, 1, pitch, 1, 0, -dep / 2 + 1.4, h * .18)
    s = s - grid(Cylinder(pitch * .34, 2, align=AMIN), n, 1, pitch, 1, 0, dep * .12, h - 1.2)
    loc = Pos(x, y, z) * Rot(0, 0, rot)
    screws = Compound(grid(Cylinder(pitch * .3, 1, align=AMIN), n, 1, pitch, 1, 0, dep * .12, h - 1.6))
    return [paint(loc * s, rgb, 'terminal'), paint(loc * screws, SILVER, 'screws')]
def led_smd(x, y, z, rgb):
    return blk(1.6, .8, .6, x, y, z, rgb, 'led')
def dshaft(d, L, z, flat=.1, x=0, y=0):
    s = pcyl(d, L, x, y, z)
    f = min(L - 1, 15)
    if flat > 0 and f > 0:
        s = s - box(d + 1, d, f, x, y + d - flat * d, z + L - f)
    return s
def nema_body(w, h, q, hd, pd, z=0):
    cap = min(8, h * .22); c = w * .09
    cw = min(16, w * .4); ch = min(5, cap * .8)
    end = cbox(w, w, cap, c, z=z) - box(cw, 3.2, ch, 0, -w / 2 + 1.6, z + cap * .1)
    front = cbox(w, w, cap, c, z=z + h - cap)
    front = drill(front, [(sx * q, sy * q) for sx in (-1, 1) for sy in (-1, 1)], hd, z + h - min(4.5, cap), 10)
    parts = [paint(end, SILVER, 'end cap'), paint(cbox(w, w, h - 2 * cap, c, z=z + cap), BLACK, 'stator'), paint(front, SILVER, 'front cap'),
             blk(cw, 3.2, ch, 0, -w / 2 + 1.6, z + cap * .1, WHITE, 'connector')]
    if pd > 0:
        parts.append(paint(pcyl(pd, 2, z=z + h), SILVER, 'pilot'))
    return parts
def servo(p, case_rgb, spline_rgb):
    w = p['width']; d = p['depth']; h = p['height']; th = min(2.5, d * .2); cx = w / 2 - d / 2
    span = p['tab_span']; tl = p['tab_level']; hs = p['hole_spacing'] / 2; hd = p['hole_diameter']
    tabs = drill(box(span, d, th, cx, 0, tl), [(cx - hs, 0), (cx + hs, 0)], hd)
    sl = span / 2 - hs
    if sl > .2:
        tabs = tabs - [box(sl, hd * .6, th + 2, cx + sx * (hs + sl / 2), 0, tl - 1) for sx in (-1, 1)]
    tw = p['tower_height']
    body = rbox(w, d, h, .8, cx) + tabs + pcyl(d, tw, 0, 0, h) + pcyl(d * .45, tw * .75, d * .6, 0, h)
    spline = pcyl(p['shaft_diameter'], p['shaft_length'], 0, 0, h + tw)
    return Compound(children=[paint(body, case_rgb, 'case'), paint(spline, spline_rgb, 'output spline'),
                              blk(w * .5, .1, h * .3, cx, -d / 2 - .05, h * .3, WHITE, 'label')])
def cmp_module(w, d, t, rgb, full=True, pins=3):
    parts = [pcb(w, d, t, rgb, (), 0, .6)]
    parts += ra_header(pins, -w / 2 + 1.27, 0, t, -1)
    if full:
        parts += [blk(6.5, 6.5, 4.5, -w * .02, d * .1, t, TERM_BLUE, 'trimpot'), paint(pcyl(3, .6, -w * .02, d * .1, t + 4.5), BRASS, 'trim screw'),
                  blk(5, 4, 1.5, w * .02, -d * .3, t, CHIP, 'LM393')]
    parts += [led_smd(-w / 2 + 5.5, d * .3, t, RED), led_smd(-w / 2 + 5.5, -d * .3, t, GREEN)]
    return parts
def wroom(p, mw, md, sw, sd, rgb, inset, hd):
    w = p['width']; d = p['depth']; t = p['height']; oh = p['antenna_overhang']
    holes = corners(w, d, inset) if hd > 0 else ()
    parts, z = devboard(w, d, t, rgb, p['pins_per_side'], p['row_spacing'], p['pin_length'], holes, hd)
    mx = w / 2 - mw / 2 + oh; start = mx - mw / 2
    parts += [blk(mw, md, .8, mx, 0, z, (.08, .08, .09), 'module'), blk(sw, sd, 2.4, mx - (mw - sw) / 2 + .8, 0, z + .8, SILVER, 'rf shield'),
              usb(2, -w / 2 + 2.3, 0, z, 180)]
    if -w / 2 + 16.5 < start:
        parts.append(blk(5, 5, .9, -w / 2 + 14, 0, z, CHIP, 'usb uart'))
    if -w / 2 + 24.5 < start:
        parts.append(blk(6.5, 7, 1.6, -w / 2 + 21, d * .18, z, CHIP, 'regulator'))
    parts += [blk(3.5, 6, 1.6, -w / 2 + 7, sy * (d / 2 - 4.6), z, SILVER, 'button') for sy in (-1, 1)]
    return Compound(children=parts)
'''

CATALOG = {}

# ------------------------------------------------------------------ stepper motors
_NEMA = [("width", "Frame size", 42.3, 20, 90, "mm"), ("height", "Body length", 40, 15, 160, "mm"),
         ("shaft_diameter", "Shaft diameter", 5, 3, 14, "mm"), ("shaft_length", "Shaft length", 24, 8, 45, "mm"),
         ("mount_spacing", "Mount hole spacing", 31, 15, 75, "mm"), ("mount_hole_diameter", "Mount hole", 3, 2, 6.6, "mm"),
         ("pilot_diameter", "Pilot boss diameter", 22, 10, 75, "mm")]
_NEMA_SIZES = {
    "NEMA 8": dict(width=20.3, shaft_diameter=4, shaft_length=15, mount_spacing=16, mount_hole_diameter=2, pilot_diameter=15),
    "NEMA 11": dict(width=28.2, shaft_diameter=5, shaft_length=20, mount_spacing=23, mount_hole_diameter=2.5, pilot_diameter=22),
    "NEMA 14": dict(width=35.2, shaft_diameter=5, shaft_length=20, mount_spacing=26, mount_hole_diameter=3, pilot_diameter=22),
    "NEMA 17": dict(width=42.3, shaft_diameter=5, shaft_length=24, mount_spacing=31, mount_hole_diameter=3, pilot_diameter=22),
    "NEMA 23": dict(width=56.4, shaft_diameter=6.35, shaft_length=21, mount_spacing=47.14, mount_hole_diameter=5.1, pilot_diameter=38.1),
    "NEMA 34": dict(width=86, shaft_diameter=14, shaft_length=32, mount_spacing=69.6, mount_hole_diameter=6.6, pilot_diameter=73),
}


def _nema(frame, drop=(), **extra):
    return {k: v for k, v in dict(_NEMA_SIZES[frame], **extra).items() if k not in drop}


CATALOG.update({
    "nema_stepper": dict(title="NEMA hybrid stepper motor", category="Stepper motors", color=BLACK, metallic=.2, density=4000, multi=True,
        summary="1.8° hybrid stepper, NEMA 17 × 40 mm by default (5 mm D-shaft, M3 on 31 mm, ~0.4 N·m holding at 1.7 A)",
        note="Holding torque roughly NEMA 8 0.02, NEMA 11 0.1, NEMA 14 0.2, NEMA 17 0.3-0.6, NEMA 23 1-3, NEMA 34 4-12 N·m (longer = more); 200 steps/rev",
        params=_NEMA,
        build="""w=p['width']; h=p['height']
parts=nema_body(w,h,p['mount_spacing']/2,p['mount_hole_diameter'],p['pilot_diameter'])
sd=p['shaft_diameter']
parts.append(paint(dshaft(sd,p['shaft_length'],h+2,.1 if sd<=8 else 0),STEEL,'shaft'))
return Compound(children=parts)""",
        sizes=[("NEMA 8 × 30", _nema("NEMA 8", height=30)), ("NEMA 11 × 32", _nema("NEMA 11", height=32)),
               ("NEMA 11 × 45", _nema("NEMA 11", height=45)), ("NEMA 14 × 34", _nema("NEMA 14", height=34)),
               ("NEMA 17 pancake × 20", _nema("NEMA 17", height=20, shaft_length=20)), ("NEMA 17 × 34", _nema("NEMA 17", height=34)),
               ("NEMA 17 × 40", _nema("NEMA 17", height=40)), ("NEMA 17 × 48", _nema("NEMA 17", height=48)),
               ("NEMA 17 × 60", _nema("NEMA 17", height=60)), ("NEMA 23 × 56", _nema("NEMA 23", height=56)),
               ("NEMA 23 × 76 (8 mm shaft)", _nema("NEMA 23", height=76, shaft_diameter=8)),
               ("NEMA 34 × 80", _nema("NEMA 34", height=80)), ("NEMA 34 × 114", _nema("NEMA 34", height=114))],
        mates="Shaft (D-cut up to 8 mm) fits same-bore pulleys and couplers; face bolts to a NEMA bracket on the frame's square hole pattern, pilot boss centres it"),
    "leadscrew_stepper": dict(title="Lead-screw stepper (integrated)", category="Stepper motors", color=BLACK, metallic=.25, density=4600, multi=True,
        summary="NEMA 17 × 40 with a T8 lead screw (8 mm, 8 mm lead) 300 mm long and brass flange nut",
        note="Linear speed = rpm × lead (T8: 8 mm/rev); thrust ≈ 2π·T·η/lead (η ≈ 0.3-0.4 for trapezoidal screws)",
        params=[p for p in _NEMA if p[0] not in ("shaft_diameter", "shaft_length")] +
               [("shaft_diameter", "Screw diameter", 8, 3, 14, "mm"), ("shaft_length", "Screw length", 300, 30, 600, "mm"),
                ("nut_position", "Nut height above motor (0 = no nut)", 120, 0, 590, "mm")],
        build="""w=p['width']; h=p['height']; sd=p['shaft_diameter']; L=p['shaft_length']; np_=p['nut_position']
parts=nema_body(w,h,p['mount_spacing']/2,p['mount_hole_diameter'],p['pilot_diameter'])
parts.append(paint(pcyl(sd,L,z=h+2),STAINLESS,'lead screw'))
if np_>0:
    fd=max(sd*2.75,sd+7); nl=sd*1.9; z=h+2+np_
    nut=pcyl(fd,3.5,z=z)+pcyl(sd*1.3,nl-3.5,z=z+3.5)
    nut=drill(nut,[(fd*.36*cos(a*pi/2),fd*.36*sin(a*pi/2)) for a in range(4)],sd*.44)-pcyl(sd,nl,z=z)
    parts.append(paint(nut,BRASS,'lead screw nut'))
return Compound(children=parts)""",
        sizes=[("NEMA 8 + Tr5 × 100", _nema("NEMA 8", height=30, shaft_diameter=5, shaft_length=100, nut_position=40)),
               ("NEMA 11 + Tr6 × 150", _nema("NEMA 11", height=34, shaft_diameter=6, shaft_length=150, nut_position=60)),
               ("NEMA 14 + Tr8 × 200", _nema("NEMA 14", height=34, shaft_diameter=8, shaft_length=200, nut_position=80)),
               ("NEMA 17 + T8 × 300", _nema("NEMA 17", height=40, shaft_diameter=8, shaft_length=300, nut_position=120)),
               ("NEMA 17 + T8 × 400", _nema("NEMA 17", height=48, shaft_diameter=8, shaft_length=400, nut_position=150)),
               ("NEMA 17 + T8 × 500", _nema("NEMA 17", height=48, shaft_diameter=8, shaft_length=500, nut_position=200)),
               ("NEMA 23 + Tr10 × 400", _nema("NEMA 23", height=56, shaft_diameter=10, shaft_length=400, nut_position=150))],
        mates="Screw diameter and lead decide the nut (T8 nut: 22 mm flange, 4 × M3 on 16 mm); frame face as the NEMA size, anti-backlash nuts fit the same screw"),
    "geared_stepper": dict(title="Planetary geared stepper", category="Stepper motors", color=BLACK, metallic=.25, density=3900, multi=True,
        summary="NEMA 17 × 48 with a 36 mm planetary gearbox (5.18:1 by default) and an 8 mm keyed output shaft",
        note="Output torque ≈ motor torque × ratio × 0.8-0.9 per stage (rated gearbox limit ~3 N·m for 36 mm, ~10-20 N·m for 56 mm); speed ÷ ratio",
        params=[p for p in _NEMA if p[0] not in ("shaft_diameter", "shaft_length", "pilot_diameter", "height")] +
               [("height", "Motor length", 48, 20, 120, "mm"), ("gearbox_diameter", "Gearbox diameter", 36, 20, 90, "mm"),
                ("gearbox_length", "Gearbox length", 31, 15, 100, "mm"), ("shaft_diameter", "Output shaft diameter", 8, 4, 20, "mm"),
                ("shaft_length", "Output shaft length", 20, 8, 40, "mm")],
        build="""w=p['width']; h=p['height']; gd=p['gearbox_diameter']; gl=p['gearbox_length']
parts=nema_body(w,h,p['mount_spacing']/2,p['mount_hole_diameter'],0)
parts.append(paint(cbox(w,w,3,w*.09,z=h),SILVER,'adapter plate'))
gb=pcyl(gd,gl-3,z=h+3)
gb=drill(gb,[(gd*.39*cos(a*pi/2+pi/4),gd*.39*sin(a*pi/2+pi/4)) for a in range(4)],gd*.08,h+gl-5,10)
parts.append(paint(gb,ALUMINIUM,'gearbox'))
parts.append(paint(pcyl(gd*.45,3,z=h+gl),ALUMINIUM,'output bearing boss'))
parts.append(paint(dshaft(p['shaft_diameter'],p['shaft_length'],h+gl+3,.12),STEEL,'output shaft'))
return Compound(children=parts)""",
        sizes=[("NEMA 17, 5.18:1 (1 stage)", _nema("NEMA 17", ("pilot_diameter",), height=48, gearbox_diameter=36, gearbox_length=31, shaft_diameter=8, shaft_length=20)),
               ("NEMA 17, 13.73:1 (2 stage)", _nema("NEMA 17", ("pilot_diameter",), height=48, gearbox_diameter=36, gearbox_length=39, shaft_diameter=8, shaft_length=20)),
               ("NEMA 17, 26.85:1 (2 stage)", _nema("NEMA 17", ("pilot_diameter",), height=48, gearbox_diameter=36, gearbox_length=39, shaft_diameter=8, shaft_length=20)),
               ("NEMA 17, 51:1 (3 stage)", _nema("NEMA 17", ("pilot_diameter",), height=48, gearbox_diameter=36, gearbox_length=47, shaft_diameter=8, shaft_length=20)),
               ("NEMA 23, 10:1 (approx.)", _nema("NEMA 23", ("pilot_diameter",), height=56, gearbox_diameter=56, gearbox_length=60, shaft_diameter=14, shaft_length=25))],
        mates="Output shaft (8 mm keyed on NEMA 17, 14 mm on NEMA 23) fits same-bore couplers and hubs; motor face mounts as a plain NEMA motor, gearbox face has 4 tapped holes"),
    "byj48_stepper": dict(title="28BYJ-48 geared stepper", category="Stepper motors", color=SILVER, metallic=.3, density=2700, multi=True,
        summary="28 mm unipolar geared stepper (64:1, 2048 steps/rev), 5 mm double-flat shaft offset 8 mm, ears on 35 mm",
        note="About 0.03 N·m pull-out torque at 5 V, ~15 rpm max; drive with a ULN2003 board. Output axis is the part origin",
        params=[("body_diameter", "Can diameter", 28, 20, 40, "mm"), ("height", "Can height", 19, 12, 30, "mm"),
                ("ear_spacing", "Mount ear hole spacing", 35, 25, 55, "mm"), ("shaft_offset", "Shaft offset from can centre", 8, 4, 12, "mm"),
                ("shaft_diameter", "Shaft diameter", 5, 3, 6, "mm"), ("shaft_length", "Shaft length", 9, 5, 15, "mm")],
        build="""D=p['body_diameter']; h=p['height']; e=p['ear_spacing']; cy=-p['shaft_offset']; sd=p['shaft_diameter']; sl=p['shaft_length']
ears=pcyl(7,.8,-e/2,cy,h-.8)+pcyl(7,.8,e/2,cy,h-.8)+box(e,7,.8,0,cy,h-.8)
ears=drill(ears,[(-e/2,cy),(e/2,cy)],4.2)
can=pcyl(D,h,0,cy)+ears
cover=box(min(14.6,D*.55),6,h-1.5,0,cy-D/2+1.5,0)
shaft=pcyl(sd,sl,z=h+1.5)
shaft=shaft-box(sd+1,sd,6,0,sd*.3+sd/2,h+1.5+sl-6)-box(sd+1,sd,6,0,-sd*.3-sd/2,h+1.5+sl-6)
return Compound(children=[paint(can,SILVER,'can'),paint(cover,SERVO_BLUE,'wire cover'),paint(pcyl(9,1.5,z=h),SILVER,'boss'),paint(shaft,BRASS,'shaft')])""",
        sizes=[("28BYJ-48 (5 V or 12 V)", {})],
        mates="5 mm double-flat shaft (3 mm across flats) fits 28BYJ hubs and printed D-bores; ears take M4 screws on 35 mm"),
    "closed_loop_stepper": dict(title="Closed-loop stepper (integrated encoder/driver)", category="Stepper motors", color=BLACK, metallic=.2, density=3700, multi=True,
        summary="NEMA 17 × 40 with a 20 mm rear encoder/driver housing (MKS SERVO42 style), 5 mm D-shaft",
        note="Encoder closes the loop so missed steps are corrected; same holding torque as the open-loop motor",
        params=_NEMA + [("encoder_height", "Rear housing height", 20, 8, 40, "mm")],
        build="""w=p['width']; h=p['height']; eh=p['encoder_height']
parts=nema_body(w,h,p['mount_spacing']/2,p['mount_hole_diameter'],p['pilot_diameter'],eh)
parts.append(paint(cbox(w,w,eh,w*.09),DARK,'encoder housing'))
parts.append(blk(w*.45,.2,eh*.45,0,-w/2-.1,eh*.3,GLASS,'display'))
sd=p['shaft_diameter']
parts.append(paint(dshaft(sd,p['shaft_length'],eh+h+2,.1 if sd<=8 else 0),STEEL,'shaft'))
return Compound(children=parts)""",
        sizes=[("NEMA 17 × 40 (SERVO42 style)", _nema("NEMA 17", height=40, encoder_height=20)),
               ("NEMA 23 × 76 (approx.)", _nema("NEMA 23", height=76, encoder_height=25)),
               ("NEMA 34 × 80 (approx.)", _nema("NEMA 34", height=80, encoder_height=32))],
        mates="As the NEMA frame size: shaft fits same-bore couplers and pulleys, face bolts to the NEMA hole square"),
})

# ------------------------------------------------------------------ DC motors & gearmotors
def _can(d, f, h, sd, sl, ms, mhd, boss):
    return dict(diameter=d, flat_width=f, height=h, shaft_diameter=sd, shaft_length=sl, mount_spacing=ms, mount_hole_diameter=mhd, boss_diameter=boss)


CATALOG.update({
    "can_motor": dict(title="Brushed DC can motor", category="DC motors & gearmotors", color=SILVER, metallic=.35, density=3000, multi=True,
        summary="Mabuchi-style can motor, 130 size by default (20.1 × 15.1 × 25.1 mm, 2 mm shaft, 3-6 V)",
        note="Typical no-load speed / stall torque: 130 ~10000 rpm / 1.5 mN·m at 3 V; 280 ~ 9 mN·m; 540 ~ 23000 rpm / 0.1 N·m at 7.2 V; 775 ~ 12000 rpm / 0.4 N·m at 12 V",
        params=[("diameter", "Can diameter", 20.1, 10, 45, "mm"), ("flat_width", "Across flats (= diameter for round)", 15.1, 8, 45, "mm"),
                ("height", "Can length", 25.1, 10, 90, "mm"), ("shaft_diameter", "Shaft diameter", 2, 1, 6, "mm"),
                ("shaft_length", "Shaft length", 8, 4, 25, "mm"), ("mount_spacing", "Face screw spacing (0 = none)", 0, 0, 35, "mm"),
                ("mount_hole_diameter", "Face screw size", 2.6, 1.5, 4.5, "mm"), ("boss_diameter", "Bearing boss diameter", 6, 3, 20, "mm")],
        build="""D=p['diameter']; f=p['flat_width']; h=p['height']; cap=min(h*.2,8)
def body(z,hh):
    s=pcyl(D,hh,z=z)
    if f<D-.2:
        s=s&box(D+1,f,hh,0,0,z)
    return s
can=body(cap,h-cap)
q=p['mount_spacing']/2
if q>0:
    can=drill(can,[(-q,0),(q,0)],p['mount_hole_diameter'],h-3,5)
return Compound(children=[paint(can,SILVER,'can'),paint(body(0,cap),BLACK,'end cap'),
    many([box(3.5,2.6,.4,sx*(D/2-1),0,cap*.35) for sx in (-1,1)],BRASS,'terminals'),
    paint(pcyl(p['boss_diameter'],1.6,z=h),SILVER,'bearing boss'),paint(pcyl(p['shaft_diameter'],p['shaft_length'],z=h+1.6),STEEL,'shaft')])""",
        sizes=[("130 (FA-130)", _can(20.1, 15.1, 25.1, 2, 8, 0, 2.6, 6)), ("140 (RE-140)", _can(20.1, 15.1, 27.5, 2, 8, 0, 2.6, 6)),
               ("280 (RE-280)", _can(24.4, 18, 30.5, 2, 10, 12, 2.6, 6.15)), ("300 (RF-300, flat)", _can(24.4, 24.4, 12.2, 2, 7, 0, 2.6, 6)),
               ("370 (approx.)", _can(24.4, 22, 30.8, 2, 10, 17, 2.6, 6.15)), ("385 (approx.)", _can(27.7, 27.7, 38, 2.3, 11, 16, 2.6, 10)),
               ("540 (RS-540)", _can(35.8, 35.8, 50, 3.17, 12, 25, 3, 12.3)), ("550 (RS-550)", _can(35.8, 35.8, 57, 3.17, 12, 25, 3, 12.3)),
               ("775 (RS-775)", _can(42, 42, 66.7, 5, 17, 29, 4.2, 17.5))],
        mates="Shaft diameter decides the pinion/wheel bore (2 mm for 130-385, 3.17 for 540, 5 mm for 775); the can slots into a same-diameter clamp, face screws on the listed spacing"),
    "tt_gearmotor": dict(title="TT gearmotor (yellow, 1:48)", category="DC motors & gearmotors", color=YELLOW, metallic=0, density=1150, multi=True,
        summary="Hobby robot gearmotor: 130 motor + 37 × 22.5 × 18.8 mm plastic gearbox, 5.4 mm double-flat shaft (3-6 V)",
        note="1:48 ≈ 200 rpm no-load and ~0.08 N·m stall at 6 V (1:120 ≈ 100 rpm). Output axis is the part origin; motor extends along +X",
        params=[("width", "Gearbox length", 37, 30, 45, "mm"), ("depth", "Gearbox width", 22.5, 18, 26, "mm"), ("height", "Gearbox thickness", 18.8, 15, 22, "mm"),
                ("shaft_diameter", "Shaft diameter", 5.4, 4, 6, "mm"), ("shaft_length", "Shaft length (each side)", 8.8, 5, 15, "mm"),
                ("dual_shaft", "Dual shaft (0/1)", 1, 0, 1, "count")],
        build="""L=p['width']; W=p['depth']; T=p['height']; sd=p['shaft_diameter']; sl=p['shaft_length']; dual=p['dual_shaft']>.5
z0=sl if dual else 0; x0=-L*.3; mz=z0+T/2
gb=drill(box(L,W,T,x0+L/2,0,z0),[(x0+L-5,sy*8.8) for sy in (-1,1)],3.2)
motor=xcyl(20,24,x0+L+12,0,mz)&box(30,20,15,x0+L+12,0,mz-7.5)
cap=xcyl(20,3,x0+L+25.5,0,mz)&box(4,20,15,x0+L+25.5,0,mz-7.5)
total=(2*sl+T) if dual else (T*.5+sl)
shaft=pcyl(sd,total,z=0 if dual else T*.5)&box(sd+1,sd*.685,total+1,0,0,0 if dual else T*.5)
return Compound(children=[paint(gb,YELLOW,'gearbox'),paint(motor,SILVER,'motor'),paint(cap,BLACK,'end cap'),
    many([box(1.5,2.5,.4,x0+L+27.6,sy*6,mz) for sy in (-1,1)],BRASS,'terminals'),paint(shaft,WHITE,'output shaft')])""",
        sizes=[("Dual shaft 1:48", {}), ("Single shaft 1:48", dict(dual_shaft=0))],
        mates="5.4 mm shaft with 3.7 mm flats fits TT wheels (65 mm) and TT couplers; two M3 holes through the gearbox, 17.6 mm apart, bolt it to the chassis"),
    "jga25_gearmotor": dict(title="JGA25-370 metal gearmotor", category="DC motors & gearmotors", color=SILVER, metallic=.35, density=3800, multi=True,
        summary="25 mm spur gearbox on a 370 motor, 4 mm D-shaft, 6/12 V (optional Hall encoder at the back)",
        note="Ratios 1:4.4 to 1:499; e.g. 1:34 ≈ 170 rpm / 0.4 N·m stall at 12 V. Hall encoder: 11 pulses per motor rev (× ratio at the output)",
        params=[("diameter", "Gearbox diameter", 25, 12, 40, "mm"), ("gearbox_length", "Gearbox length", 21, 8, 45, "mm"),
                ("motor_length", "Motor length", 30.8, 10, 60, "mm"), ("shaft_diameter", "Shaft diameter", 4, 2, 8, "mm"),
                ("shaft_length", "Shaft length", 12, 5, 25, "mm"), ("encoder", "Hall encoder (0/1)", 0, 0, 1, "count")],
        build="""D=p['diameter']; gl=p['gearbox_length']; ml=p['motor_length']; md=D*.976
parts=[]; z=0
if p['encoder']>.5:
    parts+=[paint(pcyl(D*.6,3),BLACK,'encoder magnet'),paint(pcyl(D+2,1.6,z=3),PCB_GREEN,'encoder board'),blk(min(13.9,D*.6),4.5,3,0,-(D/2-1.5),0,NATURAL,'encoder connector')]
    z=4.6
gb=drill(pcyl(D,gl,z=z+ml),[(sx*D*.34,0) for sx in (-1,1)],D*.1,z+ml+gl-4,10)
parts+=[paint(pcyl(md,4,z=z),BLACK,'end cap'),paint(pcyl(md,ml-4,z=z+4),STEEL,'motor'),paint(gb,SILVER,'gearbox'),
        paint(pcyl(D*.28,2.5,z=z+ml+gl),SILVER,'bearing boss'),paint(dshaft(p['shaft_diameter'],p['shaft_length'],z+ml+gl+2.5,.12),STEEL,'shaft')]
return Compound(children=parts)""",
        sizes=[("JGA25-370, low ratio (19 mm box)", dict(gearbox_length=19)), ("JGA25-370, mid ratio (21 mm box)", {}),
               ("JGA25-370, high ratio (23.5 mm box)", dict(gearbox_length=23.5)), ("JGA25-370 + Hall encoder", dict(encoder=1)),
               ("JGA16-050 (approx.)", dict(diameter=16, gearbox_length=15, motor_length=25, shaft_diameter=3, shaft_length=10)),
               ("JGA20-130 (approx.)", dict(diameter=20, gearbox_length=18, motor_length=25, shaft_diameter=3, shaft_length=10))],
        mates="4 mm D-shaft fits 4 mm-bore hubs/couplers; the round body clamps in a 25 mm motor bracket, two M3 face holes 17 mm apart"),
    "gearmotor_37mm": dict(title="37 mm metal gearmotor with encoder", category="DC motors & gearmotors", color=SILVER, metallic=.35, density=3200, multi=True,
        summary="37 mm spur gearmotor (Pololu 37D / JGB37 class), 6 mm D-shaft offset 7 mm, 12 V, magnetic encoder at the back",
        note="Example 30:1 ≈ 330 rpm and 1.4 N·m stall at 12 V; encoder 64 counts per motor rev. Output axis is the part origin",
        params=[("diameter", "Gearbox diameter", 37, 20, 50, "mm"), ("gearbox_length", "Gearbox length", 26.5, 10, 45, "mm"),
                ("motor_length", "Motor length", 41, 20, 70, "mm"), ("shaft_offset", "Shaft offset from body axis", 7, 0, 12, "mm"),
                ("shaft_diameter", "Shaft diameter", 6, 3, 8, "mm"), ("shaft_length", "Shaft length", 15, 5, 25, "mm"),
                ("encoder", "Encoder (0/1)", 1, 0, 1, "count")],
        build="""D=p['diameter']; gl=p['gearbox_length']; ml=p['motor_length']; cx=-p['shaft_offset']
parts=[]; z=0
if p['encoder']>.5:
    parts+=[paint(pcyl(D*.55,2.5,cx),BLACK,'encoder magnet'),paint(pcyl(D*.92,1.6,cx,0,2.5),PCB_GREEN,'encoder board')]
    z=5
r=D*.42
gb=drill(pcyl(D,gl,cx,0,z+ml),[(cx+r*cos(pi/6+k*pi/3),r*sin(pi/6+k*pi/3)) for k in range(6)],2.5,z+ml+gl-4,10)
parts+=[paint(pcyl(D*.93,5,cx,0,z),BLACK,'end cap'),paint(pcyl(D*.93,ml-5,cx,0,z+5),STEEL,'motor'),paint(gb,SILVER,'gearbox'),
        paint(pcyl(D*.32,4,z=z+ml+gl),SILVER,'shaft bushing'),paint(dshaft(p['shaft_diameter'],p['shaft_length'],z+ml+gl+4,.08),STEEL,'shaft')]
return Compound(children=parts)""",
        sizes=[("Pololu 37D 19:1 + encoder (approx.)", dict(gearbox_length=24)), ("Pololu 37D 30:1 + encoder (approx.)", dict(gearbox_length=24.5)),
               ("Pololu 37D 50:1 + encoder (approx.)", {}), ("Pololu 37D 100:1 + encoder (approx.)", dict(gearbox_length=29)),
               ("Pololu 37D 150:1 + encoder (approx.)", dict(gearbox_length=31.5)),
               ("JGB37-520, no encoder (approx.)", dict(gearbox_length=22, motor_length=33.5, encoder=0))],
        mates="6 mm D-shaft fits 6 mm hubs/couplers; gearbox face has 6 × M3 on a 31 mm circle round the body axis (Pololu 37D bracket)"),
    "n20_encoder_gearmotor": dict(title="N20 gearmotor with magnetic encoder", category="DC motors & gearmotors", color=SILVER, metallic=.35, density=4300, multi=True,
        summary="12 × 10 mm micro metal gearmotor (N20, 15 mm motor) with a 3 mm D-shaft and Hall encoder board at the back",
        note="Encoder 7 pulses per motor rev (× ratio at the output); e.g. 1:100 ≈ 300 rpm / 0.2 N·m stall at 6 V",
        params=[("height", "Motor length", 15, 8, 25, "mm"), ("gearbox_length", "Gearbox length", 9, 6, 15, "mm"),
                ("shaft_diameter", "Shaft diameter", 3, 2, 4, "mm"), ("shaft_length", "Shaft length", 10, 4, 20, "mm"),
                ("encoder", "Encoder (0/1)", 1, 0, 1, "count")],
        build="""h=p['height']; gl=p['gearbox_length']; parts=[]; z=0
if p['encoder']>.5:
    parts+=[paint(pcyl(6,2),BLACK,'magnet disc'),paint(box(15,12,1,0,0,2),PCB_GREEN,'encoder board'),blk(7,2.5,1.5,0,-6+1.25,.5,NATURAL,'encoder connector')]
    z=3
can=pcyl(12,h,z=z)&box(12,10,h,0,0,z)
parts+=[paint(can,SILVER,'motor'),blk(12,10,1,0,0,z+h,SILVER,'gearbox plate'),blk(11.6,9.6,gl-2,0,0,z+h+1,BRASS,'gears'),
        blk(12,10,1,0,0,z+h+gl-1,SILVER,'gearbox plate'),paint(pcyl(4,1,z=z+h+gl),SILVER,'bushing'),
        paint(dshaft(p['shaft_diameter'],p['shaft_length'],z+h+gl+1,.17),STEEL,'shaft')]
return Compound(children=parts)""",
        sizes=[("N20 + encoder", {}), ("N10 + encoder", dict(height=10)), ("N30 + encoder", dict(height=20)), ("N20, no encoder", dict(encoder=0))],
        mates="3 mm D-shaft fits N20 wheels and 3 mm hubs; the 12 × 10 gearbox slots into N20 clamps (M1.6 face holes 9 mm apart)"),
    "vibration_motor": dict(title="Vibration motor (ERM)", category="DC motors & gearmotors", color=SILVER, metallic=.35, density=4500, multi=True,
        summary="Eccentric-rotating-mass motor, 6 × 12 mm cylinder by default (coin types as presets), 3 V",
        note="Roughly 10000-12000 rpm at 3 V, 60-100 mA; vibration force ≈ m·e·ω²",
        params=[("diameter", "Body diameter", 6, 3, 14, "mm"), ("height", "Body length", 12, 2, 25, "mm"),
                ("weight_diameter", "Eccentric weight diameter", 4.5, 2, 10, "mm"), ("weight_length", "Eccentric weight length", 3.5, 1.5, 8, "mm"),
                ("coin", "Coin (pancake) type (0/1)", 0, 0, 1, "count")],
        build="""D=p['diameter']; h=p['height']
if p['coin']>.5:
    return Compound(children=[paint(pcyl(D,.3),BLACK,'adhesive pad'),paint(pcyl(D,h-.3,z=.3),SILVER,'can'),
        paint(xcyl(.6,5,D/2+2,-.8,.6),RED,'lead +'),paint(xcyl(.6,5,D/2+2,.8,.6),SERVO_BLUE,'lead -')])
wd=p['weight_diameter']; wl=p['weight_length']
weight=pcyl(wd,wl,z=h+.8)&box(wd,wd/2,wl,0,wd/4,h+.8)
return Compound(children=[paint(pcyl(D,1),BLACK,'end cap'),paint(pcyl(D,h-1,z=1),SILVER,'can'),paint(pcyl(min(2,D*.4),.8,z=h),BRASS,'bushing'),
    paint(pcyl(.8,wl+.8,z=h),STEEL,'spindle'),paint(weight,BRASS,'eccentric weight')])""",
        sizes=[("Pager 4 × 8 (approx.)", dict(diameter=4, height=8, weight_diameter=3.2, weight_length=2.5)), ("6 × 12 cylinder", {}),
               ("7 × 16 cylinder (approx.)", dict(diameter=7, height=16, weight_diameter=5, weight_length=4)),
               ("Coin 0834", dict(diameter=8, height=3.4, coin=1)), ("Coin 1027", dict(diameter=10, height=2.7, coin=1)),
               ("Coin 1034", dict(diameter=10, height=3.4, coin=1)), ("Coin 1234 (approx.)", dict(diameter=12, height=3.4, coin=1))],
        mates="Cylinder body press-fits a same-diameter hole or clip (keep the weight clear); coin types stick on with their adhesive pad"),
    "worm_gearmotor": dict(title="Worm gearmotor (JGY370)", category="DC motors & gearmotors", color=SILVER, metallic=.35, density=2200, multi=True,
        summary="Self-locking worm gearbox on a 370 motor, 6 mm D-shaft at right angles to the motor, 6/12/24 V",
        note="Self-locking (cannot be back-driven); e.g. 1:150 ≈ 40 rpm / 2 N·m at 12 V. Output axis is the part origin, motor along +X",
        params=[("width", "Gearbox length", 46, 30, 70, "mm"), ("depth", "Gearbox width", 32, 20, 45, "mm"), ("height", "Gearbox thickness", 24.5, 15, 40, "mm"),
                ("motor_diameter", "Motor diameter", 24.4, 15, 40, "mm"), ("motor_length", "Motor length", 31, 15, 60, "mm"),
                ("shaft_diameter", "Shaft diameter", 6, 4, 10, "mm"), ("shaft_length", "Shaft length", 14, 6, 30, "mm")],
        build="""L=p['width']; W=p['depth']; T=p['height']; md=p['motor_diameter']; ml=p['motor_length']
x0=-L*.28; yc=-W*.12; ym=-W*.28; zc=max(T,md)/2
gb=box(L,W,T,x0+L/2,yc,0)
gb=drill(gb,[(x0+4,yc-W/2+4),(x0+4,yc+W/2-4),(x0+L-4,yc-W/2+4),(x0+L-4,yc+W/2-4)],2.5,T-6,10)
return Compound(children=[paint(gb,SILVER,'gearbox'),paint(xcyl(md,ml-4,x0+L+(ml-4)/2,ym,zc),STEEL,'motor'),
    paint(xcyl(md,4,x0+L+ml-2,ym,zc),BLACK,'end cap'),paint(pcyl(10,2,z=T),SILVER,'boss'),
    paint(dshaft(p['shaft_diameter'],p['shaft_length'],T+2,.08),STEEL,'shaft')])""",
        sizes=[("JGY370", {}), ("GW4058-31ZY (approx.)", dict(width=58, depth=40, height=31, motor_diameter=31, motor_length=33, shaft_diameter=8, shaft_length=16))],
        mates="6 mm D-shaft fits 6 mm hubs and wheels; four M3 tapped holes on the gearbox face mount it"),
    "coreless_motor": dict(title="Coreless brushed motor", category="DC motors & gearmotors", color=SILVER, metallic=.35, density=3600, multi=True,
        summary="Micro-drone coreless motor, 8520 by default (8.5 × 20 mm, 0.8 mm shaft, 3.7 V)",
        note="8520: ~45000 rpm no-load at 3.7 V, ~0.9 A; spins a 55-65 mm prop for ~25-35 g thrust",
        params=[("diameter", "Can diameter", 8.5, 4, 12, "mm"), ("height", "Can length", 20, 8, 30, "mm"),
                ("shaft_diameter", "Shaft diameter", .8, .5, 1.5, "mm"), ("shaft_length", "Shaft length", 5, 2, 10, "mm")],
        build="""D=p['diameter']; h=p['height']; sd=p['shaft_diameter']
return Compound(children=[paint(pcyl(D,1.2),BLACK,'end cap'),paint(pcyl(D,h-1.2,z=1.2),SILVER,'can'),
    paint(pcyl(max(sd*2.5,D*.3),.8,z=h),BRASS,'bushing'),paint(pcyl(sd,p['shaft_length'],z=h+.8),STEEL,'shaft'),
    paint(xcyl(.8,6,D/2+2.5,-.7,.6),RED,'lead +'),paint(xcyl(.8,6,-D/2-2.5,.7,.6),SERVO_BLUE,'lead -')])""",
        sizes=[("615", dict(diameter=6, height=15, shaft_length=4)), ("716", dict(diameter=7, height=16, shaft_length=4.5)),
               ("720", dict(diameter=7, height=20)), ("8520", {}), ("1020", dict(diameter=10, height=20, shaft_diameter=1)),
               ("1215 (approx.)", dict(diameter=12, height=15, shaft_diameter=1))],
        mates="Can presses into a same-diameter motor holder; the shaft takes press-fit props with the same bore (0.8 or 1 mm)"),
    "linear_actuator": dict(title="Electric linear actuator (12 V)", category="DC motors & gearmotors", color=ALUMINIUM, metallic=.25, density=2400, multi=True,
        summary="Lead-screw actuator with a side motor, 100 mm stroke, 205 mm retracted (eye to eye), 12 V",
        note="Typical 12 V units: ~900 N at 5-10 mm/s or ~200 N at 30 mm/s; end-stop switches built in. Rod slides along the tube axis (prismatic)",
        params=[("stroke", "Stroke", 100, 10, 400, "mm"), ("height", "Retracted length", 205, 60, 700, "mm"),
                ("tube_diameter", "Tube diameter", 25, 15, 45, "mm"), ("rod_diameter", "Rod diameter", 10, 6, 20, "mm"),
                ("motor_diameter", "Motor diameter", 30, 15, 45, "mm")],
        build="""H=p['height']; td=p['tube_diameter']; rd=p['rod_diameter']; md=p['motor_diameter']
xm=(td+md)/2+1; gh=max(18,md*.8); dep=max(td,md)+2
x1=-td/2-1; x2=xm+md/2+1
housing=rbox(x2-x1,dep,gh,3,(x1+x2)/2,0,12)
eye=box(10,8,12)-ycyl(6.2,10,0,0,6)
top=H-22; z1=12+gh
return Compound(children=[paint(eye,ALUMINIUM,'rear clevis'),paint(housing,BLACK,'gear housing'),
    paint(pcyl(td,top-z1,z=z1),ALUMINIUM,'outer tube'),paint(pcyl(md,md*2.2,xm,0,z1),SILVER,'motor'),
    paint(pcyl(td*.8,3,z=top),BLACK,'tube cap'),paint(pcyl(rd,H-6-top,z=top),STAINLESS,'rod'),
    paint(box(rd+2,8,10,0,0,H-10)-ycyl(6.2,10,0,0,H-5),STAINLESS,'rod eye')])""",
        sizes=[("50 mm stroke", dict(stroke=50, height=155)), ("100 mm stroke", {}), ("150 mm stroke", dict(stroke=150, height=255)),
               ("200 mm stroke", dict(stroke=200, height=305)), ("300 mm stroke", dict(stroke=300, height=405))],
        mates="6 mm clevis holes at both ends take pins or M6 bolts in brackets; mount it with revolute joints at each eye"),
})

# ------------------------------------------------------------------ servos
_SV_KEYS = ("width", "depth", "height", "tab_span", "tab_level", "hole_spacing", "hole_diameter", "shaft_diameter", "shaft_length", "tower_height")


def _sv(*values):
    return dict(zip(_SV_KEYS, values))


def _servo_params(defaults):
    d = _sv(*defaults)
    return [("width", "Case length", d["width"], 15, 70, "mm"), ("depth", "Case width", d["depth"], 8, 32, "mm"),
            ("height", "Case height", d["height"], 12, 60, "mm"), ("tab_span", "Length over mounting tabs", d["tab_span"], 20, 90, "mm"),
            ("tab_level", "Tab height above base", d["tab_level"], 5, 50, "mm"), ("hole_spacing", "Tab hole spacing", d["hole_spacing"], 15, 85, "mm"),
            ("hole_diameter", "Tab hole", d["hole_diameter"], 1.5, 6, "mm"), ("shaft_diameter", "Output spline diameter", d["shaft_diameter"], 3, 8, "mm"),
            ("shaft_length", "Spline length", d["shaft_length"], 2, 6, "mm"), ("tower_height", "Gear tower height", d["tower_height"], 1, 8, "mm")]


_SG90 = (22.8, 12.2, 22.7, 32.2, 15.9, 27.8, 2.0, 4.8, 3.2, 4.0)
_MG996R = (40.7, 19.7, 37.0, 54.0, 26.5, 49.5, 4.2, 5.9, 3.9, 2.0)
_FS90R = (23.2, 12.5, 22.0, 32.5, 15.5, 28.0, 2.0, 4.8, 3.2, 4.0)
_SERVO_MATES = "Spline diameter and tooth count decide the horn (SG90 21T 4.8 mm, Futaba-style 25T 5.9 mm); tabs screw to a servo bracket at the tab hole spacing"

CATALOG.update({
    "micro_servo": dict(title="Micro servo (9 g class)", category="Servos", color=SERVO_BLUE, metallic=0, density=1250, multi=True,
        summary="SG90 9 g micro servo, 22.8 × 12.2 mm case, 4.8 V, 1.8 kg·cm, 180°",
        note="SG90: 0.18 N·m stall at 4.8 V, 0.1 s/60°; MG90S (metal gears) 0.22 N·m. Output spline is the part origin",
        params=_servo_params(_SG90),
        build="return servo(p,SERVO_BLUE,WHITE)",
        sizes=[("SG90", _sv(*_SG90)), ("MG90S (metal gear)", _sv(22.8, 12.2, 22.7, 32.2, 15.9, 27.8, 2.0, 4.8, 3.6, 5.0)),
               ("MG92B (approx.)", _sv(22.8, 12.0, 24.0, 32.5, 16.5, 28.0, 2.0, 4.8, 3.6, 4.5)),
               ("EMAX ES08MA II (approx.)", _sv(23.0, 11.5, 22.0, 32.5, 15.5, 28.0, 2.0, 4.0, 3.0, 3.5))],
        mates=_SERVO_MATES),
    "standard_servo": dict(title="Standard servo (40 × 20 mm)", category="Servos", color=BLACK, metallic=0, density=1750, multi=True,
        summary="MG996R standard servo, 40.7 × 19.7 mm case, 25T spline, 4.8-7.2 V, 11 kg·cm",
        note="MG996R ≈ 0.9-1.1 N·m stall, 0.17 s/60°; DS3218 ≈ 2 N·m; DS5160 (large scale) ≈ 6 N·m. Output spline is the part origin",
        params=_servo_params(_MG996R),
        build="return servo(p,BLACK,BRASS)",
        sizes=[("MG996R / MG995", _sv(*_MG996R)), ("DS3218", _sv(40.0, 20.0, 34.5, 54.5, 25.5, 49.5, 4.2, 5.9, 4.0, 2.0)),
               ("Futaba S3003", _sv(40.4, 19.8, 36.0, 54.5, 26.4, 49.0, 4.2, 5.9, 4.0, 2.0)),
               ("Hitec HS-311", _sv(39.9, 19.7, 36.6, 53.7, 26.5, 48.5, 4.2, 5.8, 3.5, 2.0)),
               ("DS5160 large scale (approx.)", _sv(65.0, 30.0, 48.0, 82.0, 36.0, 76.0, 5.5, 6.5, 4.5, 3.0))],
        mates=_SERVO_MATES),
    "continuous_servo": dict(title="Continuous-rotation servo", category="Servos", color=DARK, metallic=0, density=1250, multi=True,
        summary="FS90R 360° micro servo for wheels, 23.2 × 12.5 mm case, 4.8-6 V, ~110 rpm",
        note="Pulse width sets speed and direction, not angle: drive it as a speed (wheel) motor. FS90R ≈ 0.13 N·m; FS5103R ≈ 0.3 N·m, ~ 65 rpm. Output spline is the part origin",
        params=_servo_params(_FS90R),
        build="return servo(p,DARK,WHITE)",
        sizes=[("FS90R (micro)", _sv(*_FS90R)), ("FS5103R (standard, approx.)", _sv(40.8, 20.1, 38.0, 54.0, 27.0, 49.5, 4.2, 5.9, 4.0, 2.0))],
        mates=_SERVO_MATES + "; FS90R wheels press onto the 21T spline"),
    "micro_linear_servo": dict(title="Micro linear servo (Actuonix style)", category="Servos", color=DARK, metallic=.1, density=1500, multi=True,
        summary="Lead-screw micro actuator, L12-30 class: 21.5 × 15 mm body, 30 mm stroke, 6 V, servo or analogue control",
        note="Approximate L12 figures: 30-80 N peak force, 6-25 mm/s depending on gearing. Rod slides along Z (prismatic)",
        params=[("width", "Body width", 21.5, 10, 40, "mm"), ("depth", "Body thickness", 15, 8, 30, "mm"), ("height", "Body length", 62, 30, 200, "mm"),
                ("stroke", "Stroke", 30, 5, 150, "mm"), ("rod_diameter", "Rod diameter", 4, 3, 10, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']; rd=p['rod_diameter']
tab=box(w*.4,d*.6,7)-ycyl(3.2,d,0,0,3.5)
body=rbox(w,d,h,1.5,z=7)
rod=pcyl(rd,10,z=7+h)
eye=box(rd+3,d*.5,7,0,0,15+h)-ycyl(3.2,d,0,0,18.5+h)
return Compound(children=[paint(tab,DARK,'rear mount'),paint(body,DARK,'body'),paint(rod,STAINLESS,'rod'),paint(eye,STAINLESS,'rod end'),
    blk(w*.6,.1,h*.25,0,-d/2-.05,7+h*.6,WHITE,'label')])""",
        sizes=[("L12-30 (approx.)", {}), ("L12-50 (approx.)", dict(stroke=50, height=82)), ("L12-100 (approx.)", dict(stroke=100, height=132)),
               ("PQ12 20 mm (approx.)", dict(stroke=20, height=36)),
               ("L16-50 (approx.)", dict(width=24, depth=16, height=95, stroke=50, rod_diameter=5)),
               ("L16-100 (approx.)", dict(width=24, depth=16, height=145, stroke=100, rod_diameter=5)),
               ("L16-140 (approx.)", dict(width=24, depth=16, height=185, stroke=140, rod_diameter=5))],
        mates="3.2 mm holes at the rear mount and rod end take M3 pins/clevis brackets; joint it revolute at each end and prismatic along the rod"),
    "servo_horn": dict(title="Servo horn", category="Servos", color=WHITE, metallic=0, density=1150,
        summary="Plastic horn for an SG90 21T spline (4.8 mm bore) by default: single, double, cross, star arms or a round disc",
        params=[("arms", "Arms (0 = round disc)", 1, 0, 6, "count"), ("radius", "Arm length from centre", 17, 5, 30, "mm"),
                ("inner_diameter", "Spline bore", 4.8, 3, 8, "mm"), ("hub_diameter", "Hub diameter", 7, 5, 14, "mm"),
                ("height", "Overall height", 4.2, 2, 10, "mm"), ("thickness", "Arm thickness", 1.5, .8, 4, "mm"),
                ("hole_diameter", "Arm hole diameter", 1, .6, 3, "mm")],
        build="""n=int(round(p['arms'])); R=p['radius']; t=p['thickness']; hub=p['hub_diameter']; H=p['height']; hd=p['hole_diameter']
if n==0:
    sk=Circle(R)
    holes=[(r*cos(k*pi/4),r*sin(k*pi/4)) for r in (R*.5,R*.8) for k in range(8)]
else:
    w0=hub*.85; w1=max(hd+2,R*.2); L=R-w1/2
    arm=Polygon((0,-w0/2),(L,-w1/2),(L,w1/2),(0,w0/2),align=None)+Pos(L,0)*Circle(w1/2)
    sk=Circle(hub/2)
    for k in range(n):
        sk=sk+Rot(0,0,360*k/n)*arm
    m=max(1,min(6,int((L-hub/2-1)/2.5)))
    holes=[(rr*cos(2*pi*k/n),rr*sin(2*pi*k/n)) for k in range(n) for rr in [L-(L-hub/2-1)*i/m for i in range(m)]]
sk=sk-[Pos(x,y)*Circle(hd/2) for x,y in holes]
body=Pos(0,0,H-t)*extrude(sk,t)+pcyl(hub,H)
body=body-pcyl(p['inner_diameter'],H-.8)-pcyl(2.2,H+1)
return paint(body,WHITE,'horn')""",
        sizes=[("SG90 single arm", {}), ("SG90 double arm", dict(arms=2, radius=16)), ("SG90 cross", dict(arms=4, radius=10.5)),
               ("SG90 six-arm star", dict(arms=6, radius=9)),
               ("25T single arm (MG996R)", dict(arms=1, radius=24, inner_diameter=5.9, hub_diameter=9.5, height=6, thickness=2.5, hole_diameter=1.6)),
               ("25T double arm (MG996R)", dict(arms=2, radius=24, inner_diameter=5.9, hub_diameter=9.5, height=6, thickness=2.5, hole_diameter=1.6)),
               ("25T round disc Ø24", dict(arms=0, radius=12, inner_diameter=5.9, hub_diameter=9, height=6, thickness=2, hole_diameter=2.2))],
        mates="Bore (inner_diameter) presses onto the servo spline of the same size and tooth count; arm holes take M2 / 2 mm linkage pins"),
    "bus_servo": dict(title="Smart serial bus servo", category="Servos", color=DARK, metallic=.1, density=1350, multi=True,
        summary="Daisy-chained serial servo with position feedback, LX-16A class: 45.2 × 24.7 × 35.5 mm, 7.4 V, 17 kg·cm, Ø20 horn",
        note="LX-16A / STS3215 ≈ 1.6-1.9 N·m at 7.4 V; Dynamixel XL430 ≈ 1.5 N·m at 12 V, XL330 ≈ 0.6 N·m at 5 V. Output horn axis is the part origin",
        params=[("width", "Case length", 45.2, 20, 70, "mm"), ("depth", "Case width", 24.7, 12, 40, "mm"), ("height", "Case height", 35.5, 15, 60, "mm"),
                ("shaft_offset", "Horn axis to case end", 12.4, 5, 30, "mm"), ("shaft_diameter", "Output horn diameter", 20, 8, 30, "mm"),
                ("shaft_length", "Horn thickness", 3, 1, 6, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']; cx=w/2-p['shaft_offset']; sd=p['shaft_diameter']
case=drill(rbox(w,d,h,2,cx),[(cx+sx*(w/2-3.5),sy*(d/2-3.5)) for sx in (-1,1) for sy in (-1,1)],2,h-4,10)
cn=[box(3.2,6,4,cx+w/2-1.6,sy*d*.22,h*.15) for sy in (-1,1)]
case=case-cn
horn=drill(pcyl(sd,p['shaft_length'],z=h),[(sd*.32*cos(k*pi/2),sd*.32*sin(k*pi/2)) for k in range(4)],1.6,h,10)
return Compound(children=[paint(case,DARK,'case'),many(cn,WHITE,'bus connectors'),paint(horn,SILVER,'output horn'),
    blk(w*.4,.1,h*.3,cx,-d/2-.05,h*.35,WHITE,'label')])""",
        sizes=[("LX-16A", {}), ("Feetech STS3215 (approx.)", dict(height=35)),
               ("Dynamixel XL430-W250 (approx.)", dict(width=46.5, depth=28.5, height=34, shaft_offset=11.3, shaft_diameter=19, shaft_length=2.5)),
               ("Dynamixel XL330-M288 (approx.)", dict(width=34, depth=20, height=26, shaft_offset=9.4, shaft_diameter=13.5, shaft_length=2)),
               ("Dynamixel AX-12A (approx.)", dict(width=50, depth=32, height=40, shaft_offset=12, shaft_diameter=22, shaft_length=2.5))],
        mates="Horn bolt circle takes the maker's brackets (M2/M2.5 on the horn); M2 holes on the case corners fit the matching frames; 3-pin bus connectors at the far end"),
})

# ------------------------------------------------------------------ brushless & propulsion
_OUT_KEYS = ("bell_diameter", "height", "shaft_diameter", "shaft_length", "hole_spacing_a", "hole_spacing_b", "mount_hole_diameter")
_IN_KEYS = ("diameter", "height", "shaft_diameter", "shaft_length", "mount_spacing", "mount_hole_diameter")


def _kv(keys, *values):
    return dict(zip(keys, values))


CATALOG.update({
    "outrunner_motor": dict(title="Outrunner brushless motor", category="Brushless & propulsion", color=(.15, .15, .17), metallic=.3, density=2900, multi=True,
        summary="Drone/RC outrunner, 2306 by default (28.5 mm bell, M5 shaft, 16 × 16 mm M3 mount), 4-6S",
        note="Thrust depends on KV, voltage and prop: a 2306 2400 KV on 4S with a 5-inch prop gives ~1.2-1.4 kg; A2212 1000 KV on 3S with 10 × 4.5 gives ~0.8 kg. Spin the prop with a Rotor drive",
        params=[("bell_diameter", "Bell diameter", 28.5, 10, 70, "mm"), ("height", "Body height", 19.8, 8, 45, "mm"),
                ("shaft_diameter", "Shaft diameter", 5, 1, 8, "mm"), ("shaft_length", "Shaft length", 13, 3, 25, "mm"),
                ("hole_spacing_a", "Base holes, X pair spacing", 22.6, 6, 40, "mm"), ("hole_spacing_b", "Base holes, Y pair spacing", 22.6, 6, 40, "mm"),
                ("mount_hole_diameter", "Base screw size", 3, 1.6, 4, "mm")],
        build="""B=p['bell_diameter']; h=p['height']; bh=max(1.5,h*.18); a=p['hole_spacing_a']/2; b=p['hole_spacing_b']/2; hd=p['mount_hole_diameter']
bd=max(B*.92,2*max(a,b)+hd+1.5)
base=drill(pcyl(bd,bh),[(a,0),(-a,0),(0,b),(0,-b)],hd,0,min(3,bh+.5))
wz=bh+h*.12
bell=pcyl(B,h-wz,z=wz)
bell=fillet(bell.edges().sort_by(Axis.Z)[-1:],min(B*.05,1.5))
bell=drill(bell,[(B*.27*cos(k*pi/3),B*.27*sin(k*pi/3)) for k in range(6)],B*.13,h-1,5)
return Compound(children=[paint(base,BLACK,'base'),paint(pcyl(B*.86,h*.12,z=bh),COPPER,'windings'),paint(bell,(.15,.15,.17),'bell'),
    paint(pcyl(B+.2,h*.08,z=wz),SILVER,'magnet ring band'),paint(pcyl(p['shaft_diameter'],p['shaft_length'],z=h),STEEL,'shaft')])""",
        sizes=[("1104 (approx.)", _kv(_OUT_KEYS, 14, 10, 1.5, 4, 12.7, 12.7, 2)), ("1404 (approx.)", _kv(_OUT_KEYS, 18.6, 12.5, 1.5, 5, 12.7, 12.7, 2)),
               ("2204", _kv(_OUT_KEYS, 27.5, 17.5, 5, 13, 16, 19, 3)), ("2207", _kv(_OUT_KEYS, 28.5, 22, 5, 13, 22.6, 22.6, 3)),
               ("2306", _kv(_OUT_KEYS, 28.5, 19.8, 5, 13, 22.6, 22.6, 3)), ("2212 (A2212)", _kv(_OUT_KEYS, 27.7, 27, 3.17, 12, 16, 19, 3)),
               ("2806.5 (approx.)", _kv(_OUT_KEYS, 33.5, 19.4, 5, 13, 26.9, 26.9, 3)), ("2814 (approx.)", _kv(_OUT_KEYS, 35, 33, 5, 15, 19, 25, 3)),
               ("3508 (approx.)", _kv(_OUT_KEYS, 41.6, 26.5, 4, 15, 25, 25, 3)), ("4114 (approx.)", _kv(_OUT_KEYS, 46, 27.5, 5, 15, 25, 25, 3)),
               ("5010 (approx.)", _kv(_OUT_KEYS, 56, 23, 6, 15, 30, 30, 3))],
        mates="Shaft (M5 on 22-28xx, 3.17 mm on A2212 via a prop adapter) takes the prop bore; base screws on the X/Y pair spacings fit the frame or an X-mount"),
    "inrunner_motor": dict(title="Inrunner brushless motor", category="Brushless & propulsion", color=(.13, .25, .60), metallic=.35, density=4300, multi=True,
        summary="Can-type brushless motor for RC cars and EDFs, 3650 by default (36 × 50 mm, 3.175 mm shaft, M3 on 25 mm)",
        note="3650 ~ 3000-5000 KV on 2-3S; 4074 ~ 2000 KV on 4-6S for 1/8 scale. The can clamps in a motor mount by its diameter",
        params=[("diameter", "Can diameter", 36, 15, 60, "mm"), ("height", "Can length", 50, 20, 110, "mm"),
                ("shaft_diameter", "Shaft diameter", 3.175, 2, 8, "mm"), ("shaft_length", "Shaft length", 15, 6, 30, "mm"),
                ("mount_spacing", "Face screw spacing", 25, 0, 40, "mm"), ("mount_hole_diameter", "Face screw size", 3, 2, 4.5, "mm")],
        build="""D=p['diameter']; h=p['height']; sd=p['shaft_diameter']; q=p['mount_spacing']/2
can=pcyl(D,h*.76,z=h*.12)-[tube(D+1,D-.8,.8,h*.12+h*.76*f) for f in (.2,.4,.6,.8)]
front=pcyl(D,h*.12,z=h*.88)
if q>0:
    front=drill(front,[(q,0),(-q,0),(0,q),(0,-q)],p['mount_hole_diameter'],h-4,10)
return Compound(children=[paint(pcyl(D,h*.12),BLACK,'end bell'),paint(can,(.13,.25,.60),'can'),paint(front,SILVER,'front plate'),
    paint(pcyl(max(sd*3,D*.25),1.5,z=h),SILVER,'bearing boss'),paint(pcyl(sd,p['shaft_length'],z=h+1.5),STEEL,'shaft')])""",
        sizes=[("2430 (approx.)", _kv(_IN_KEYS, 24, 30, 2.3, 9, 16, 2)), ("2838", _kv(_IN_KEYS, 28, 38, 3.175, 13, 19, 2.5)),
               ("2845", _kv(_IN_KEYS, 28, 45, 3.175, 13, 19, 2.5)), ("3650", _kv(_IN_KEYS, 36, 50, 3.175, 15, 25, 3)),
               ("3660", _kv(_IN_KEYS, 36, 60, 3.175, 15, 25, 3)), ("3674 (approx.)", _kv(_IN_KEYS, 36, 74, 5, 17, 25, 3)),
               ("4074 (approx.)", _kv(_IN_KEYS, 40, 74, 5, 18, 30, 4)), ("4092 (approx.)", _kv(_IN_KEYS, 40, 92, 5, 18, 30, 4))],
        mates="Can diameter fits the same-size clamp/EDF mount; shaft takes a pinion or EDF rotor of that bore; face screws on the listed spacing"),
    "gimbal_motor": dict(title="Gimbal brushless motor (hollow shaft)", category="Brushless & propulsion", color=(.15, .15, .17), metallic=.3, density=4000, multi=True,
        summary="Low-KV gimbal / robot-joint outrunner, 2804 class (33 mm, 13 mm tall, 5 mm hollow shaft)",
        note="Driven by FOC for smooth slow rotation; ~0.05-0.1 N·m (2804) to ~0.5 N·m (5208); pair with an AS5600/AS5048 encoder",
        params=[("bell_diameter", "Bell diameter", 33, 20, 90, "mm"), ("height", "Height", 13, 8, 35, "mm"),
                ("inner_diameter", "Hollow shaft bore", 5, 2, 25, "mm"), ("top_hole_circle", "Top bolt circle", 12, 6, 60, "mm"),
                ("base_hole_circle", "Base bolt circle", 19, 8, 70, "mm"), ("mount_hole_diameter", "Screw size", 2, 1.6, 4, "mm")],
        build="""B=p['bell_diameter']; h=p['height']; bore=p['inner_diameter']; tc=p['top_hole_circle']/2; bc=p['base_hole_circle']/2; hd=p['mount_hole_diameter']
base=drill(pcyl(B*.9,h*.3),[(bc*cos(k*pi/2+pi/4),bc*sin(k*pi/2+pi/4)) for k in range(4)],hd,0,2.5)-pcyl(bore,h)
bell=drill(pcyl(B,h*.62,z=h*.38),[(tc*cos(k*pi/2),tc*sin(k*pi/2)) for k in range(4)],hd,h-2.5,5)-pcyl(bore,h)
return Compound(children=[paint(base,BLACK,'base'),paint(tube(B*.84,bore+2,h*.08,h*.3),COPPER,'windings'),paint(bell,(.15,.15,.17),'bell')])""",
        sizes=[("2804 (approx.)", {}), ("3506 (approx.)", dict(bell_diameter=40, height=18, inner_diameter=6, top_hole_circle=16, base_hole_circle=25, mount_hole_diameter=3)),
               ("4108 (approx.)", dict(bell_diameter=46, height=23, inner_diameter=8, top_hole_circle=19, base_hole_circle=30, mount_hole_diameter=3)),
               ("5208 (approx.)", dict(bell_diameter=58, height=24, inner_diameter=10, top_hole_circle=25, base_hole_circle=38, mount_hole_diameter=3)),
               ("6208 (approx.)", dict(bell_diameter=70, height=24, inner_diameter=12, top_hole_circle=30, base_hole_circle=45, mount_hole_diameter=3))],
        mates="Hollow bore passes wires or a same-size shaft; the top bolt circle carries the load, the base circle bolts to the frame"),
    "esc_board": dict(title="Brushless ESC", category="Brushless & propulsion", color=(.25, .50, .85), metallic=0, density=2100, multi=True,
        summary="Single brushless speed controller in heat-shrink, 30 A class by default (45 × 24 × 11 mm) with heatsink and lead stubs",
        note="Battery leads at -X (red +, black -), three motor leads at +X; current rating sets wire gauge (30 A ≈ 14-16 AWG)",
        params=[("width", "Length", 45, 15, 110, "mm"), ("depth", "Width", 24, 10, 50, "mm"), ("height", "Thickness", 11, 3, 25, "mm"),
                ("wire_diameter", "Lead diameter", 2.3, .8, 6, "mm"), ("lead_length", "Lead stub length", 20, 0, 80, "mm"),
                ("heatsink", "Heatsink (0/1)", 1, 0, 1, "count")],
        build="""w=p['width']; d=p['depth']; h=p['height']; wd=p['wire_diameter']; L=p['lead_length']; zc=h*.45
parts=[paint(rbox(w,d,h,min(d,h)*.3),(.25,.50,.85),'heat shrink')]
if p['heatsink']>.5:
    n=max(2,int(d/3))
    parts+=[blk(w*.6,d*.85,1,0,0,h,ALUMINIUM,'heatsink base'),many(grid(Box(w*.6,.8,2.5,align=AMIN),1,n,1,d*.85/n,0,0,h+1),ALUMINIUM,'heatsink fins')]
if L>0:
    parts+=[paint(xcyl(wd,L,-w/2-L/2,-wd*.6,zc),RED,'battery +'),paint(xcyl(wd,L,-w/2-L/2,wd*.6,zc),BLACK,'battery -'),
            many([xcyl(wd*.85,L,w/2+L/2,k*wd*1.05,zc) for k in (-1,0,1)],BLACK,'motor leads')]
return Compound(children=parts)""",
        sizes=[("6 A (approx.)", dict(width=20, depth=12, height=4, wire_diameter=1, heatsink=0)),
               ("12 A (approx.)", dict(width=26, depth=18, height=6, wire_diameter=1.6, heatsink=0)),
               ("20 A (approx.)", dict(width=45, depth=24, height=9, wire_diameter=2, heatsink=0)), ("30 A (approx.)", {}),
               ("40 A (approx.)", dict(width=55, depth=28, height=12, wire_diameter=2.8)),
               ("60 A (approx.)", dict(width=70, depth=33, height=15, wire_diameter=3.6)),
               ("80 A (approx.)", dict(width=80, depth=38, height=17, wire_diameter=4.3))],
        mates="Battery leads take an XT30/XT60 of the same current class; motor leads take 2/3.5/4 mm bullets to the motor; strap it to an arm or frame"),
    "edf_unit": dict(title="Ducted fan (EDF) unit", category="Brushless & propulsion", color=(.15, .15, .16), metallic=.1, density=2200, multi=True,
        summary="Electric ducted fan, 70 mm class by default (76 mm duct, 12 blades), inrunner inside; thrust up, inlet on top",
        note="Approximate static thrust: 30 mm ~0.2 kg, 50 mm ~0.6 kg, 64 mm ~1.0-1.3 kg (4S), 70 mm ~1.5 kg (4-6S), 90 mm ~3-4 kg (6-8S)",
        params=[("diameter", "Duct outer diameter", 76, 25, 130, "mm"), ("height", "Duct length", 70, 20, 130, "mm"),
                ("blades", "Rotor blades", 12, 3, 14, "count")],
        build="""D=p['diameter']; H=p['height']; t=max(1,D*.025); n=int(round(p['blades'])); hub=D*.42
lh=max(1.5,H*.05)
r0=hub/2-.5; r1=D/2-t-.4; L=r1-r0; ch=min(H*.12,2*pi*r1/n*1.1)
blades=[Rot(0,0,360*k/n)*Pos(r0+L/2,0,H*.76)*Rot(35,0,0)*Box(L,ch,max(.6,D*.012)) for k in range(n)]
m=max(3,min(7,n//2)); rv=D/2-t-r0
vanes=[Rot(0,0,360*k/m+180/m)*Pos(r0+rv/2,0,H*.35)*Rot(0,0,8)*Box(rv,.9,H*.3) for k in range(m)]
return Compound(children=[paint(tube(D,D-2*t,H),(.15,.15,.16),'duct'),paint(tube(D*1.08,D-2*t,lh,H-lh),(.15,.15,.16),'inlet lip'),
    paint(pcyl(hub,H*.58,z=H*.12),SILVER,'motor housing'),paint(Cone(hub*.25,hub/2,H*.12,align=AMIN),(.15,.15,.16),'tail cone'),
    many(vanes,(.15,.15,.16),'stator vanes'),paint(pcyl(hub,H*.12,z=H*.70),DARK,'rotor hub'),many(blades,DARK,'rotor blades'),
    paint(Pos(0,0,H*.82)*Cone(hub/2,hub*.12,H*.14,align=AMIN),SILVER,'spinner')])""",
        sizes=[("30 mm (approx.)", dict(diameter=33, height=38, blades=5)), ("40 mm (approx.)", dict(diameter=44, height=45, blades=6)),
               ("50 mm (approx.)", dict(diameter=54, height=50, blades=11)), ("64 mm (approx.)", dict(diameter=69, height=65, blades=12)),
               ("70 mm", {}), ("80 mm (approx.)", dict(diameter=86, height=75, blades=12)), ("90 mm (approx.)", dict(diameter=96, height=85, blades=12)),
               ("120 mm (approx.)", dict(diameter=128, height=110, blades=12))],
        mates="Duct outer diameter slides into a same-size nacelle or fuselage bore; thrust acts along +Z"),
    "prop_adapter": dict(title="Prop adapter (collet)", category="Brushless & propulsion", color=SILVER, metallic=.35, density=2900, multi=True,
        summary="Collet prop adapter: 3.17 mm motor shaft to an M5 prop stud by default",
        params=[("inner_diameter", "Motor shaft bore", 3.17, 1.5, 8, "mm"), ("shaft_diameter", "Prop stud thread (M)", 5, 2, 10, "mm"),
                ("shaft_length", "Stud length", 14, 4, 30, "mm"), ("hub_diameter", "Collet diameter", 10, 5, 25, "mm"),
                ("height", "Collet height", 12, 4, 25, "mm")],
        build="""bd=p['inner_diameter']; hd=p['hub_diameter']; h=p['height']
body=Cone(hd*.38,hd/2,h*.45,align=AMIN)+pcyl(hd,h*.55-1.2,z=h*.45)+pcyl(hd*1.5,1.2,z=h-1.2)
body=body-[box(hd+1,.6,h*.4),box(.6,hd+1,h*.4)]-pcyl(bd,h*.85)
return Compound(children=[paint(body,SILVER,'collet body'),paint(pcyl(p['shaft_diameter'],p['shaft_length'],z=h),STEEL,'prop stud')])""",
        sizes=[("2 mm → M3 (micro)", dict(inner_diameter=2, shaft_diameter=3, shaft_length=9, hub_diameter=6, height=8)),
               ("2.3 mm → M5", dict(inner_diameter=2.3)), ("3.17 mm → M5 (A2212)", {}),
               ("4 mm → M6", dict(inner_diameter=4, shaft_diameter=6, shaft_length=16, hub_diameter=12, height=14)),
               ("5 mm → M8", dict(inner_diameter=5, shaft_diameter=8, shaft_length=20, hub_diameter=14, height=16)),
               ("6 mm → M8", dict(inner_diameter=6, shaft_diameter=8, shaft_length=20, hub_diameter=16, height=18))],
        mates="Bore slides over the motor shaft of the same diameter; the stud takes the propeller bore (prop bore = stud thread)"),
    "motor_x_mount": dict(title="Motor X-mount plate", category="Brushless & propulsion", color=ALUMINIUM, metallic=.25, density=2700,
        summary="Aluminium cross mount for outrunners, A2212 pattern (16 / 19 mm, M3) with 3.4 mm frame holes in the arms",
        params=[("width", "Arm span", 45, 20, 90, "mm"), ("height", "Thickness", 3, 1, 6, "mm"), ("arm_width", "Arm width", 8, 5, 15, "mm"),
                ("hole_spacing_a", "Motor holes, X pair spacing", 16, 6, 40, "mm"), ("hole_spacing_b", "Motor holes, Y pair spacing", 19, 6, 40, "mm"),
                ("mount_hole_diameter", "Motor screw hole", 3.2, 1.6, 4.2, "mm"), ("inner_diameter", "Centre clearance hole", 8, 2, 20, "mm")],
        build="""W=p['width']; t=p['height']; aw=p['arm_width']; a=p['hole_spacing_a']/2; b=p['hole_spacing_b']/2; hd=p['mount_hole_diameter']
sk=Circle(max(a,b)+hd/2+2)
arm=Rectangle(W-aw,aw)+Pos((W-aw)/2,0)*Circle(aw/2)+Pos(-(W-aw)/2,0)*Circle(aw/2)
for ang in (45,135):
    sk=sk+Rot(0,0,ang)*arm
r=W/2-aw/2
holes=[Pos(x,y)*Circle(hd/2) for x,y in ((a,0),(-a,0),(0,b),(0,-b))]
holes+=[Pos(r*cos(k*pi/2+pi/4),r*sin(k*pi/2+pi/4))*Circle(1.7) for k in range(4)]+[Circle(p['inner_diameter']/2)]
return paint(extrude(sk-holes,t),ALUMINIUM,'x-mount')""",
        sizes=[("A2212 (16 / 19 mm)", {}), ("22xx-23xx (16 × 16 square)", dict(width=50, hole_spacing_a=22.6, hole_spacing_b=22.6)),
               ("28xx (19 / 25 mm)", dict(width=55, hole_spacing_a=19, hole_spacing_b=25)),
               ("35xx (25 mm circle)", dict(width=60, hole_spacing_a=25, hole_spacing_b=25)),
               ("11xx-14xx (9 × 9, M2)", dict(width=30, arm_width=6, hole_spacing_a=12.7, hole_spacing_b=12.7, mount_hole_diameter=2.2, inner_diameter=4))],
        mates="Motor base screws on the X/Y pair spacings; arm-tip holes (3.4 mm) bolt to the airframe; centre hole clears the motor's rear shaft clip"),
})

# ------------------------------------------------------------------ controller boards
_UNO_BODY = """parts.append(usb(5,-w/2+1.8,Y(38.1),t,180))
parts+=barrel(-w/2+5.2,Y(7.6),t,180)
parts+=header(10,1,X(29.3),Y(50.8),t,below=t,female=True)+header(8,1,X(55.2),Y(50.8),t,below=t,female=True)
parts+=header(8,1,X(36.8),Y(2.6),t,below=t,female=True)
parts+=ecap(6.3,6.5,X(17.5),Y(5),t)+ecap(6.3,6.5,X(17.5),Y(13),t)
parts+=[blk(11,4.6,3.6,X(31.5),Y(12),t,SILVER,'crystal'),blk(6,6,3.5,X(6.5),Y(49),t,SILVER,'reset switch'),
        paint(pcyl(3.5,1,X(6.5),Y(49),t+3.5),RED,'reset button'),blk(5,5,.9,X(19),Y(30),t,CHIP,'usb chip'),
        led_smd(X(25),Y(41),t,GREEN),led_smd(X(25),Y(44),t,YELLOW)]"""

CATALOG.update({
    "arduino_uno": dict(title="Arduino Uno R3", category="Controller boards", color=TEAL, metallic=0, density=2000, multi=True,
        summary="ATmega328P board, 68.6 × 53.4 mm, 5 V logic, USB-B and 2.1 mm DC jack, female headers, 4 × Ø3.2 holes",
        note="7-12 V on the jack (or 5 V USB); 14 digital I/O (6 PWM), 6 analogue in; 20 mA per pin",
        params=[("width", "Board length", 68.6, 60, 80, "mm"), ("depth", "Board width", 53.4, 45, 60, "mm"),
                ("height", "Board thickness", 1.6, 1, 2, "mm"), ("mount_hole_diameter", "Mount hole", 3.2, 2.5, 3.5, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; sx=w/68.6; sy=d/53.4
X=lambda v:-w/2+v*sx
Y=lambda v:-d/2+v*sy
parts=[pcb(w,d,t,TEAL,[(X(14),Y(2.5)),(X(15.3),Y(50.7)),(X(66.1),Y(7.6)),(X(66.1),Y(35.5))],p['mount_hole_diameter'],.8)]
""" + _UNO_BODY + """
parts+=header(6,1,X(57.2),Y(2.6),t,below=t,female=True)+header(3,2,X(64.6),Y(27.9),t,below=t,along_y=True)
parts+=[blk(37,10,3,X(47.5),Y(17.8),t,BLACK,'DIP socket'),blk(35.5,7.5,3.5,X(47.5),Y(17.8),t+3,CHIP,'ATmega328P')]
return Compound(children=parts)""",
        sizes=[("Uno R3", {})],
        mates="Shields plug into the female headers (0.1 in pitch, 160 mil offset between D7 and D8); 4 × M3 holes take standoffs; USB-B cable and 5.5 × 2.1 mm barrel plug"),
    "arduino_mega": dict(title="Arduino Mega 2560", category="Controller boards", color=TEAL, metallic=0, density=1900, multi=True,
        summary="ATmega2560 board, 101.6 × 53.3 mm, 54 digital I/O and 16 analogue in, Uno-compatible headers plus a 2 × 18 header",
        params=[("width", "Board length", 101.6, 90, 115, "mm"), ("depth", "Board width", 53.3, 45, 60, "mm"),
                ("height", "Board thickness", 1.6, 1, 2, "mm"), ("mount_hole_diameter", "Mount hole", 3.2, 2.5, 3.5, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; sx=w/101.6; sy=d/53.3
X=lambda v:-w/2+v*sx
Y=lambda v:-d/2+v*sy
holes=[(X(14),Y(2.5)),(X(15.3),Y(50.7)),(X(66.1),Y(7.6)),(X(66.1),Y(35.5)),(X(90.2),Y(50.7)),(X(96.5),Y(2.5))]
parts=[pcb(w,d,t,TEAL,holes,p['mount_hole_diameter'],.8)]
""" + _UNO_BODY + """
parts+=header(8,1,X(77.5),Y(50.8),t,below=t,female=True)+header(8,1,X(57.2),Y(2.6),t,below=t,female=True)+header(8,1,X(79.4),Y(2.6),t,below=t,female=True)
parts+=header(18,2,X(94),Y(26.6),t,below=t,along_y=True,female=True)+header(3,2,X(86.5),Y(27.9),t,below=t,along_y=True)
parts.append(paint(Pos(X(58),Y(29),t)*Rot(0,0,45)*box(14,14,1.4),CHIP,'ATmega2560'))
return Compound(children=parts)""",
        sizes=[("Mega 2560 R3", {})],
        mates="Uno shields plug into the matching headers; Mega shields also use the 2 × 18 end header; 6 × M3 holes (four shared with the Uno)"),
    "arduino_nano": dict(title="Arduino Nano (breadboard board)", category="Controller boards", color=PCB_BLUE, metallic=0, density=2700, multi=True,
        summary="Nano 43.2 × 18.5 mm, 2 × 15 pins on a 0.6 in (15.24 mm) row spacing, mini-USB, standing on its header pins",
        note="5 V ATmega328P (Nano Every ATmega4809, Nano ESP32 ESP32-S3 at 3.3 V); presets include the Pro Mini and Pro Micro outlines",
        params=[("width", "Board length", 43.2, 25, 60, "mm"), ("depth", "Board width", 18.5, 15, 25, "mm"), ("height", "Board thickness", 1.6, .8, 1.8, "mm"),
                ("pins_per_side", "Pins per side", 15, 8, 20, "count"), ("row_spacing", "Pin row spacing", 15.24, 10, 25, "mm"),
                ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm"), ("usb", "USB (0 none, 1 USB-C, 2 micro, 3 mini)", 3, 0, 3, "count")],
        build="""w=p['width']; d=p['depth']; t=p['height']
parts,z=devboard(w,d,t,PCB_BLUE,p['pins_per_side'],p['row_spacing'],p['pin_length'],corners(w,d,1.3),1.8,.6)
k=[0,1,2,4][int(round(p['usb']))]
if k:
    parts.append(usb(k,-w/2+2.5,0,z,180))
parts+=[paint(Pos(w*.1,0,z)*Rot(0,0,45)*box(7,7,1.2),CHIP,'MCU'),blk(3,6,2,-w*.08,0,z,SILVER,'reset'),
        led_smd(-w*.22,d*.15,z,GREEN),led_smd(-w*.22,-d*.15,z,RED)]
parts+=header(3,2,w/2-3.5,0,z,below=0,along_y=True)
return Compound(children=parts)""",
        sizes=[("Nano (mini-USB)", {}), ("Nano Every", dict(width=45, depth=18, usb=2)), ("Nano ESP32", dict(width=45, depth=18, usb=1)),
               ("Pro Mini (no USB)", dict(width=33, depth=18, pins_per_side=12, usb=0)), ("Pro Micro", dict(width=33, depth=18, pins_per_side=12, usb=2))],
        mates="Header pins (0.1 in pitch, rows 0.6 in apart) plug into a breadboard or 2 × 15 female sockets; Ø1.8 corner holes take M1.6/M2"),
    "esp32_devkitc": dict(title="ESP32 DevKitC", category="Controller boards", color=PCB_BLACK, metallic=0, density=2400, multi=True,
        summary="ESP32-WROOM-32 dev board, 54.4 × 27.9 mm, 2 × 19 pins on 25.4 mm rows, micro-USB, Wi-Fi + Bluetooth, 3.3 V",
        params=[("width", "Board length", 54.4, 40, 70, "mm"), ("depth", "Board width", 27.9, 20, 35, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("pins_per_side", "Pins per side", 19, 10, 25, "count"), ("row_spacing", "Pin row spacing", 25.4, 15, 30, "mm"),
                ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm"), ("antenna_overhang", "Antenna overhang", 5, 0, 10, "mm")],
        build="return wroom(p,25.5,18,17.6,16,PCB_BLACK,2.5,0)",
        sizes=[("DevKitC V4 (38 pin)", {}), ("DOIT DevKit V1 (30 pin)", dict(width=51.5, depth=28.3, pins_per_side=15, antenna_overhang=0)),
               ("ESP32-S3-DevKitC-1 (approx.)", dict(width=62.7, depth=25.4, pins_per_side=22, row_spacing=22.86, antenna_overhang=4))],
        mates="Straddles two breadboards (rows 1 in apart) or plugs into 2 × 19 female headers at 0.1 in pitch; antenna end must stay clear of metal"),
    "nodemcu_esp8266": dict(title="ESP8266 NodeMCU / D1 mini", category="Controller boards", color=PCB_BLACK, metallic=0, density=2400, multi=True,
        summary="NodeMCU v2 (ESP-12E), 48 × 26 mm, 2 × 15 pins on 22.86 mm rows, micro-USB, 3.3 V Wi-Fi",
        params=[("width", "Board length", 48, 30, 65, "mm"), ("depth", "Board width", 26, 20, 35, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("pins_per_side", "Pins per side", 15, 8, 20, "count"), ("row_spacing", "Pin row spacing", 22.86, 15, 30, "mm"),
                ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm"), ("antenna_overhang", "Antenna overhang", 0, 0, 10, "mm"),
                ("mount_hole_diameter", "Corner holes (0 = none)", 3, 0, 3.5, "mm")],
        build="return wroom(p,24,16,15,12,PCB_BLUE if p['width']<40 else PCB_BLACK,2.4,p['mount_hole_diameter'])",
        sizes=[("NodeMCU v2 (Amica)", {}), ("NodeMCU v3 (LoLin)", dict(width=58, depth=31, row_spacing=27.94)),
               ("Wemos D1 mini", dict(width=34.2, depth=25.6, pins_per_side=8, mount_hole_diameter=0))],
        mates="Header pins at 0.1 in pitch plug into a breadboard or female headers (v3 is too wide for one breadboard); D1 mini shields stack on its 2 × 8 pins"),
    "raspberry_pi_pico": dict(title="Raspberry Pi Pico", category="Controller boards", color=PCB_GREEN, metallic=0, density=1900, multi=True,
        summary="RP2040 board, 51 × 21 × 1 mm, 2 × 20 pins on 17.78 mm rows, micro-USB, 4 × Ø2.1 holes (47 × 11.4 mm)",
        note="3.3 V logic, 1.8-5.5 V on VSYS; Pico 2 and Pico W share the outline",
        params=[("width", "Board length", 51, 45, 60, "mm"), ("depth", "Board width", 21, 18, 25, "mm"), ("height", "Board thickness", 1, .8, 1.6, "mm"),
                ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']
parts,z=devboard(w,d,t,PCB_GREEN,20,17.78,p['pin_length'],[(sx*(w/2-2),sy*5.7) for sx in (-1,1) for sy in (-1,1)],2.1,.5)
parts+=[usb(2,-w/2+1.5,0,z,180),blk(7,7,.9,w*.08,0,z,CHIP,'RP2040'),blk(5.3,5.3,1.7,-w*.17,0,z,CHIP,'flash'),
        blk(4.5,3.5,1.6,-w*.33,4.2,z,WHITE,'BOOTSEL'),blk(3.2,2.5,.8,w*.25,-4,z,SILVER,'crystal'),led_smd(-w*.36,-4.5,z,GREEN),
        many(grid(Box(1.6,1.6,.05,align=AMIN),1,3,1,2.54,w/2-1.5,0,z),GOLD,'debug pads')]
return Compound(children=parts)""",
        sizes=[("Pico / Pico 2 with headers", {}), ("Pico, no headers (castellated)", dict(pin_length=0))],
        mates="Pins at 0.1 in pitch, rows 0.7 in apart, plug into a breadboard or 2 × 20 sockets; castellated edges solder flat to a carrier; M2 holes on 47 × 11.4 mm"),
    "raspberry_pi_b": dict(title="Raspberry Pi 4 / 5 Model B", category="Controller boards", color=PCB_GREEN, metallic=0, density=2150, multi=True,
        summary="85 × 56 mm single-board computer, 40-pin GPIO, M2.5 holes on 58 × 49 mm, USB/Ethernet on the short edge, USB-C power",
        note="5 V 3 A (Pi 4) / 5 A (Pi 5) on USB-C; GPIO is 3.3 V. Pi 3B+ and Pi 5 share the hole pattern and GPIO position",
        params=[("width", "Board length", 85, 80, 90, "mm"), ("depth", "Board width", 56, 50, 60, "mm"), ("height", "Board thickness", 1.4, 1, 1.8, "mm"),
                ("mount_hole_diameter", "Mount hole", 2.7, 2.2, 3.2, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; sx=w/85; sy=d/56
X=lambda v:-w/2+v*sx
Y=lambda v:-d/2+v*sy
parts=[pcb(w,d,t,PCB_GREEN,[(X(3.5),Y(3.5)),(X(61.5),Y(3.5)),(X(3.5),Y(52.5)),(X(61.5),Y(52.5))],p['mount_hole_diameter'],3)]
parts+=header(20,2,X(32.5),Y(52.5),t,below=t)
ub=box(17.6,13.2,15.6)-[box(2,12,5.5,7.8,0,1.5+k*7.5) for k in (0,1)]
parts+=[paint(Pos(w/2-6.6,Y(yy),t)*ub,SILVER,'usb-a pair') for yy in (9,27)]
parts.append(paint(box(21.3,16,13.6,w/2-7.65,Y(45.75),t)-box(2,12,9,w/2+2.35,Y(45.75),t+2),SILVER,'ethernet'))
parts+=[usb(1,X(11.2),-d/2+2.65,t,-90)]+[paint(Pos(X(xx),-d/2+3.2,t)*(box(6.5,7.5,3)-box(5.5,2,2,0,-2.8,.5)),SILVER,'micro hdmi') for xx in (26,39.5)]
parts+=[blk(7,12,6,X(53.5),-d/2+7,t,BLACK,'audio jack'),paint(ycyl(6,2.5,X(53.5),-d/2+.25,t+3),BLACK,'audio jack barrel')]
parts+=[blk(15,15,2.4,X(29),Y(32),t,SILVER,'SoC'),blk(15,10,1,X(46),Y(32),t,CHIP,'RAM'),
        blk(3.5,22,5.5,X(45),Y(15),t,WHITE,'camera connector'),blk(3.5,22,5.5,X(4.5),Y(28),t,WHITE,'display connector'),
        led_smd(X(1.5),Y(8),t,RED),led_smd(X(1.5),Y(11),t,GREEN)]
return Compound(children=parts)""",
        sizes=[("Pi 4 Model B", {})],
        mates="M2.5 standoffs on the 58 × 49 mm hole rectangle; HATs plug onto the 2 × 20 GPIO (0.1 in pitch) and share the holes"),
    "teensy_4": dict(title="Teensy 4.0 / 4.1", category="Controller boards", color=PCB_GREEN, metallic=0, density=1700, multi=True,
        summary="600 MHz iMXRT1062 board, Teensy 4.0: 35.6 × 17.8 mm, 2 × 14 pins on 15.24 mm rows, micro-USB",
        note="3.3 V logic (not 5 V tolerant); Teensy 4.1 adds a microSD socket and Ethernet pads",
        params=[("width", "Board length", 35.56, 30, 65, "mm"), ("depth", "Board width", 17.78, 15, 20, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("pins_per_side", "Pins per side", 14, 10, 26, "count"), ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']
parts,z=devboard(w,d,t,PCB_GREEN,p['pins_per_side'],15.24,p['pin_length'])
parts+=[usb(2,-w/2+2,0,z,180),blk(10,10,1.2,-w/2+16,0,z,CHIP,'iMXRT1062'),blk(3,4,1.5,-w/2+24,0,z,WHITE,'program button')]
if w>50:
    parts.append(blk(12,11.5,1.6,w/2-7,0,z,SILVER,'microSD socket'))
return Compound(children=parts)""",
        sizes=[("Teensy 4.0 / 3.2", {}), ("Teensy 4.1", dict(width=60.96, pins_per_side=24))],
        mates="Pins at 0.1 in pitch, rows 0.6 in apart: breadboard or 2 × 14 (4.1: 2 × 24) female headers"),
    "stm32_bluepill": dict(title="STM32 Blue Pill / Black Pill", category="Controller boards", color=PCB_BLUE, metallic=0, density=2700, multi=True,
        summary="STM32F103C8 board, 53 × 22.8 mm, 2 × 20 pins on 15.24 mm rows, micro-USB, BOOT jumpers, 4-pin SWD header",
        note="3.3 V logic, 72 MHz Cortex-M3 (Black Pill: STM32F411, 100 MHz, USB-C)",
        params=[("width", "Board length", 53, 40, 65, "mm"), ("depth", "Board width", 22.8, 18, 26, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("pins_per_side", "Pins per side", 20, 15, 24, "count"), ("row_spacing", "Pin row spacing", 15.24, 12, 25, "mm"),
                ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm"), ("usb", "USB (1 USB-C, 2 micro)", 2, 1, 2, "count")],
        build="""w=p['width']; d=p['depth']; t=p['height']
parts,z=devboard(w,d,t,PCB_BLACK if d<22 else PCB_BLUE,p['pins_per_side'],p['row_spacing'],p['pin_length'])
parts+=[usb(p['usb'],-w/2+2,0,z,180),paint(Pos(w*.05,0,z)*Rot(0,0,45)*box(7,7,1.4),CHIP,'STM32'),
        blk(11,4.6,3.6,w*.28,0,z,SILVER,'crystal'),blk(3.5,6,2,-w*.32,d*.2,z,SILVER,'reset')]
parts+=header(3,2,-w*.15,0,z,below=0)
parts+=[blk(2.4,5,6,-w*.15+sx*2.54,0,z+2.5,YELLOW,'jumper') for sx in (-1,1)]
parts+=header(4,1,w/2-1.5,0,z,below=0,along_y=True)
return Compound(children=parts)""",
        sizes=[("Blue Pill (STM32F103)", {}), ("WeAct Black Pill (STM32F411)", dict(width=52.8, depth=20.8, usb=1))],
        mates="Pins at 0.1 in pitch, rows 0.6 in apart: breadboard or 2 × 20 female headers; SWD header takes an ST-Link"),
    "l298n_driver": dict(title="L298N dual H-bridge module", category="Controller boards", color=PCB_RED, metallic=0, density=2600, multi=True,
        summary="43 × 43 mm motor driver with heatsink, 2 A per channel, 5-35 V; screw terminals for two motors and power, 4 × M3 holes",
        note="Drives two DC motors or one bipolar stepper; ~2 V drop at 1 A (bipolar transistors). ENA/ENB take PWM",
        params=[("width", "Board length", 43, 35, 50, "mm"), ("depth", "Board width", 43, 35, 50, "mm"), ("height", "Board thickness", 1.6, 1, 2, "mm"),
                ("mount_hole_diameter", "Mount hole", 3, 2.5, 3.5, "mm"), ("heatsink_height", "Heatsink height", 25, 10, 35, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; hh=p['heatsink_height']; hy=d*.12
parts=[pcb(w,d,t,PCB_RED,corners(w,d,3),p['mount_hole_diameter'],1)]
fins=[box(1.4,9,hh,-10.5+k*3.5,hy+6,t) for k in range(7)]
parts+=[paint(box(23,3,hh,0,hy,t)+fins,BLACK,'heatsink'),blk(20,4.5,10,0,hy-3.75,t+3,CHIP,'L298N')]
parts+=terminal(2,-w/2+3.8,d*.05,t,-90)+terminal(2,w/2-3.8,d*.05,t,90)+terminal(3,-w*.15,-d/2+3.8,t)
parts+=header(6,1,w*.22,-d/2+2.5,t,below=t)
parts+=ecap(8,11,-w*.3,-d*.2,t)+ecap(8,11,w*.3,-d*.2,t)+[blk(6.5,6,2.3,0,-d*.12,t,CHIP,'78M05 regulator')]
return Compound(children=parts)""",
        sizes=[("L298N module", {})],
        mates="Motor wires into the side screw terminals (5.08 mm), supply into the 3-way terminal; M3 standoffs at the corners (37 mm square); logic header 0.1 in"),
    "stepstick_driver": dict(title="StepStick stepper driver (A4988 / DRV8825)", category="Controller boards", color=PCB_RED, metallic=0, density=3000, multi=True,
        summary="Pololu-footprint stepper driver, 20.3 × 15.2 mm, 2 × 8 pins on 12.7 mm rows, finned heatsink, current trim pot",
        note="A4988: 8-35 V, ~1 A without cooling (2 A max), 1/16 microstep; DRV8825: 8.2-45 V, 1.5-2.2 A, 1/32; TMC2209: silent, 2 A RMS",
        params=[("width", "Board length", 20.32, 15, 25, "mm"), ("depth", "Board width", 15.24, 12, 20, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm"), ("heatsink_size", "Heatsink size", 9, 5, 14, "mm"),
                ("heatsink_height", "Heatsink height", 5, 3, 12, "mm"), ("board_colour", "Board colour (1 red, 2 purple, 3 green)", 1, 1, 3, "count")],
        build="""w=p['width']; d=p['depth']; t=p['height']; hs=p['heatsink_size']; hh=p['heatsink_height']
parts,z=devboard(w,d,t,[PCB_RED,PCB_PURPLE,PCB_GREEN][int(round(p['board_colour']))-1],8,12.7,p['pin_length'])
n=max(3,int(hs/1.8))
parts+=[blk(5,5,.9,0,0,z,CHIP,'driver IC'),paint(box(hs,hs,1.2,0,0,z+.9)+grid(Box(.9,hs,hh-1.2,align=AMIN),n,1,hs/n,1,0,0,z+2.1),ALUMINIUM,'heatsink'),
        paint(pcyl(3.5,1.6,-w*.32,0,z),WHITE,'current trim pot')]
return Compound(children=parts)""",
        sizes=[("A4988 (red clone)", {}), ("DRV8825 (purple)", dict(board_colour=2)), ("TMC2209 (approx.)", dict(board_colour=3, heatsink_size=13, heatsink_height=9))],
        mates="Plugs into a StepStick socket (2 × 8 female, 0.1 in pitch, rows 0.5 in apart) on a CNC shield or 3D-printer board"),
    "pca9685_board": dict(title="PCA9685 16-channel servo driver", category="Controller boards", color=PCB_BLUE, metallic=0, density=2000, multi=True,
        summary="I2C PWM board, 62.2 × 25.4 mm, 16 servo headers (4 groups of 3 × 4), V+ screw terminal, 4 × Ø2.5 holes",
        note="12-bit PWM at 24-1526 Hz on address 0x40; servo power from V+ (5-6 V), logic 3.3-5 V",
        params=[("width", "Board length", 62.2, 50, 70, "mm"), ("depth", "Board width", 25.4, 20, 30, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("mount_hole_diameter", "Mount hole", 2.5, 2, 3.2, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']
parts=[pcb(w,d,t,PCB_BLUE,corners(w,d,2.5),p['mount_hole_diameter'],1)]
gp=min(12.7,(w-12)/4)
for k in range(4):
    parts+=header(4,3,(k-1.5)*gp,d/2-4.8,t,below=t)
parts+=header(6,1,-w/2+1.5,-1,t,below=t,along_y=True)+header(6,1,w/2-1.5,-1,t,below=t,along_y=True)
parts+=terminal(2,0,-d/2+3.8,t)+[blk(9.7,4.4,1.2,w*.22,-d*.2,t,CHIP,'PCA9685'),led_smd(-w*.22,-d*.25,t,RED)]
return Compound(children=parts)""",
        sizes=[("Adafruit-style 16-channel", {})],
        mates="Servo plugs (3-pin, 0.1 in) onto the 16 output headers; chain boards on the 6-pin end headers; M2.5 standoffs on the corner holes"),
    "relay_module": dict(title="Relay module (1/2/4/8 channel)", category="Controller boards", color=PCB_BLUE, metallic=0, density=1900, multi=True,
        summary="Opto-isolated 5 V relay board with SRD-05VDC relays and 3-way screw terminals (COM/NO/NC), 1 channel by default",
        note="Contacts 10 A 250 VAC / 30 VDC; coil ~70 mA at 5 V; inputs usually active-low",
        params=[("channels", "Channels", 1, 1, 8, "count"), ("width", "Board length", 50, 30, 150, "mm"),
                ("depth", "Board width", 26, 15, 70, "mm"), ("height", "Board thickness", 1.6, 1, 2, "mm")],
        build="""n=int(round(p['channels'])); w=p['width']; d=p['depth']; t=p['height']; RB=(.10,.30,.85)
parts=[pcb(w,d,t,PCB_BLUE,corners(w,d,2.5),3,1)]
if n==1:
    parts+=[blk(19,15.5,15.3,w*.05,0,t,RB,'relay'),blk(6.5,4.6,3.5,-w*.26,0,t,CHIP,'optocoupler'),led_smd(-w*.36,d*.3,t,RED)]
    parts+=terminal(3,w/2-3.8,0,t,90)+ra_header(3,-w/2+1.27,0,t,-1)
else:
    px=(w-6)/n; ry=d/2-8.6-9.5
    xs=[-w/2+3+px*(k+.5) for k in range(n)]
    parts+=[many([box(15.5,19,15.3,x,ry,t) for x in xs],RB,'relays'),many([box(6.5,4.6,3.5,x,ry-13.7,t) for x in xs],CHIP,'optocouplers')]
    for x in xs:
        parts+=terminal(3,x,d/2-3.8,t,180)
    parts+=header(n+2,1,0,-d/2+2.2,t,below=t)
return Compound(children=parts)""",
        sizes=[("1 channel", {}), ("2 channel", dict(channels=2, width=50, depth=38)), ("4 channel", dict(channels=4, width=75, depth=55)),
               ("8 channel", dict(channels=8, width=138, depth=56))],
        mates="Load wires into the 5.08 mm screw terminals; signal header 0.1 in pitch (VCC, GND, IN1..n); M3 holes at the corners"),
})

# ------------------------------------------------------------------ sensors
_BRK = [("width", "Board length", 21, 12, 35, "mm"), ("depth", "Board width", 16, 8, 25, "mm"), ("height", "Board thickness", 1.6, .8, 1.8, "mm"),
        ("pins", "Header pins", 8, 3, 10, "count"), ("pin_length", "Pin length below (0 = no header)", 6, 0, 10, "mm")]


def _brk(**defaults):
    return [(n, l, defaults.get(n, d), lo, hi, u) for n, l, d, lo, hi, u in _BRK]


CATALOG.update({
    "ir_obstacle_sensor": dict(title="IR obstacle sensor (FC-51)", category="Sensors", color=PCB_BLUE, metallic=0, density=1500, multi=True,
        summary="Reflective IR proximity module, 31 × 14 mm, IR LED + photodiode at the front, LM393 comparator, 3-pin header, 3.3-5 V",
        note="Detects 2-30 cm (set with the trim pot); digital low when an obstacle is seen; sensors look along +X",
        params=[("width", "Board length", 31, 25, 40, "mm"), ("depth", "Board width", 14, 12, 20, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']
parts=cmp_module(w,d,t,PCB_BLUE,True,3)
parts+=[paint(xcyl(5,7,w/2+1,-2.8,t+2.6),(.90,.92,.95),'IR LED'),paint(xcyl(5,7,w/2+1,2.8,t+2.6),BLACK,'photodiode')]
return Compound(children=parts)""",
        sizes=[("FC-51", {})],
        mates="3-pin header (0.1 in, right angle) takes a Dupont lead; the Ø3 mounting hole / board edge clamps in a printed bracket facing the obstacle"),
    "hall_sensor_module": dict(title="Hall effect sensor module", category="Sensors", color=PCB_BLACK, metallic=0, density=1500, multi=True,
        summary="KY-003 digital Hall switch (A3144), 18.5 × 15 mm, 3-pin header, 5 V; wider boards add an LM393 and trim pot (KY-024)",
        note="Switches when a magnet's field passes ~10-30 mT at the sensor face; use for wheel/shaft counting or end stops",
        params=[("width", "Board length", 18.5, 15, 40, "mm"), ("depth", "Board width", 15, 12, 20, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; full=w>=25
parts=cmp_module(w,d,t,PCB_BLACK,full,4 if full else 3)
x=w/2-2.5
parts+=[paint(pcyl(4.8,3.8,x,0,t+3)&box(4.8,3.6,3.8,x,-.6,t+3),BLACK,'hall sensor'),many([box(.4,.4,3,x+k*1.27,0,t) for k in (-1,0,1)],SILVER,'leads')]
return Compound(children=parts)""",
        sizes=[("KY-003 (digital)", {}), ("KY-024 (linear + comparator)", dict(width=32, depth=14))],
        mates="Header pins (0.1 in) take Dupont leads; place the sensor face within a few mm of the magnet's path"),
    "photoresistor_module": dict(title="Photoresistor (LDR) module", category="Sensors", color=PCB_BLUE, metallic=0, density=1500, multi=True,
        summary="Light sensor: 5 mm CdS photoresistor with LM393 comparator and trim pot, 32 × 14 mm, 4-pin header (VCC GND DO AO)",
        params=[("width", "Board length", 32, 15, 40, "mm"), ("depth", "Board width", 14, 12, 20, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; full=w>=25
parts=cmp_module(w,d,t,PCB_BLUE,full,4 if full else 3)
x=w/2-3.5
parts+=[paint(pcyl(5,2,x,0,t+3),(.90,.58,.30),'LDR'),paint(box(3.4,.5,.05,x,0,t+5),(.70,.20,.10),'CdS track'),
        many([box(.5,.5,3,x,sy*1.7,t) for sy in (-1,1)],SILVER,'leads')]
return Compound(children=parts)""",
        sizes=[("LM393 LDR module", {}), ("KY-018 (bare LDR)", dict(width=18.5, depth=15))],
        mates="Header pins (0.1 in) take Dupont leads; the LDR head faces the light (up)"),
    "mpu6050_imu": dict(title="IMU breakout (MPU-6050 GY-521)", category="Sensors", color=PCB_BLUE, metallic=0, density=2500, multi=True,
        summary="6-axis accelerometer + gyro breakout, GY-521: 21 × 16 mm, 8-pin header, 2 × Ø3 holes, I2C at 3.3-5 V",
        note="±2-16 g, ±250-2000 °/s; I2C address 0x68. Mount it rigidly; axes are printed on the board (X along the board length)",
        params=_brk() + [("mount_hole_diameter", "Mount holes (0 = none)", 3, 0, 3.5, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; hd=p['mount_hole_diameter']
parts,z=breakout(w,d,t,PCB_BLUE,p['pins'],p['pin_length'],[(sx*(w/2-2.5),d/2-2.5) for sx in (-1,1)],hd)
parts+=[blk(4,4,.9,0,d*.05,z,CHIP,'IMU'),blk(3,1.6,1.1,w*.25,-d*.1,z,CHIP,'regulator'),led_smd(-w*.25,-d*.05,z,RED)]
return Compound(children=parts)""",
        sizes=[("GY-521 (MPU-6050)", {}), ("GY-271 (HMC5883L / QMC5883L)", dict(width=18, depth=14, pins=5)),
               ("GY-BMP280 (approx.)", dict(width=15.5, depth=11.5, pins=6, mount_hole_diameter=0))],
        mates="Header pins at 0.1 in pitch for a breadboard or female socket; M3 screws/standoffs through the two holes"),
    "vl53l0x_tof": dict(title="Time-of-flight distance sensor (VL53L0X)", category="Sensors", color=PCB_PURPLE, metallic=0, density=2500, multi=True,
        summary="Laser ranging breakout, GY-530: 25 × 10.7 mm, 6-pin header, 2 holes, I2C, up to ~2 m",
        note="940 nm VCSEL, 25° field of view, range 30-2000 mm; the sensor looks up (+Z)",
        params=_brk(width=25, depth=10.7, pins=6) + [("mount_hole_diameter", "Mount holes (0 = none)", 2.2, 0, 3, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']
parts,z=breakout(w,d,t,PCB_PURPLE,p['pins'],p['pin_length'],[(sx*(w/2-2.3),d*.15) for sx in (-1,1)],p['mount_hole_diameter'])
parts+=[blk(4.4,2.4,1,0,d*.2,z,CHIP,'VL53L0X'),many([pcyl(.8,.05,sx*1,d*.2,z+1) for sx in (-1,1)],(.20,.25,.40),'windows'),
        blk(3,1.6,1.1,-w*.25,d*.2,z,CHIP,'regulator')]
return Compound(children=parts)""",
        sizes=[("GY-530 (VL53L0X)", {}), ("Pololu VL53L0X carrier (approx.)", dict(width=17.8, depth=12.7, pins=7)),
               ("VL53L1X breakout (approx.)", dict(width=25, depth=13, pins=6))],
        mates="Header pins at 0.1 in pitch; M2 screws through the holes; keep the window clear (no cover glass closer than the datasheet allows)"),
    "limit_switch": dict(title="Microswitch / limit switch", category="Sensors", color=BLACK, metallic=0, density=1600, multi=True,
        summary="Miniature snap-action switch with hinge lever (KW12 / SS-5GL), 19.8 × 10.2 × 6.4 mm, M2 holes 9.5 mm apart",
        note="Lever on +Y, terminals (COM/NO/NC) on -Y; actuating force ~0.5-1.5 N; rated 3-5 A at 125/250 VAC",
        params=[("width", "Body length", 19.8, 10, 35, "mm"), ("depth", "Body width", 10.2, 5, 20, "mm"), ("height", "Body thickness", 6.4, 4, 12, "mm"),
                ("lever_length", "Lever length (0 = plunger only)", 16, 0, 40, "mm"), ("roller", "Roller on lever (0/1)", 0, 0, 1, "count"),
                ("hole_spacing", "Mount hole spacing", 9.5, 5, 25, "mm"), ("hole_diameter", "Mount hole", 2.35, 1.2, 3.5, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']; L=p['lever_length']; hs=p['hole_spacing']/2
parts=[paint(drill(box(w,d,h),[(-hs,-d*.12),(hs,-d*.12)],p['hole_diameter']),BLACK,'body'),
       blk(w*.12,1.2,h*.45,-w*.05,d/2+.6,h*.28,RED,'plunger'),
       many([box(.6,3.5,h*.45,x,-d/2-1.75,h*.28) for x in (-w*.36,0,w*.36)],SILVER,'terminals')]
if L>0:
    hx=-w/2+2; hy=d/2+1.4; a=8*pi/180
    parts.append(paint(Pos(hx,hy,h*.22)*Rot(0,0,8)*box(L,.4,h*.55,L/2,0,0),STEEL,'lever'))
    if p['roller']>.5:
        parts.append(paint(pcyl(4.8,h*.5,hx+L*cos(a)-2.4,hy+L*sin(a)+2.6,h*.25),WHITE,'roller'))
return Compound(children=parts)""",
        sizes=[("Miniature, hinge lever (KW12)", {}), ("Miniature, roller lever", dict(roller=1)), ("Miniature, pin plunger", dict(lever_length=0)),
               ("V-156 standard, lever (approx.)", dict(width=27.8, depth=15.9, height=10.3, lever_length=28, hole_spacing=22.2, hole_diameter=3.1)),
               ("D2F subminiature", dict(width=12.8, depth=6.5, height=5.8, lever_length=0, hole_spacing=6.5, hole_diameter=1.6))],
        mates="Two screws (M2 for miniature, M3 for V-type) on the hole spacing; place the lever where the moving part strikes it at end of travel"),
    "pir_sensor": dict(title="PIR motion sensor (HC-SR501)", category="Sensors", color=WHITE, metallic=0, density=1100, multi=True,
        summary="Passive infrared motion detector, 32.3 × 24.3 mm board with a 23 mm Fresnel dome, 3-pin header, 5-20 V",
        note="Detects people up to ~7 m in a ~110° cone; output high for 3 s-5 min (trim pots set delay and sensitivity)",
        params=[("width", "Board length", 32.3, 20, 40, "mm"), ("depth", "Board width", 24.3, 18, 30, "mm"), ("height", "Board thickness", 1.2, 1, 1.6, "mm"),
                ("dome_diameter", "Lens dome diameter", 23, 10, 30, "mm"), ("pin_length", "Pin length below (0 = no header)", 6, 0, 10, "mm"),
                ("mount_hole_diameter", "Mount holes", 2, 1.5, 3, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; dd=p['dome_diameter']; pl=p['pin_length']; z0=pl+2.5 if pl>0 else 4.5
parts=[pcb(w,d,t,PCB_GREEN,[(sx*(w/2-2),0) for sx in (-1,1)],p['mount_hole_diameter'],.6,z0)]
parts+=[many([box(6,6,4,sx*w*.28,d*.2,z0-4) for sx in (-1,1)],ORANGE,'trim pots'),blk(9.9,4,1.5,0,d*.2,z0-1.5,CHIP,'BISS0001')]
if pl>0:
    parts+=header(3,1,0,-d/2+3,pl,above=t+1,below=pl)
zt=z0+t
dome=(Pos(0,0,zt+3)*Sphere(dd/2))&box(dd,dd,dd/2,0,0,zt+3)
parts.append(paint(box(dd,dd,3,0,0,zt)+dome,WHITE,'Fresnel lens'))
return Compound(children=parts)""",
        sizes=[("HC-SR501", {})],
        mates="Board screws on 2 holes 28 mm apart; the dome passes through a 23 mm hole in a panel; header 0.1 in (VCC, OUT, GND)"),
    "rotary_encoder_module": dict(title="Rotary encoder module (KY-040)", category="Sensors", color=PCB_BLACK, metallic=.1, density=2200, multi=True,
        summary="EC11 incremental encoder with push switch on a 26 × 19 mm board, 20 detents/rev, M7 bushing, 6 mm D-shaft",
        note="Quadrature A/B plus a push button; 20 pulses per turn. Shaft axis is the part origin",
        params=[("width", "Board length", 26, 20, 35, "mm"), ("depth", "Board width", 19, 15, 25, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("diameter", "Bushing diameter (M)", 7, 5, 10, "mm"), ("bushing_length", "Bushing length", 5, 3, 10, "mm"),
                ("shaft_diameter", "Shaft diameter", 6, 3, 6.35, "mm"), ("shaft_length", "Shaft length above bushing", 13, 5, 30, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; bx=-w*.12; bl=p['bushing_length']
parts=[paint(rbox(w,d,t,.6,bx),PCB_BLACK,'board')]+ra_header(5,bx-w/2+1.27,0,t,-1)
parts+=[blk(12.4,13.2,2.5,0,0,t,BLACK,'encoder base'),blk(12.4,13.2,4,0,0,t+2.5,SILVER,'encoder frame'),
        paint(pcyl(p['diameter'],bl,z=t+6.5),SILVER,'bushing'),paint(dshaft(p['shaft_diameter'],p['shaft_length'],t+6.5+bl,.25),SILVER,'shaft')]
return Compound(children=parts)""",
        sizes=[("KY-040 (20 mm shaft)", {}), ("EC11, 25 mm shaft", dict(shaft_length=18)), ("EC11, 15 mm shaft", dict(shaft_length=8))],
        mates="6 mm D-shaft takes a same-bore knob; M7 bushing passes a 7 mm panel hole and is held by its nut; header 0.1 in (CLK DT SW + GND)"),
    "load_cell_bar": dict(title="Bar load cell (TAL220)", category="Sensors", color=ALUMINIUM, metallic=.25, density=2700, multi=True,
        summary="Aluminium strain-gauge beam, 80 × 12.7 × 12.7 mm (1-20 kg ratings), M4 holes in pairs 15 mm apart at each end",
        note="Full bridge, ~1 mV/V at rated load; mount one end fixed and load the other (cantilever) through spacers; read with an HX711",
        params=[("width", "Length", 80, 30, 200, "mm"), ("depth", "Width", 12.7, 5, 40, "mm"), ("height", "Height", 12.7, 5, 40, "mm"),
                ("hole_diameter", "Hole size (M)", 4, 2, 10, "mm"), ("hole_spacing", "Hole pair spacing", 15, 4, 40, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']; s=p['hole_spacing']; e=5
bar=drill(box(w,d,h),[(sx*(w/2-e),0) for sx in (-1,1)]+[(sx*(w/2-e-s),0) for sx in (-1,1)],p['hole_diameter'])
r=h*.28; c=w*.075
bar=bar-[ycyl(2*r,d+1,-c,0,h/2),ycyl(2*r,d+1,c,0,h/2),box(2*c,d+1,r*.6,0,0,h/2-r*.3)]
wires=[paint(xcyl(1,15,-w/2-7.5,(k-1.5)*1.1,h*.8),rgb,'wire') for k,rgb in enumerate((RED,BLACK,WHITE,GREEN))]
return Compound(children=[paint(bar,ALUMINIUM,'beam'),blk(w*.22,d*.8,.6,0,0,h,WHITE,'potted strain gauges')]+wires)""",
        sizes=[("TAL220 (1-20 kg)", {}), ("TAL221 mini (100-780 g, approx.)", dict(width=47, depth=6.35, height=6.35, hole_diameter=3, hole_spacing=8)),
               ("50 kg bar (approx.)", dict(width=130, depth=22, height=30, hole_diameter=8, hole_spacing=20))],
        mates="Bolt one end to the base and the other to the load platform through spacers so the middle can flex; thread size and hole spacing as listed"),
    "hx711_board": dict(title="HX711 load-cell amplifier", category="Sensors", color=PCB_GREEN, metallic=0, density=2000, multi=True,
        summary="24-bit bridge ADC module, 34 × 21 mm, 6-pin load-cell header (E+ E- A- A+ B- B+) and 4-pin logic header, 2.6-5.5 V",
        note="10 or 80 samples/s; gain 128 on channel A; two-wire clock/data interface",
        params=[("width", "Board length", 34, 15, 40, "mm"), ("depth", "Board width", 21, 12, 30, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("pin_length", "Pin length below (0 = no headers)", 6, 0, 10, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; pl=p['pin_length']; z0=pl+2.5 if pl>0 else 0
parts=[pcb(w,d,t,PCB_RED if w<28 else PCB_GREEN,(),0,.6,z0)]
if pl>0:
    parts+=header(6,1,-w/2+1.4,0,pl,above=t+1,below=pl,along_y=True)+header(4,1,w/2-1.4,0,pl,above=t+1,below=pl,along_y=True)
z=z0+t
parts+=[blk(10,4,1.5,0,0,z,CHIP,'HX711'),many([box(2,1.25,.6,x,y,z) for x,y in ((-w*.2,d*.3),(w*.2,d*.3),(0,-d*.3))],CERAMIC,'capacitors')]
return Compound(children=parts)""",
        sizes=[("Green HX711 module", {}), ("SparkFun HX711 (approx.)", dict(width=24, depth=16))],
        mates="Load-cell wires solder or plug to the 6-pin end (0.1 in); logic header (GND DT SCK VCC) takes Dupont leads"),
    "camera_module": dict(title="Camera module (Pi Camera / OV2640)", category="Sensors", color=PCB_GREEN, metallic=0, density=2500, multi=True,
        summary="Raspberry Pi Camera v2 (IMX219, 8 MP): 25 × 23.86 mm board, 4 × Ø2.2 holes (21 × 12.5 mm), lens up, 15-pin FFC on the back",
        note="Field of view: v2 62° × 49°, v3 66° × 41°, OV2640 ~ 60-70° (M12 lenses vary). The lens looks up (+Z)",
        params=[("width", "Board length", 25, 20, 40, "mm"), ("depth", "Board width", 23.86, 20, 40, "mm"), ("height", "Board thickness", 1, .8, 1.6, "mm"),
                ("lens_size", "Lens housing size", 8.5, 5, 16, "mm"), ("lens_height", "Lens height above board", 5, 3, 16, "mm"),
                ("mount_hole_diameter", "Mount holes", 2.2, 1.5, 3, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; ls=p['lens_size']; lh=p['lens_height']; cy=d/2-d*.396; z0=2.5
holes=[(sx*(w/2-2),y) for sx in (-1,1) for y in (d/2-2,d/2-14.5)]
parts=[pcb(w,d,t,PCB_GREEN,holes,p['mount_hole_diameter'],1,z0),blk(w*.8,5.5,2.5,0,-d/2+2.75,0,BLACK,'FFC connector')]
z=z0+t
parts+=[blk(ls,ls,lh*.55,0,cy,z,BLACK,'lens holder'),paint(pcyl(ls*.7,lh*.45,0,cy,z+lh*.55),BLACK,'lens barrel'),
        paint(pcyl(ls*.35,.1,0,cy,z+lh),(.15,.20,.35),'lens glass'),blk(ls*.6,4,.3,0,cy-ls/2-2,z,(.85,.55,.15),'sensor flex')]
return Compound(children=parts)""",
        sizes=[("Pi Camera v2", {}), ("Pi Camera v1.3", dict(depth=24, lens_size=8, lens_height=5.4)),
               ("Pi Camera v3 (approx.)", dict(depth=24, lens_height=8.5)),
               ("Arducam OV2640 Mini (approx.)", dict(width=34, depth=24, lens_size=14, lens_height=15))],
        mates="M2 screws on the 21 × 12.5 mm hole pattern; 15-way 1 mm FFC to the Pi CSI port; the lens barrel passes a hole of the housing size"),
    "dht_sensor": dict(title="Temperature-humidity sensor (DHT22 / DHT11)", category="Sensors", color=WHITE, metallic=0, density=1300, multi=True,
        summary="DHT22 / AM2302: 15.1 × 7.7 × 25.1 mm white grille housing standing on 4 pins (0.1 in), 3.3-5.5 V single-wire",
        note="DHT22: -40-80 °C ±0.5 °C, 0-100 % RH ±2 %, 0.5 Hz; DHT11 (blue): 0-50 °C ±2 °C, 20-90 % RH, 1 Hz. Grille faces -Y",
        params=[("width", "Body width", 15.1, 10, 20, "mm"), ("depth", "Body thickness", 7.7, 4, 10, "mm"), ("height", "Body height", 25.1, 10, 30, "mm"),
                ("pin_length", "Pin length", 6, 0, 15, "mm")],
        build="""w=p['width']; dd=p['depth']; h=p['height']; pl=p['pin_length']
body=box(w,dd,h,0,0,pl)-[box(w*.15,2,h*.08,(i-1.5)*w*.21,-dd/2,pl+h*.3+j*h*.13) for i in range(4) for j in range(5)]
parts=[paint(body,(.15,.45,.85) if dd<6.5 else WHITE,'housing')]
if pl>0:
    parts.append(many([box(.6,.3,pl+1,(i-1.5)*2.54,0,0) for i in range(4)],SILVER,'pins'))
return Compound(children=parts)""",
        sizes=[("DHT22 / AM2302", {}), ("DHT11", dict(width=12, depth=5.5, height=15.5))],
        mates="4 pins at 0.1 in pitch into a breadboard or socket (pin 3 unused); needs free air flow through the grille"),
    "line_follower_array": dict(title="Line-follower sensor array (TCRT5000)", category="Sensors", color=PCB_BLUE, metallic=0, density=1400, multi=True,
        summary="5-channel reflective IR array, 90 × 20 mm, TCRT5000 pairs on 16 mm pitch, header with VCC/GND/OUT1-5",
        note="Sensors face up in the library; flip the part so they look at the floor 1-10 mm above the line",
        params=[("channels", "Channels", 5, 1, 8, "count"), ("width", "Board length", 90, 20, 120, "mm"), ("depth", "Board width", 20, 10, 30, "mm"),
                ("height", "Board thickness", 1.6, 1, 1.8, "mm"), ("sensor_pitch", "Sensor pitch", 16, 5, 25, "mm"),
                ("sensor_size", "Sensor length", 10.2, 3, 11, "mm")],
        build="""n=int(round(p['channels'])); w=p['width']; d=p['depth']; t=p['height']; s=p['sensor_size']; pit=p['sensor_pitch']
holes=[(sx*(w/2-3),0) for sx in (-1,1)] if w/2-4.5>n*pit/2 else ()
parts=[pcb(w,d,t,PCB_BLUE,holes,3,1)]
xs=[(k-(n-1)/2)*pit for k in range(n)]
parts+=[many([box(s/2,s*.57,s*.69,x-s/4,-d*.15,t) for x in xs],(.15,.25,.60),'IR emitters'),
        many([box(s/2,s*.57,s*.69,x+s/4,-d*.15,t) for x in xs],BLACK,'phototransistors'),
        many([box(1.6,.8,.6,x,d*.12,t) for x in xs],RED,'indicator LEDs')]
parts+=header(n+2,1,0,d/2-1.6,t,below=t)
return Compound(children=parts)""",
        sizes=[("5-channel TCRT5000", {}), ("3-channel TCRT5000", dict(channels=3, width=55)),
               ("Single TCRT5000 module (approx.)", dict(channels=1, width=32, depth=14)),
               ("QTR-8RC style, 8 × QRE1113 (approx.)", dict(channels=8, width=75, depth=12.7, sensor_pitch=9.525, sensor_size=3.6))],
        mates="M3 holes or standoffs hold it under the chassis at the sensor's working height; header 0.1 in"),
    "soil_moisture_probe": dict(title="Soil moisture probe", category="Sensors", color=PCB_BLUE, metallic=0, density=1850, multi=True,
        summary="Resistive fork probe (YL-69), 20 × 60 mm with two gold-plated prongs and a 2-pin header; capacitive v1.2 blade as a preset",
        note="Resistive probes corrode with DC; the capacitive blade (3.3-5.5 V analogue out) lasts longer",
        params=[("prongs", "Prongs (1 = capacitive blade, 2 = fork)", 2, 1, 2, "count"), ("width", "Width", 20, 10, 40, "mm"),
                ("length", "Length", 60, 30, 120, "mm"), ("height", "Board thickness", 1.6, .8, 2, "mm")],
        build="""n=int(round(p['prongs'])); w=p['width']; L=p['length']; t=p['height']; head=min(L*.25,20)
yt=L/2-head; yb=-L/2
def prong(x,pw):
    return Polygon((x-pw/2,yt+1),(x+pw/2,yt+1),(x+pw/2,yb+pw*.8),(x,yb),(x-pw/2,yb+pw*.8),align=None)
sk=Pos(0,L/2-head/2)*Rectangle(w,head)
if n==2:
    pw=w*.28; xs=(-(w/2-pw/2),w/2-pw/2)
    sk=sk+prong(xs[0],pw)+prong(xs[1],pw)
else:
    sk=sk+prong(0,w)
parts=[paint(extrude(sk,t,dir=(0,0,1)),PCB_BLUE if n==2 else PCB_BLACK,'probe')]
if n==2:
    parts.append(many([box(pw*.45,yt-yb-pw*1.2,.05,x,(yt+yb+pw)/2,t) for x in xs],GOLD,'electrodes'))
    parts+=header(2,1,0,L/2-head/2,t,below=t)
else:
    parts+=[blk(5,4,1.5,0,L/2-head*.55,t,CHIP,'timer IC'),blk(6,4.5,5.8,0,L/2-2.6,t,NATURAL,'3-pin connector')]
return Compound(children=parts)""",
        sizes=[("Resistive fork (YL-69)", {}), ("Capacitive v1.2", dict(prongs=1, width=23, length=98))],
        mates="Push the prongs into the soil up to the head; header / 3-pin JST-PH connector takes the sensor lead"),
    "gps_module": dict(title="GPS module with patch antenna", category="Sensors", color=PCB_BLUE, metallic=0, density=1800, multi=True,
        summary="u-blox NEO-6M board (GY-NEO6MV2 class, 36 × 26 mm) with a 25 × 25 mm ceramic patch on top, 4-pin UART header",
        note="9600 baud NMEA by default, ~2.5 m CEP, 1-5 Hz; the patch must face the sky (+Z)",
        params=[("width", "Board length", 36, 20, 45, "mm"), ("depth", "Board width", 26, 18, 40, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("patch_size", "Patch antenna size", 25, 12, 35, "mm"), ("pin_length", "Pin length below (0 = no header)", 6, 0, 10, "mm"),
                ("mount_hole_diameter", "Mount holes (0 = none)", 3, 0, 3.5, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; ps=p['patch_size']; pl=p['pin_length']; z0=pl+2.5 if pl>0 else 2.6
parts=[pcb(w,d,t,PCB_BLUE,[(-(w/2-2.5),d/2-2.5),(w/2-2.5,-(d/2-2.5))],p['mount_hole_diameter'],1,z0)]
parts+=[blk(16,12.2,2.4,w*.1,0,z0-2.4,SILVER,'GPS module'),paint(pcyl(4.8,1.4,-w*.25,d*.2,z0-1.4),SILVER,'backup cell')]
if pl>0:
    parts+=header(4,1,-w/2+1.5,0,pl,above=t+1,below=pl,along_y=True)
z=z0+t; px=w*.06
parts+=[blk(ps,ps,4,px,0,z,CERAMIC,'patch antenna'),blk(ps*.72,ps*.72,.1,px,0,z+4,SILVER,'patch electrode'),
        paint(pcyl(1.2,.3,px+ps*.12,0,z+4.1),SILVER,'feed pin')]
return Compound(children=parts)""",
        sizes=[("GY-NEO6MV2 (approx.)", {}), ("BN-220 style (approx.)", dict(width=22, depth=20, patch_size=18, mount_hole_diameter=0)),
               ("NEO-M8N 40 mm board (approx.)", dict(width=40, depth=40, patch_size=25))],
        mates="UART header 0.1 in (VCC RX TX GND); M3 holes or a 3M pad; keep metal and carbon away from the patch"),
})

# ------------------------------------------------------------------ switches & controls
CATALOG.update({
    "toggle_switch": dict(title="Toggle switch (panel)", category="Switches & controls", color=SILVER, metallic=.35, density=3000, multi=True,
        summary="MTS-102 miniature SPDT toggle, 12.7 × 7.9 mm body, M6 bushing 9 mm long, 3 solder lugs, 6 A 125 VAC",
        note="Panel hole = bushing diameter (6.2 mm for M6); lever throws ±12° along X",
        params=[("diameter", "Bushing diameter (M)", 6, 4, 15, "mm"), ("bushing_length", "Bushing length", 9, 4, 15, "mm"),
                ("width", "Body length", 12.7, 6, 35, "mm"), ("depth", "Body width", 7.9, 6, 30, "mm"), ("height", "Body height", 10, 6, 30, "mm"),
                ("lever_length", "Lever length", 11, 5, 25, "mm"), ("lug_rows", "Lug rows (1 SPDT, 2 DPDT)", 1, 1, 2, "count")],
        build="""D=p['diameter']; bl=p['bushing_length']; w=p['width']; dp=p['depth']; h=p['height']; L=p['lever_length']; lz=5
ys=[0] if p['lug_rows']<1.5 else [-dp*.25,dp*.25]
top=lz+h+1.2
return Compound(children=[many([box(.8,2.5,lz+1,x,y,0) for x in (-w*.3,0,w*.3) for y in ys],SILVER,'solder lugs'),
    paint(box(w,dp,h,0,0,lz),BLACK,'body'),paint(box(w,dp,1.2,0,0,lz+h),SILVER,'frame'),paint(pcyl(D,bl,z=top),SILVER,'bushing'),
    paint(hexagon(D*1.45,2,top+bl*.35),SILVER,'panel nut'),paint(Pos(0,0,top+bl)*Rot(0,12,0)*Cone(D*.28,D*.2,L,align=AMIN),SILVER,'lever')])""",
        sizes=[("MTS-102 / 103 (SPDT, M6)", {}), ("MTS-202 / 203 (DPDT, M6)", dict(depth=12.7, lug_rows=2)),
               ("Sub-miniature (M5, approx.)", dict(diameter=5, bushing_length=6, width=8, depth=7, height=9, lever_length=8)),
               ("KN3 large (M12, approx.)", dict(diameter=12, bushing_length=10, width=26, depth=17, height=22, lever_length=22))],
        mates="Bushing (diameter) fits a panel hole of that size and is clamped by the hex nut; solder lugs or 4.8 mm tabs below"),
    "rocker_switch": dict(title="Rocker switch (snap-in)", category="Switches & controls", color=BLACK, metallic=0, density=800, multi=True,
        summary="KCD1 snap-in rocker, 21 × 15 mm bezel for a 19 × 12.9 mm panel cut-out, 2 tabs, 6 A 250 VAC",
        params=[("width", "Bezel length", 21, 10, 40, "mm"), ("depth", "Bezel width", 15, 8, 35, "mm"), ("height", "Body depth below panel", 13.5, 6, 30, "mm"),
                ("tabs", "Terminals", 2, 2, 6, "count")],
        build="""w=p['width']; d=p['depth']; h=p['height']; n=int(round(p['tabs'])); tl=6
cols=n if n<=3 else n//2; rows=1 if n<=3 else 2
bezel=rbox(w,d,2.5,1,0,0,tl+h)-box(w*.84,d*.78,3,0,0,tl+h-.2)
rocker=Pos(0,0,tl+h+1.6)*Rot(0,7,0)*box(w*.8,d*.72,2.6,0,0,-1.3)
return Compound(children=[many(grid(Box(.8,2.8,tl+1,align=AMIN),cols,rows,w*.25,d*.35),SILVER,'terminals'),
    paint(box(w-2,d-2.1,h,0,0,tl),BLACK,'body'),paint(bezel,BLACK,'bezel'),paint(rocker,RED if w>=28 else BLACK,'rocker'),
    blk(.6,d*.25,.1,-w*.2,0,tl+h+3.3,WHITE,'on mark')])""",
        sizes=[("KCD1 (2 pin)", {}), ("KCD1 (3 pin)", dict(tabs=3)), ("KCD11 mini (approx.)", dict(width=15, depth=10, height=10)),
               ("KCD3 illuminated (approx.)", dict(width=31, depth=25, height=22, tabs=4)), ("KCD4 DPDT (approx.)", dict(width=31, depth=25, height=22, tabs=6))],
        mates="Snaps into a rectangular panel cut-out about 2 mm smaller than the bezel each way (KCD1: 19 × 12.9 mm); 4.8 mm or solder tabs below"),
    "slide_switch": dict(title="Slide switch (PCB)", category="Switches & controls", color=SILVER, metallic=.3, density=2500, multi=True,
        summary="SS12D00 SPDT slide switch, 8.6 × 3.6 × 3.5 mm, 4 mm actuator, 3 pins on 2.54 mm",
        params=[("width", "Body length", 8.6, 4, 25, "mm"), ("depth", "Body width", 3.6, 2, 10, "mm"), ("height", "Body height", 3.5, 1.2, 10, "mm"),
                ("actuator_height", "Actuator height", 4, 1, 8, "mm"), ("pins", "Pins", 3, 3, 6, "count"), ("pitch", "Pin pitch", 2.54, 1.5, 5, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']; ah=p['actuator_height']; n=int(round(p['pins'])); pl=3.5
shell=box(w,d,h,0,0,pl)-box(w*.5,d*.45,1,0,0,pl+h-.6)
return Compound(children=[paint(shell,SILVER,'shell'),paint(box(w*.2,d*.4,ah+.6,w*.12,0,pl+h-.6),BLACK,'actuator'),
    many(grid(Box(.5,.3,pl+.5,align=AMIN),n,1,p['pitch'],1),SILVER,'pins'),many([box(.6,.3,pl+.5,sx*(w/2-.3),0,0) for sx in (-1,1)],SILVER,'mount legs')])""",
        sizes=[("SS12D00 (SPDT)", {}), ("SS12F15 (approx.)", dict(width=12, depth=6, height=6, actuator_height=5)),
               ("DPDT 6-pin (approx.)", dict(width=12, depth=4.4, height=4.5, pins=6, pitch=2)),
               ("MSK-12C02 SMD mini (approx.)", dict(width=6.7, depth=2.6, height=1.4, actuator_height=1.5, pitch=1.5))],
        mates="Pins at the listed pitch into PCB holes or a breadboard; the actuator pokes through a slot of its travel"),
    "arcade_button": dict(title="Arcade push button", category="Switches & controls", color=RED, metallic=0, density=700, multi=True,
        summary="Snap-in arcade button for a 30 mm panel hole (33 mm bezel, 24 mm plunger) with microswitch, Sanwa OBSF-30 style",
        params=[("diameter", "Body / panel hole diameter", 30, 12, 100, "mm"), ("bezel_diameter", "Bezel diameter", 33, 15, 120, "mm"),
                ("cap_diameter", "Plunger diameter", 24, 8, 100, "mm"), ("height", "Depth below panel", 33, 10, 60, "mm"),
                ("cap_height", "Plunger above bezel", 3.5, 1, 25, "mm")],
        build="""D=p['diameter']; bz=p['bezel_diameter']; cd=p['cap_diameter']; h=p['height']; ch=p['cap_height']
ms=min(20,D*.66); mh=min(11,h*.35)
cap=pcyl(cd,3+ch,z=h)
cap=fillet(cap.edges().sort_by(Axis.Z)[-1:],min(cd*.12,ch*.8,4))
return Compound(children=[blk(ms,ms*.45,mh,0,0,0,BLACK,'microswitch'),paint(pcyl(D,h-mh,z=mh),RED,'body'),
    paint(tube(bz,cd+1,3,h),RED,'bezel'),paint(cap,RED,'plunger')])""",
        sizes=[("24 mm (OBSF-24 style)", dict(diameter=24, bezel_diameter=27, cap_diameter=18, height=30, cap_height=3)),
               ("28 mm screw-in (approx.)", dict(diameter=28, bezel_diameter=34, cap_diameter=22, height=35, cap_height=4)), ("30 mm (OBSF-30 style)", {}),
               ("60 mm dome (approx.)", dict(diameter=44, bezel_diameter=60, cap_diameter=52, height=40, cap_height=12)),
               ("100 mm dome (approx.)", dict(diameter=76, bezel_diameter=100, cap_diameter=90, height=45, cap_height=20))],
        mates="Body (diameter) snaps or screws into a panel hole of that size (panel ≤ 3-4 mm); 4.8 mm microswitch tabs below"),
    "panel_potentiometer": dict(title="Panel potentiometer with knob", category="Switches & controls", color=BLACK, metallic=.2, density=1700, multi=True,
        summary="16 mm rotary pot (Alpha RV16), M7 bushing, 6 mm shaft 15 mm long, 300° travel, with a 20 mm knob",
        note="Linear (B) or log (A) taper, 1 k-1 M; turn knob=0 to expose the shaft for another knob",
        params=[("body_diameter", "Body diameter", 16, 8, 30, "mm"), ("body_height", "Body depth", 7, 3, 25, "mm"),
                ("diameter", "Bushing diameter (M)", 7, 5, 12, "mm"), ("bushing_length", "Bushing length", 7, 3, 12, "mm"),
                ("shaft_diameter", "Shaft diameter", 6, 3, 6.35, "mm"), ("shaft_length", "Shaft length above bushing", 15, 5, 30, "mm"),
                ("knob", "Knob fitted (0/1)", 1, 0, 1, "count"), ("knob_diameter", "Knob diameter", 20, 8, 40, "mm")],
        build="""bd=p['body_diameter']; bh=p['body_height']; D=p['diameter']; bl=p['bushing_length']; sd=p['shaft_diameter']; sl=p['shaft_length']; lz=4
top=lz+bh+bl
shaft=pcyl(sd,sl,z=top)-box(sd+1,.8,min(5,sl*.4),0,0,top+sl-min(5,sl*.4))
parts=[many([box(1.2,.4,lz+1,x,-bd/2+1.5,0) for x in (-bd*.28,0,bd*.28)],SILVER,'solder lugs'),paint(pcyl(bd,bh*.4,z=lz),BLACK,'base'),
       paint(pcyl(bd,bh*.6,z=lz+bh*.4),SILVER,'cover'),paint(pcyl(D,bl,z=lz+bh),SILVER,'bushing'),paint(hexagon(D*1.45,2,lz+bh+bl*.3),SILVER,'panel nut'),
       paint(shaft,ALUMINIUM,'shaft')]
if p['knob']>.5:
    kd=p['knob_diameter']; kh=max(sl+1,kd*.55)
    parts+=[paint(pcyl(kd,kh,z=top+1),BLACK,'knob'),paint(pcyl(kd*.7,.6,z=top+1+kh),SILVER,'knob cap'),blk(.8,kd*.3,.1,0,kd*.2,top+1.6+kh,WHITE,'pointer')]
return Compound(children=parts)""",
        sizes=[("16 mm (RV16), M7, knob", {}), ("16 mm, no knob", dict(knob=0)),
               ("9 mm (RK09, approx.)", dict(body_diameter=10, body_height=6.5, bushing_length=5, shaft_length=10, knob_diameter=15)),
               ("24 mm (RV24, approx.)", dict(body_diameter=24, body_height=10, diameter=9.5, bushing_length=9.5, shaft_diameter=6.35, shaft_length=22, knob_diameter=25)),
               ("22 mm multi-turn 3590S (approx.)", dict(body_diameter=22.2, body_height=20, diameter=9.5, bushing_length=9.5, shaft_diameter=6.35, shaft_length=22, knob=0))],
        mates="Bushing (diameter) passes a panel hole of that size, clamped by the hex nut; the shaft takes a knob with the same bore"),
    "control_knob": dict(title="Control knob", category="Switches & controls", color=BLACK, metallic=0, density=1200, multi=True,
        summary="Knurled black knob with aluminium cap and pointer, Ø20 × 15 mm, 6 mm bore with set screw",
        params=[("knob_diameter", "Knob diameter", 20, 8, 60, "mm"), ("height", "Height", 15, 8, 30, "mm"), ("inner_diameter", "Shaft bore", 6, 3, 10, "mm"),
                ("skirt_diameter", "Skirt diameter (0 = none)", 0, 0, 70, "mm"), ("ridges", "Grip ridges (0 = smooth)", 24, 0, 48, "count")],
        build="""kd=p['knob_diameter']; h=p['height']; n=int(round(p['ridges'])); sk=p['skirt_diameter']
if n>0:
    g=min(.6,kd*.03)
    body=extrude(Polygon(*[((kd/2-g*(i%2))*cos(pi*i/n),(kd/2-g*(i%2))*sin(pi*i/n)) for i in range(2*n)],align=None),h)
else:
    body=pcyl(kd,h)
if sk>kd:
    body=body+pcyl(sk,max(1.5,h*.15))
body=body-pcyl(p['inner_diameter'],h*.75)-xcyl(min(3,h*.2),kd/2+1,kd/4+.5,0,h*.35)
return Compound(children=[paint(body,BLACK,'knob'),paint(pcyl(kd*.7,.6,z=h),SILVER,'cap'),blk(.8,kd*.3,.1,0,kd*.2,h+.6,WHITE,'pointer')])""",
        sizes=[("Ø15 knurled, 6 mm bore", dict(knob_diameter=15, height=14, ridges=18)), ("Ø20 knurled, 6 mm bore", {}),
               ("Ø25, 1/4 in bore", dict(knob_diameter=25, height=16, inner_diameter=6.35)),
               ("Ø22 skirted Ø32 (Davies 1900 style)", dict(knob_diameter=22, height=16, inner_diameter=6.35, skirt_diameter=32, ridges=0)),
               ("Ø40 large (approx.)", dict(knob_diameter=40, height=18, ridges=36))],
        mates="Bore (inner_diameter) slides on a pot/encoder shaft of the same size and is locked by the side set screw"),
    "slide_potentiometer": dict(title="Slide potentiometer (fader)", category="Switches & controls", color=SILVER, metallic=.3, density=2200, multi=True,
        summary="Linear fader, 60 mm travel, 88 × 9 × 7 mm body with a black cap on a 10 mm lever, PCB pins",
        params=[("width", "Body length", 88, 30, 140, "mm"), ("depth", "Body width", 9, 6, 20, "mm"), ("height", "Body height", 7, 5, 15, "mm"),
                ("travel", "Travel", 60, 10, 100, "mm"), ("lever_height", "Lever height above body", 10, 3, 25, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']; tr=p['travel']; lh=p['lever_height']; pl=3.5
cover=box(w,d,h*.6,0,0,pl+h*.4)-box(tr+1.5,1.2,1,0,0,pl+h-1)
chh=max(4,lh*.5)
return Compound(children=[many([box(.6,.3,pl+.5,x,0,0) for x in (-w/2+2,-w/2+4.5,w/2-2)],SILVER,'pins'),paint(box(w,d,h*.4,0,0,pl),BLACK,'base'),
    paint(cover,SILVER,'cover'),paint(box(1,.8,lh+1,0,0,pl+h-1),SILVER,'lever'),paint(box(6,d+1,chh,0,0,pl+h+lh-chh),BLACK,'fader cap'),
    blk(.6,d+1.05,.1,0,0,pl+h+lh,WHITE,'cap line')])""",
        sizes=[("20 mm travel (approx.)", dict(width=45, travel=20)), ("30 mm travel (approx.)", dict(width=58, travel=30)),
               ("45 mm travel (approx.)", dict(width=75, travel=45)), ("60 mm travel", {}), ("100 mm travel (approx.)", dict(width=128, travel=100))],
        mates="Pins into a PCB; panel slot = travel + cap width, the lever passes through it"),
    "joystick_module": dict(title="Analogue joystick module (KY-023)", category="Switches & controls", color=PCB_BLACK, metallic=0, density=1500, multi=True,
        summary="PS2-style thumbstick on a 34 × 26 mm board: two 10 k pots (X/Y) + push switch, 5-pin header, 4 × M3 holes",
        params=[("width", "Board length", 34, 25, 45, "mm"), ("depth", "Board width", 26, 20, 35, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("cap_diameter", "Thumb cap diameter", 24, 10, 40, "mm"), ("cap_height", "Cap top above board", 32, 20, 45, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; cd=p['cap_diameter']; ch=p['cap_height']; jx=w*.08; top=t+ch
parts=[pcb(w,d,t,PCB_BLACK,corners(w,d,2.5),3.2,1)]+ra_header(5,-w/2+1.27,0,t,-1)
dome=(Pos(jx,0,t+6)*Sphere(7))&box(14,14,7,jx,0,t+6)
cap=fillet(pcyl(cd,7,jx,0,top-7).edges().sort_by(Axis.Z)[-1:],2)
parts+=[blk(16,16,6,jx,0,t,BLACK,'gimbal base'),blk(9,4.5,10,jx,-10.25,t,DARK,'X pot'),blk(4.5,9,10,jx+10.25,0,t,DARK,'Y pot'),
        paint(dome,BLACK,'gimbal dome'),paint(pcyl(4,top-7-(t+12),jx,0,t+12),BLACK,'stick'),paint(cap,BLACK,'thumb cap')]
return Compound(children=parts)""",
        sizes=[("KY-023 (PS2 style)", {})],
        mates="M3 standoffs on the 4 corner holes; 5-pin header 0.1 in (GND +5V VRx VRy SW); the cap needs a ~30 mm round opening in a panel"),
    "membrane_keypad": dict(title="Membrane keypad", category="Switches & controls", color=(.88, .88, .86), metallic=0, density=1100, multi=True,
        summary="4 × 4 matrix membrane keypad, 69 × 77 × 0.8 mm, adhesive back, 85 mm ribbon tail with an 8-pin 0.1 in socket",
        params=[("columns", "Columns", 4, 1, 4, "count"), ("rows", "Rows", 4, 1, 4, "count"), ("width", "Width", 69, 20, 100, "mm"),
                ("depth", "Height", 77, 15, 100, "mm"), ("height", "Thickness", .8, .5, 2, "mm"), ("tail_length", "Ribbon tail length", 85, 0, 120, "mm")],
        build="""c=int(round(p['columns'])); r=int(round(p['rows'])); w=p['width']; d=p['depth']; t=p['height']; tl=p['tail_length']
kw=(w-6)/c; kd=(d-6)/r
keys=[(i,j) for i in range(c) for j in range(r)]
blue=[box(kw*.78,kd*.72,.35,-w/2+3+kw*(i+.5),-d/2+3+kd*(j+.5),t) for i,j in keys if not (c==4 and i==3)]
red=[box(kw*.78,kd*.72,.35,-w/2+3+kw*(i+.5),-d/2+3+kd*(j+.5),t) for i,j in keys if c==4 and i==3]
parts=[paint(rbox(w,d,t,2),(.88,.88,.86),'overlay'),many(blue,(.15,.25,.55),'keys')]
if red:
    parts.append(many(red,(.80,.15,.12),'letter keys'))
if tl>0:
    tw=(c+r)*2.54+3
    parts+=[blk(tw,tl,.2,0,-d/2-tl/2,0,(.75,.75,.72),'ribbon tail'),blk((c+r)*2.54,6,2.6,0,-d/2-tl-3,0,BLACK,'socket')]
return Compound(children=parts)""",
        sizes=[("4 × 4", {}), ("3 × 4", dict(columns=3, rows=4, width=51, depth=64)), ("1 × 4", dict(columns=4, rows=1, width=69, depth=20))],
        mates="Sticks to a flat panel; the tail passes a slot and its socket takes male header pins (rows + columns, 0.1 in)"),
    "reed_switch": dict(title="Reed switch (glass)", category="Switches & controls", color=(.80, .88, .82), metallic=0, density=3000, multi=True,
        summary="Normally-open glass reed switch, Ø2.5 × 14 mm capsule (MKA-14103 class) with axial leads, lying along X",
        note="Closes when a magnet's field along the capsule axis exceeds ~10-25 AT; glass is fragile, bend leads > 2 mm from the seal",
        params=[("glass_diameter", "Glass diameter", 2.5, 1.5, 6, "mm"), ("glass_length", "Glass length", 14, 5, 55, "mm"),
                ("lead_length", "Lead length (each)", 20, 3, 40, "mm"), ("lead_diameter", "Lead diameter", .5, .3, 1.2, "mm")],
        build="""g=p['glass_diameter']; gl=p['glass_length']; ll=p['lead_length']; ld=p['lead_diameter']
return Compound(children=[paint(xcyl(g,gl,0,0,g/2),(.80,.88,.82),'glass'),many([xcyl(ld,ll,sx*(gl/2+ll/2),0,g/2) for sx in (-1,1)],SILVER,'leads'),
    many([box(gl*.42,ld*.9,ld*.4,sx*gl*.2,0,g/2-ld*.2) for sx in (-1,1)],GOLD,'reeds')])""",
        sizes=[("Miniature (approx.)", dict(glass_diameter=1.8, glass_length=7, lead_length=15, lead_diameter=.4)), ("MKA-14103 class", {}),
               ("Large 50 mm (approx.)", dict(glass_diameter=5.4, glass_length=50, lead_length=30, lead_diameter=1))],
        mates="Leads into PCB holes or solder to wire; mount it in a groove with the magnet passing along its length"),
    "emergency_stop": dict(title="Emergency stop button", category="Switches & controls", color=RED, metallic=0, density=1100, multi=True,
        summary="Twist-to-release mushroom E-stop for a 22 mm panel hole, Ø40 red head, yellow Ø60 legend plate, NC contact block",
        params=[("diameter", "Panel hole / bushing diameter", 22, 12, 30, "mm"), ("head_diameter", "Head diameter", 40, 20, 70, "mm"),
                ("height", "Depth below panel", 40, 10, 60, "mm"), ("legend_diameter", "Legend plate diameter (0 = none)", 60, 0, 90, "mm")],
        build="""D=p['diameter']; hd=p['head_diameter']; h=p['height']; lg=p['legend_diameter']
head=pcyl(hd,hd*.3,z=h+10)
head=fillet(head.edges().sort_by(Axis.Z)[-1:],hd*.12)
parts=[blk(D*1.4,D*1.15,h*.7,0,0,0,(.85,.85,.83),'contact block'),paint(pcyl(D*1.3,h*.3-4,z=h*.7),BLACK,'mounting adaptor'),
       paint(pcyl(D,4,z=h-4),BLACK,'panel bushing'),paint(pcyl(D*1.45,6,z=h+1),BLACK,'bezel ring'),paint(pcyl(hd*.55,4,z=h+7),RED,'stem'),paint(head,RED,'mushroom head')]
if lg>0:
    parts.append(paint(tube(lg,D,1,h),YELLOW,'legend plate'))
return Compound(children=parts)""",
        sizes=[("22 mm, Ø40 head, legend", {}), ("22 mm, Ø40 head", dict(legend_diameter=0)), ("22 mm, Ø60 head (approx.)", dict(head_diameter=60, legend_diameter=80)),
               ("16 mm compact, Ø30 head (approx.)", dict(diameter=16, head_diameter=30, height=30, legend_diameter=0))],
        mates="Bushing (diameter) fits a 22.3 mm (or 16.2 mm) panel hole clamped by the bezel ring; contact block terminals take ring/fork lugs"),
    "dip_switch": dict(title="DIP switch", category="Switches & controls", color=RED, metallic=0, density=1500, multi=True,
        summary="Through-hole DIP switch, 4 positions by default, 2.54 mm pitch, rows 7.62 mm apart (fits a DIP socket)",
        params=[("positions", "Positions", 4, 1, 12, "count"), ("height", "Body height", 4.7, 3, 9, "mm"), ("pin_length", "Pin length", 3.5, 2, 5, "mm")],
        build="""n=int(round(p['positions'])); h=p['height']; pl=p['pin_length']; L=n*2.54+.6; W=9.9
body=box(L,W,h,0,0,pl)-grid(Box(1.3,4.6,1.2,align=AMIN),n,1,2.54,1,0,0,pl+h-1)
return Compound(children=[paint(body,RED,'body'),many(grid(Box(1.1,1.8,1.1,align=AMIN),n,1,2.54,1,0,-1.1,pl+h-1),WHITE,'sliders'),
    many(grid(Box(.5,.3,pl+.5,align=AMIN),n,2,2.54,7.62),SILVER,'pins')])""",
        sizes=[("1 position", dict(positions=1)), ("2 position", dict(positions=2)), ("3 position", dict(positions=3)), ("4 position", {}),
               ("6 position", dict(positions=6)), ("8 position", dict(positions=8)), ("10 position", dict(positions=10)), ("12 position", dict(positions=12))],
        mates="Pins at 2.54 mm pitch, rows 7.62 mm (0.3 in) apart: PCB, DIP socket or across a breadboard's centre channel"),
})

# ------------------------------------------------------------------ LEDs & displays
_LED_COLOURS = "rgb=[RED,GREEN,(.15,.35,.95),(.95,.95,.92),YELLOW][c-1]\n"
CATALOG.update({
    "led_round": dict(title="Through-hole LED (round)", category="LEDs & displays", color=RED, metallic=0, density=2000, multi=True,
        summary="Round epoxy LED with a flanged base, 5 mm × 8.6 mm, 2 leads on 2.54 mm (cathode short, flat on the flange); 3 / 8 / 10 mm and 4-leg RGB presets",
        note="Colour: 1 red, 2 green, 3 blue, 4 yellow, 5 white, 6 orange, 7 RGB (4 leads, 1.27 mm pitch); about 20 mA",
        params=[("diameter", "Lens diameter", 5, 1.8, 10, "mm"), ("height", "Lens height incl. flange", 8.6, 2.5, 16, "mm"),
                ("lead_length", "Lead length", 25, 3, 30, "mm"), ("colour", "Colour (1-7)", 1, 1, 7, "count")],
        build="""D=p['diameter']; h=p['height']; L=p['lead_length']; c=int(round(p['colour'])); r=D/2; fl=D+.8
rgb=[RED,GREEN,(.15,.35,.95),YELLOW,(.95,.95,.92),ORANGE,(.92,.92,.90)][c-1]
dome=(Pos(0,0,L+h-r)*Sphere(r))&box(D+1,D+1,r+1,0,0,L+h-r)
lens=pcyl(fl,1,z=L)+pcyl(D,h-r-1,z=L+1)+dome
lens=lens-box(1,fl+1,1.2,-fl/2-.1,0,L-.1)
n=4 if c==7 else 2; pt=1.27 if c==7 else 2.54
zs=[1.5 if (n==2 and i==0) or (n==4 and i!=1) else 0 for i in range(n)]
leads=[box(.5,.5,L+.5-zs[i],(i-(n-1)/2)*pt,0,zs[i]) for i in range(n)]
return Compound(children=[many(leads,SILVER,'leads'),paint(lens,rgb,'lens')])""",
        sizes=[("3 mm", dict(diameter=3, height=5.3)), ("5 mm", {}), ("5 mm RGB (4 leg)", dict(colour=7)),
               ("5 mm straw hat (approx.)", dict(diameter=4.8, height=5.6, colour=5)), ("8 mm (approx.)", dict(diameter=8, height=11.5)),
               ("10 mm (approx.)", dict(diameter=10, height=13.8))],
        mates="Lens (diameter) press-fits a panel hole of the same size or a bezel clip; leads at 2.54 mm into a PCB or breadboard"),
    "led_strip": dict(title="Addressable LED strip (WS2812B)", category="LEDs & displays", color=WHITE, metallic=0, density=4000, multi=True,
        summary="WS2812B 5050 RGB strip segment, 60 LEDs/m (16.67 mm pitch), 10 mm wide flexible PCB, cut pads (5V DIN GND) between LEDs",
        note="5 V, up to 60 mA per LED at full white; cut only across the copper pads; strip runs along X",
        params=[("leds", "LEDs", 10, 1, 144, "count"), ("led_pitch", "LED pitch", 16.67, 5.6, 50, "mm"), ("depth", "Strip width", 10, 6, 15, "mm"),
                ("strip_colour", "PCB colour (1 white, 2 black)", 1, 1, 2, "count")],
        build="""n=int(round(p['leds'])); pt=p['led_pitch']; d=p['depth']; t=.3; L=n*pt; pw=min(1.8,pt-5.6)
xs=[-L/2+pw/2,L/2-pw/2]+([-L/2+i*pt for i in range(1,n)] if n<=60 else [])
pads=[box(pw,1.6,.05,x,y,t) for x in xs for y in (-d*.3,0,d*.3)]
return Compound(children=[blk(L,d,t,0,0,0,WHITE if p['strip_colour']<1.5 else BLACK,'flex strip'),
    many(grid(Box(5,5,1.6,align=AMIN),n,1,pt,1,0,0,t),(.95,.95,.92),'LEDs'),many(grid(Box(3.2,3.2,.05,align=AMIN),n,1,pt,1,0,0,t+1.6),(.95,.85,.55),'LED windows'),
    many(pads,COPPER,'cut pads')])""",
        sizes=[("60/m, 10 mm, 10 LEDs", {}), ("30/m, 10 mm, 10 LEDs", dict(led_pitch=33.33)), ("60/m, black PCB, 10 LEDs", dict(strip_colour=2)),
               ("144/m, 12 mm, 20 LEDs", dict(leds=20, led_pitch=6.944, depth=12)), ("60/m, 1 m (60 LEDs)", dict(leds=60)),
               ("144/m, 1 m (144 LEDs)", dict(leds=144, led_pitch=6.944, depth=12))],
        mates="Adhesive back on a flat surface or in an aluminium channel of the strip width; solder wires to the end pads"),
    "neopixel_ring": dict(title="Addressable LED ring", category="LEDs & displays", color=PCB_BLACK, metallic=0, density=3000, multi=True,
        summary="WS2812B ring, 16 LEDs on a 44.5 mm OD / 31.75 mm ID board (NeoPixel Ring 16 size), DIN/DOUT/5V/GND pads on the back",
        params=[("leds", "LEDs", 16, 3, 60, "count"), ("outer_diameter", "Outer diameter", 44.5, 15, 200, "mm"),
                ("inner_diameter", "Inner diameter", 31.75, 0, 190, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm")],
        build="""n=int(round(p['leds'])); od=p['outer_diameter']; idd=p['inner_diameter']; t=p['height']; rm=(od+idd)/4
locs=[Pos(rm*cos(2*pi*i/n),rm*sin(2*pi*i/n),t)*Rot(0,0,360*i/n) for i in range(n)]
ring=tube(od,idd,t) if idd>0 else pcyl(od,t)
return Compound(children=[paint(ring,PCB_BLACK,'ring board'),many([l*Box(5,5,1.6,align=AMIN) for l in locs],(.95,.95,.92),'LEDs'),
    many([l*Pos(0,0,1.6)*Box(3.2,3.2,.05,align=AMIN) for l in locs],(.95,.85,.55),'LED windows')])""",
        sizes=[("8 LED (32 mm, approx.)", dict(leds=8, outer_diameter=32, inner_diameter=18)), ("12 LED (37 mm)", dict(leds=12, outer_diameter=37, inner_diameter=23)),
               ("16 LED (44.5 mm)", {}), ("24 LED (66 mm)", dict(leds=24, outer_diameter=66, inner_diameter=52.5)),
               ("60 LED (158 mm, approx.)", dict(leds=60, outer_diameter=158, inner_diameter=141.6))],
        mates="Inner diameter clears a lens, knob or shaft; glue or clip by the edge; wires solder to the back pads"),
    "oled_display": dict(title="OLED display module", category="LEDs & displays", color=PCB_BLUE, metallic=0, density=1700, multi=True,
        summary="0.96 in 128 × 64 SSD1306 I2C OLED, 27.3 × 27.8 mm board, 26.7 × 19.3 mm glass, 4-pin header, M2 corner holes",
        note="3.3-5 V, I2C address 0x3C; header pins point down; long thin boards (0.91 in) put the header on the short end",
        params=[("width", "Board length", 27.3, 15, 80, "mm"), ("depth", "Board width", 27.8, 8, 50, "mm"), ("height", "Board thickness", 1.2, .8, 1.6, "mm"),
                ("glass_width", "Glass length", 26.7, 10, 75, "mm"), ("glass_depth", "Glass width", 19.3, 5, 45, "mm"),
                ("pins", "Header pins", 4, 4, 8, "count"), ("pin_length", "Pin length below (0 = no header)", 6, 0, 10, "mm"),
                ("hole_diameter", "Corner hole diameter (0 = none)", 2, 0, 3.4, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; gw=p['glass_width']; gd=p['glass_depth']; n=p['pins']; pl=p['pin_length']; hd=p['hole_diameter']
z0=pl+2.5 if pl>0 else 0; z=z0+t; side=w>2*d
parts=[pcb(w,d,t,PCB_BLUE,corners(w,d,hd/2+1) if hd>0 else (),hd,.6,z0)]
if side:
    gx=1.4; gy=0
    if pl>0:
        parts+=header(n,1,-w/2+1.4,0,pl,above=t+1,below=pl,along_y=True)
else:
    gx=0; gy=.5
    if pl>0:
        parts+=header(n,1,0,-d/2+1.4,pl,above=t+1,below=pl)
parts+=[blk(gw,gd,1.4,gx,gy,z,GLASS,'glass'),blk(gw*.81,gd*.56,.05,gx,gy+gd*.08,z+1.4,(.03,.05,.10),'active area')]
return Compound(children=parts)""",
        sizes=[("0.91 in 128 × 32 I2C", dict(width=38, depth=12, glass_width=30, glass_depth=11.5, hole_diameter=0)), ("0.96 in 128 × 64 I2C", {}),
               ("0.96 in 128 × 64 SPI (7 pin)", dict(pins=7)), ("1.3 in 128 × 64 SH1106 (approx.)", dict(width=35.4, depth=33.5, glass_width=34.5, glass_depth=23)),
               ("2.42 in 128 × 64 SSD1309 (approx.)", dict(width=70, depth=43, glass_width=60.5, glass_depth=37, pins=7, hole_diameter=3))],
        mates="Header 0.1 in (GND VCC SCL SDA) into a socket or breadboard; M2 standoffs at the corners; window = glass size"),
    "lcd_character": dict(title="Character LCD (HD44780)", category="LEDs & displays", color=PCB_GREEN, metallic=0, density=2100, multi=True,
        summary="1602 character LCD, 80 × 36 mm PCB, 71.2 × 24.2 mm bezel, 64.5 × 14.5 mm window, 16-pin 0.1 in header, M3 corner holes",
        note="Backlight 1 blue (white text), 2 yellow-green; backpack = PCF8574 I2C adapter soldered on the back (4 wires instead of 16)",
        params=[("columns", "Characters per line", 16, 8, 40, "count"), ("rows", "Lines", 2, 1, 4, "count"),
                ("width", "PCB length", 80, 50, 200, "mm"), ("depth", "PCB width", 36, 25, 80, "mm"), ("height", "PCB thickness", 1.6, 1.2, 2, "mm"),
                ("bezel_width", "Bezel length", 71.2, 30, 190, "mm"), ("bezel_depth", "Bezel width", 24.2, 12, 70, "mm"),
                ("window_width", "Window length", 64.5, 20, 180, "mm"), ("window_depth", "Window width", 14.5, 8, 60, "mm"),
                ("backlight", "Backlight (1 blue, 2 yellow-green)", 1, 1, 2, "count"), ("backpack", "I2C backpack (0/1)", 0, 0, 1, "count")],
        build="""c=p['columns']; r=p['rows']; w=p['width']; d=p['depth']; t=p['height']; bw=p['bezel_width']; bd=p['bezel_depth']
vw=p['window_width']; vd=p['window_depth']; bp=p['backpack']>.5; blue=p['backlight']<1.5
z0=9 if bp else 1.5; z=z0+t; bh=7; hx=-w/2+8+19.05; hy=d/2-2.5
face=(.16,.36,.86) if blue else (.55,.72,.16)
ink=(.50,.66,1.0) if blue else (.28,.40,.08)
frame=box(bw,bd,bh,0,0,z)-box(vw+1,vd+1,1,0,0,z+bh-.6)
px=vw*.87/c; py=vd*.8/r
parts=[pcb(w,d,t,(.10,.45,.20),corners(w,d,2.5),3,.6,z0),many([pcyl(8,1.5,x,0,z0-1.5) for x in (-w*.18,w*.18)],BLACK,'COB chips'),
       paint(frame,BLACK,'bezel'),blk(vw+1,vd+1,.6,0,0,z+bh-1.1,face,'display'),many(grid(Box(px*.83,py*.9,.05,align=AMIN),c,r,px,py,0,0,z+bh-.5),ink,'character cells'),
       many(grid(Box(1.8,1.8,.05,align=AMIN),16,1,2.54,1,hx,hy,z),GOLD,'header pads')]
if bp:
    by=hy-8.2
    parts+=[paint(rbox(41.5,19,1.6,.5,hx,by,4.8),PCB_BLACK,'backpack'),blk(40.64,2.54,2.6,hx,hy,6.4,BLACK,'header'),
            many(grid(Box(.64,.64,z0+t+1-3,align=AMIN),16,1,2.54,1,hx,hy,3),GOLD,'header pins'),
            blk(9.5,10,4.8,hx+10,by-2,0,TERM_BLUE,'contrast pot'),blk(10,7.5,1.6,hx-4,by-2,3.2,CHIP,'PCF8574')]
    parts+=ra_header(4,hx-20.75+1.27,by-2,2.3,-1)
return Compound(children=parts)""",
        sizes=[("0802 (approx.)", dict(columns=8, width=58, depth=32, bezel_width=46, bezel_depth=22, window_width=38, window_depth=16)),
               ("1602 blue", {}), ("1602 yellow-green", dict(backlight=2)), ("1602 blue + I2C backpack", dict(backpack=1)),
               ("2004 blue + I2C backpack", dict(columns=20, rows=4, width=98, depth=60, bezel_width=97, bezel_depth=40, window_width=76, window_depth=25.2, backpack=1))],
        mates="M3 screws/standoffs at the 4 corner holes; panel window = bezel size; 16-pin header 0.1 in, or the backpack's 4-pin I2C header"),
    "seven_segment_display": dict(title="7-segment LED display", category="LEDs & displays", color=(.12, .12, .13), metallic=0, density=1500, multi=True,
        summary="0.56 in (14.2 mm) single-digit 7-segment display, 12.6 × 19 × 8 mm, 10 pins in two rows 15.24 mm apart (5161AS class)",
        note="Colour: 1 red, 2 green, 3 blue, 4 white, 5 yellow; common anode or cathode; multi-digit parts are multiplexed",
        params=[("digits", "Digits", 1, 1, 8, "count"), ("digit_height", "Digit height", 14.2, 5, 60, "mm"), ("width", "Body length", 12.6, 7, 120, "mm"),
                ("depth", "Body width", 19, 8, 70, "mm"), ("height", "Body height", 8, 4, 15, "mm"), ("pins", "Pins", 10, 4, 24, "count"),
                ("row_spacing", "Pin row spacing", 15.24, 5, 60, "mm"), ("colour", "Colour (1-5)", 1, 1, 5, "count")],
        build="""n=int(round(p['digits'])); H=p['digit_height']; w=p['width']; d=p['depth']; h=p['height']; k=int(round(p['pins']))//2; rs=p['row_spacing']; pl=4
c=int(round(p['colour']))
""" + _LED_COLOURS + """W=H*.55; s=H*.12; px=w/n; zt=pl+h; segs=[]
for i in range(n):
    x=-w/2+px*(i+.5)-s*.5
    segs+=[box(W-s*1.2,s,.05,x,y,zt) for y in (H/2-s/2,0,-H/2+s/2)]
    segs+=[box(s,H/2-s*1.2,.05,x+sx*(W/2-s/2),sy*H/4,zt) for sx in (-1,1) for sy in (-1,1)]
    segs.append(pcyl(s*1.1,.05,x+W/2+s*.9,-H/2+s*.55,zt))
return Compound(children=[many(grid(Box(.5,.3,pl+.5,align=AMIN),k,2,2.54,rs),SILVER,'pins'),blk(w,d,h-.4,0,0,pl,(.92,.92,.90),'body'),
    blk(w,d,.4,0,0,zt-.4,(.12,.12,.13),'face'),many(segs,rgb,'segments')])""",
        sizes=[("0.56 in, 1 digit (5161AS)", {}), ("0.56 in, 2 digits (approx.)", dict(digits=2, width=25.2)),
               ("0.56 in, 4 digits (5461AS, approx.)", dict(digits=4, width=50.4, pins=12)),
               ("0.36 in, 4 digits (3461AS, approx.)", dict(digits=4, digit_height=9.14, width=30.1, depth=14, height=7.2, pins=12, row_spacing=10.16)),
               ("1.0 in, 1 digit (approx.)", dict(digit_height=25.4, width=21, depth=28, pins=10, row_spacing=22.86))],
        mates="Pins at 2.54 mm in two rows (row spacing) into a PCB, DIP socket or breadboard; panel window = body face"),
    "tft_display": dict(title="TFT LCD module (SPI)", category="LEDs & displays", color=PCB_RED, metallic=0, density=1900, multi=True,
        summary="2.8 in 240 × 320 ILI9341 SPI TFT, 86 × 50 mm red board, 69.2 × 50 mm glass, 14-pin header on the short end, M3 corner holes",
        note="3.3 V logic; header pins point down; touch and SD-card versions add pins (not modelled)",
        params=[("width", "Board length", 86, 30, 130, "mm"), ("depth", "Board width", 50, 20, 80, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"),
                ("glass_width", "Glass length", 69.2, 20, 120, "mm"), ("glass_depth", "Glass width", 50, 15, 80, "mm"), ("glass_height", "Glass + backlight thickness", 3.8, 1.5, 8, "mm"),
                ("pins", "Header pins", 14, 6, 20, "count"), ("pin_length", "Pin length below (0 = no header)", 6, 0, 10, "mm"),
                ("hole_diameter", "Corner hole diameter (0 = none)", 3, 0, 3.4, "mm")],
        build="""w=p['width']; d=p['depth']; t=p['height']; gw=p['glass_width']; gd=p['glass_depth']; gh=p['glass_height']; pl=p['pin_length']; hd=p['hole_diameter']
z0=pl+2.5 if pl>0 else 0; z=z0+t; gx=1.5
parts=[pcb(w,d,t,PCB_RED,corners(w,d,hd/2+1) if hd>0 else (),hd,.8,z0)]
if pl>0:
    parts+=header(p['pins'],1,-w/2+1.4,0,pl,above=t+1,below=pl,along_y=True)
parts+=[blk(gw,gd,gh-1,gx,0,z,(.92,.92,.90),'backlight frame'),blk(gw,gd,1,gx,0,z+gh-1,GLASS,'glass'),
        blk(gw*.83,gd*.86,.05,gx-gw*.05,0,z+gh,(.05,.07,.12),'active area')]
return Compound(children=parts)""",
        sizes=[("1.8 in 128 × 160 ST7735 (approx.)", dict(width=58, depth=34.5, glass_width=45.8, glass_depth=34, glass_height=3, pins=8)),
               ("2.4 in 240 × 320 ILI9341 (approx.)", dict(width=77, depth=42.7, glass_width=60.3, glass_depth=42.7, glass_height=3.5)),
               ("2.8 in 240 × 320 ILI9341", {}),
               ("3.5 in 320 × 480 ILI9488 (approx.)", dict(width=98, depth=55.4, glass_width=85.5, glass_depth=55.4, glass_height=4))],
        mates="Header 0.1 in on the short end; M3 standoffs at the corners; panel window = glass size (active area slightly off-centre)"),
    "led_matrix_8x8": dict(title="8 × 8 LED matrix (MAX7219)", category="LEDs & displays", color=PCB_BLUE, metallic=0, density=1500, multi=True,
        summary="FC-16 MAX7219 4-in-1 dot matrix, four 32 × 32 mm 8 × 8 matrices (3 mm dots) on a 128 × 32 mm board, 5-pin in/out headers at the ends",
        note="Colour: 1 red, 2 green, 3 blue, 4 white, 5 yellow; SPI (DIN CS CLK), chains through DOUT; margin > 0 = classic single DIP board",
        params=[("modules", "Matrices", 4, 1, 8, "count"), ("matrix_size", "Matrix size", 32, 20, 60, "mm"), ("margin", "Board margin at each end", 0, 0, 20, "mm"),
                ("depth", "Board width", 32, 20, 65, "mm"), ("height", "Board thickness", 1.6, 1, 1.8, "mm"), ("colour", "Dot colour (1-5)", 1, 1, 5, "count")],
        build="""m=int(round(p['modules'])); ms=p['matrix_size']; mg=p['margin']; d=p['depth']; t=p['height']; c=int(round(p['colour']))
""" + _LED_COLOURS + """w=m*ms+2*mg; z0=2.5; mz=z0+t; mh=7; dp=ms/8
parts=[pcb(w,d,t,PCB_RED if mg>0 else PCB_BLUE,(),0,.6,z0),many(grid(Box(ms-.2,ms-.2,mh,align=AMIN),m,1,ms,1,0,0,mz),(.12,.12,.13),'matrix'),
       many(grid(Box(dp*.62,dp*.62,.05,align=AMIN),8*m,8,dp,dp,0,0,mz+mh),rgb,'dots')]
parts+=ra_header(5,-w/2+1.27,0,0,-1)+ra_header(5,w/2-1.27,0,0,1)
return Compound(children=parts)""",
        sizes=[("Classic single, DIP (50 × 32)", dict(modules=1, margin=9)), ("FC-16 single (32 × 32)", dict(modules=1)), ("FC-16 4-in-1 (128 × 32)", {}),
               ("FC-16 4-in-1, green", dict(colour=2)), ("FC-16 8 matrices (256 × 32)", dict(modules=8))],
        mates="5-pin right-angle headers (VCC GND DIN CS CLK) at each end chain modules; front window = matrix area; glue or clip by the board edges"),
    "led_bar_graph": dict(title="LED bar graph", category="LEDs & displays", color=(.12, .12, .13), metallic=0, density=1500, multi=True,
        summary="10-segment LED bar graph, 25.3 × 10.1 × 8 mm, 20 pins in a DIP-20 footprint (rows 7.62 mm)",
        note="Colour: 1 red, 2 green, 3 blue, 4 white, 5 yellow, 6 mixed (green / yellow / red)",
        params=[("segments", "Segments", 10, 4, 12, "count"), ("height", "Body height", 8, 4, 12, "mm"), ("colour", "Colour (1-6)", 1, 1, 6, "count")],
        build="""n=int(round(p['segments'])); h=p['height']; c=int(round(p['colour'])); pl=3.5; L=n*2.54-.1; zt=pl+h
segs=[box(1.78,5.1,.05,-L/2+2.54*(i+.5),0,zt) for i in range(n)]
parts=[many(grid(Box(.5,.3,pl+.5,align=AMIN),n,2,2.54,7.62),SILVER,'pins'),blk(L,10.1,h-.3,0,0,pl,(.92,.92,.90),'body'),blk(L,10.1,.3,0,0,zt-.3,(.12,.12,.13),'face')]
if c<6:
""" + "    " + _LED_COLOURS + """    parts.append(many(segs,rgb,'segments'))
else:
    a=int(n*.5); b=int(n*.8)
    parts+=[many(segs[:a],GREEN,'green segments'),many(segs[a:b],YELLOW,'yellow segments'),many(segs[b:],RED,'red segments')]
return Compound(children=parts)""",
        sizes=[("10 segment, red", {}), ("10 segment, green", dict(colour=2)), ("10 segment, blue", dict(colour=3)),
               ("10 segment, mixed G/Y/R", dict(colour=6)), ("8 segment (approx.)", dict(segments=8))],
        mates="DIP-20 footprint: 2.54 mm pitch, rows 7.62 mm apart, into a PCB, DIP socket or across a breadboard channel"),
})

# ------------------------------------------------------------------ connectors & wiring


def _wtb(extra):
    """Shrouded wire-to-board header build (JST XH / PH style): body length = pins × pitch + extra."""
    return ("n=int(round(p['pins'])); pt=p['pitch']; d=p['depth']; h=p['height']; pl=p['pin_length']; L=n*pt+%r; wl=.8\n" % extra) + """shell=box(L,d,h,0,0,pl)-box(L-2*wl,d-2*wl,h,0,0,pl+1)
shell=shell-[box(min(3,pt*1.2),wl+.4,h*.55,x,d/2-wl/2,pl+h*.45) for x in ((0,) if n<5 else (-L/4,L/4))]
return Compound(children=[paint(shell,NATURAL,'housing'),many(grid(Box(.64,.64,pl+h-1.2,align=AMIN),n,1,pt,1),SILVER,'pins')])"""


def _wtb_params(pitch, depth, height, top):
    return [("pins", "Pins", 4, 2, top, "count"), ("pitch", "Pitch", pitch, 1, 3.96, "mm"), ("depth", "Body depth", depth, 2.5, 10, "mm"),
            ("height", "Body height", height, 3, 12, "mm"), ("pin_length", "Pin length below", 3.4, 1, 6, "mm")]


CATALOG.update({
    "jst_xh_header": dict(title="JST XH header (2.5 mm)", category="Connectors & wiring", color=NATURAL, metallic=0, density=1400, multi=True,
        summary="JST B#B-XH-A top-entry wire-to-board header, 2.5 mm pitch, body = pins × 2.5 + 2.4 mm, 5.75 deep, 7 mm high (balance leads, fans, steppers)",
        note="Rated 3 A, AWG 22-30; mating housing XHP-n with SXH crimps; latch slot faces +Y",
        params=_wtb_params(2.5, 5.75, 7, 20), build=_wtb(2.4),
        sizes=[("2 pin", dict(pins=2)), ("3 pin", dict(pins=3)), ("4 pin", {}), ("5 pin", dict(pins=5)), ("6 pin", dict(pins=6)),
               ("7 pin (6S balance)", dict(pins=7)), ("8 pin", dict(pins=8)), ("10 pin", dict(pins=10))],
        mates="Pins at 2.5 mm into Ø1.0 mm PCB holes; takes an XHP crimp housing of the same pin count from above"),
    "jst_ph_header": dict(title="JST PH header (2.0 mm)", category="Connectors & wiring", color=NATURAL, metallic=0, density=1400, multi=True,
        summary="JST B#B-PH-K top-entry header, 2.0 mm pitch, body = pins × 2.0 + 1.9 mm, 4.5 deep, 6 mm high (1S LiPo, small sensors)",
        note="Rated 2 A, AWG 24-32; mating housing PHR-n with SPH crimps",
        params=_wtb_params(2.0, 4.5, 6, 16), build=_wtb(1.9),
        sizes=[("2 pin (1S LiPo)", dict(pins=2)), ("3 pin", dict(pins=3)), ("4 pin", {}), ("5 pin", dict(pins=5)), ("6 pin", dict(pins=6)),
               ("8 pin", dict(pins=8))],
        mates="Pins at 2.0 mm into Ø0.8 mm PCB holes; takes a PHR crimp housing of the same pin count from above"),
    "pin_header_male": dict(title="Pin header (male)", category="Connectors & wiring", color=BLACK, metallic=.2, density=2500, multi=True,
        summary="0.1 in (2.54 mm) break-away male header, 0.64 mm square gold pins, 2.5 mm body, 6 mm mating / 3 mm tail; straight or right angle",
        params=[("pins", "Pins per row", 4, 1, 40, "count"), ("rows", "Rows", 1, 1, 2, "count"), ("pitch", "Pitch", 2.54, 1.27, 2.54, "mm"),
                ("pin_length", "Mating pin length", 6, 2, 12, "mm"), ("tail_length", "Tail (into board)", 3, 1, 8, "mm"),
                ("right_angle", "Right angle (0/1)", 0, 0, 1, "count")],
        build="""n=p['pins']; pt=p['pitch']; a=p['pin_length']; b=p['tail_length']
if p['right_angle']<.5:
    return Compound(children=header(n,p['rows'],0,0,b,above=a,below=b,pitch=pt))
k=int(round(n)); L=k*pt
legs=grid(Box(.64,.64,b+1.59,align=AMIN),k,1,pt,1)
arms=grid(Box(.64,a+3.82,.64,align=AMIN),k,1,pt,1,0,-(a+3.82)/2+.32,b+.95)
return Compound(children=[blk(L,2.5,2.54,0,-2.25,b,BLACK,'header'),many(legs+arms,GOLD,'pins')])""",
        sizes=[("1 × 4", {}), ("1 × 6", dict(pins=6)), ("1 × 8", dict(pins=8)), ("1 × 4 right angle", dict(right_angle=1)),
               ("1 × 6 right angle (FTDI)", dict(pins=6, right_angle=1)), ("2 × 3 (ISP)", dict(pins=3, rows=2)), ("2 × 5", dict(pins=5, rows=2)),
               ("1 × 40 strip", dict(pins=40)), ("2 × 20 (Pi GPIO)", dict(pins=20, rows=2))],
        mates="Pins at 2.54 mm into PCB holes / breadboard; mates Dupont jumpers, female headers and IDC sockets of the same pitch"),
    "pin_header_female": dict(title="Pin header (female socket)", category="Connectors & wiring", color=BLACK, metallic=.1, density=1800, multi=True,
        summary="0.1 in female socket strip, 8.5 mm high, square openings for 0.64 mm pins, 3 mm tails (10.5 mm for Arduino stacking headers)",
        params=[("pins", "Pins per row", 8, 1, 40, "count"), ("rows", "Rows", 1, 1, 2, "count"), ("pitch", "Pitch", 2.54, 2, 2.54, "mm"),
                ("height", "Body height", 8.5, 4, 12, "mm"), ("tail_length", "Tail (into board)", 3, 1, 12, "mm")],
        build="""return Compound(children=header(p['pins'],p['rows'],0,0,p['tail_length'],below=p['tail_length'],pitch=p['pitch'],female=True,openings=True,hh=p['height']))""",
        sizes=[("1 × 3", dict(pins=3)), ("1 × 4", dict(pins=4)), ("1 × 6", dict(pins=6)), ("1 × 8", {}), ("1 × 10", dict(pins=10)),
               ("1 × 15 (Nano socket)", dict(pins=15)), ("1 × 8 Arduino stacking", dict(tail_length=10.5)), ("2 × 20 (Pi HAT)", dict(pins=20, rows=2))],
        mates="Takes 0.64 mm square male pins at 2.54 mm; tails into PCB holes (stacking tails pass through a shield into the board below)"),
    "box_header": dict(title="IDC box header (shrouded)", category="Connectors & wiring", color=BLACK, metallic=.1, density=1700, multi=True,
        summary="Shrouded 2-row 0.1 in box header for IDC ribbon sockets, 2 × 5 (10-pin), 20.3 × 8.85 × 9.1 mm, keyed centre slot",
        params=[("pins_per_row", "Pins per row", 5, 3, 32, "count"), ("height", "Shroud height", 9.1, 6, 12, "mm"), ("pin_length", "Tail (into board)", 3, 2, 5, "mm")],
        build="""n=int(round(p['pins_per_row'])); h=p['height']; pl=p['pin_length']; L=n*2.54+7.6; d=8.85; wl=.9
shell=box(L,d,h,0,0,pl)-box(L-2*wl,d-2*wl,h,0,0,pl+1.5)-box(4.5,wl+.4,h,0,-d/2+wl/2,pl+1.5)
return Compound(children=[paint(shell,BLACK,'shroud'),many(grid(Box(.64,.64,pl+h-1.5,align=AMIN),n,2,2.54,2.54),GOLD,'pins')])""",
        sizes=[("2 × 3 (AVR ISP)", dict(pins_per_row=3)), ("2 × 5 (10 pin)", {}), ("2 × 7", dict(pins_per_row=7)), ("2 × 8", dict(pins_per_row=8)),
               ("2 × 10 (20 pin JTAG)", dict(pins_per_row=10)), ("2 × 13", dict(pins_per_row=13)), ("2 × 20 (40 pin)", dict(pins_per_row=20))],
        mates="Takes an IDC ribbon socket of the same pin count (key towards the slot, -Y); pins at 2.54 mm into PCB holes"),
    "xt_connector": dict(title="XT power connector", category="Connectors & wiring", color=YELLOW, metallic=0, density=2600, multi=True,
        summary="Amass XT60 high-current connector, 15.8 × 8.2 × 16 mm D-shaped nylon housing, Ø3.5 mm gold bullets 7.2 mm apart, solder cups down",
        note="XT60 ~60 A burst / 30 A continuous; gender 1 = male (pins in shroud), 2 = female (sockets); chamfered side marks polarity",
        params=[("width", "Housing length", 15.8, 8, 30, "mm"), ("depth", "Housing width", 8.2, 4, 15, "mm"), ("height", "Housing height", 16, 8, 30, "mm"),
                ("contact_diameter", "Contact diameter", 3.5, 1.5, 6, "mm"), ("contact_spacing", "Contact spacing", 7.2, 3, 15, "mm"),
                ("gender", "Gender (1 male, 2 female)", 1, 1, 2, "count")],
        build="""w=p['width']; d=p['depth']; h=p['height']; cd=p['contact_diameter']; cs=p['contact_spacing']; male=p['gender']<1.5; cl=cd*1.8; top=cl+h
xs=(-cs/2,cs/2)
def dshape(a,b,hh,z):
    s=Box(a,b,hh,align=AMIN)
    return Pos(0,0,z)*chamfer(s.edges().filter_by(Axis.Z).sort_by(Axis.Y)[-2:],b*.3)
house=dshape(w,d,h,cl)
if male:
    house=house-dshape(w-1.6,d-1.6,h*.55,top-h*.55)
    cont=[pcyl(cd,h-1.5,x,0,cl) for x in xs]
else:
    house=house-[pcyl(cd+.8,h*.6,x,0,top-h*.6) for x in xs]
    cont=[Pos(x,0,0)*tube(cd+.7,cd,h*.6-.3,top-h*.6) for x in xs]
return Compound(children=[paint(house,YELLOW,'housing'),many(cont,GOLD,'contacts'),many([pcyl(cd*1.3,cl+1,x,0,0) for x in xs],GOLD,'solder cups')])""",
        sizes=[("XT30 male (approx.)", dict(width=10.2, depth=5.2, height=12, contact_diameter=2, contact_spacing=5)),
               ("XT30 female (approx.)", dict(width=10.2, depth=5.2, height=12, contact_diameter=2, contact_spacing=5, gender=2)),
               ("XT60 male", {}), ("XT60 female", dict(gender=2)),
               ("XT90 male (approx.)", dict(width=21, depth=10.9, height=20, contact_diameter=4.5, contact_spacing=10.2)),
               ("XT90 female (approx.)", dict(width=21, depth=10.9, height=20, contact_diameter=4.5, contact_spacing=10.2, gender=2))],
        mates="Male mates the female of the same size (chamfered sides together); solder cups take battery / ESC leads (XT30 16 AWG, XT60 12 AWG, XT90 10 AWG)"),
    "dc_barrel_jack": dict(title="DC barrel jack (PCB)", category="Connectors & wiring", color=BLACK, metallic=0, density=2000, multi=True,
        summary="DC-005 right-angle PCB power jack for 5.5 × 2.1 mm plugs, 14 × 9 × 11 mm, socket opens along +X, 3 solder tabs",
        params=[("width", "Body length", 14, 7, 25, "mm"), ("depth", "Body width", 9, 5, 15, "mm"), ("height", "Body height", 11, 5, 16, "mm"),
                ("socket_diameter", "Socket opening", 6.4, 2.5, 9, "mm"), ("pin_diameter", "Centre pin diameter", 2, .6, 3, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']; sd=p['socket_diameter']; cp=p['pin_diameter']; pl=3.5; zc=pl+h*.59
body=box(w,d,h,0,0,pl)-xcyl(sd,w,1,0,zc)
return Compound(children=[paint(body,BLACK,'body'),paint(xcyl(cp,w-4,1,0,zc),SILVER,'centre pin'),
    many([box(3,.4,pl+.5,x,y,0) for x,y in ((-w*.35,0),(w*.1,0),(-w*.1,d/2-.8))],SILVER,'solder tabs')])""",
        sizes=[("DC-005, 5.5 × 2.1 mm", {}), ("DC-005, 5.5 × 2.5 mm", dict(pin_diameter=2.5)),
               ("3.5 × 1.35 mm (approx.)", dict(width=10, depth=7, height=8, socket_diameter=3.8, pin_diameter=1.35)),
               ("2.5 × 0.7 mm (approx.)", dict(width=9, depth=6, height=7, socket_diameter=2.8, pin_diameter=.7))],
        mates="Tabs into PCB slots; the plug (OD 5.5 / ID 2.1 or 2.5) enters along +X, so the jack front sits at the board / enclosure edge"),
    "dc_panel_jack": dict(title="DC barrel jack (panel mount)", category="Connectors & wiring", color=SILVER, metallic=.5, density=4000, multi=True,
        summary="Panel-mount DC socket for 5.5 × 2.1 mm plugs, M8 threaded body with nut and front flange, solder lugs behind (DC-022 class)",
        params=[("diameter", "Thread diameter (M)", 8, 6, 14, "mm"), ("bushing_length", "Thread length", 9, 5, 15, "mm"),
                ("socket_diameter", "Socket opening", 5.8, 2.5, 9, "mm"), ("pin_diameter", "Centre pin diameter", 2, .6, 3, "mm")],
        build="""D=p['diameter']; bl=p['bushing_length']; sd=p['socket_diameter']; cp=p['pin_diameter']; lz=6; bz=lz+3
bush=pcyl(D,bl,z=bz)-pcyl(sd,bl-1.5,z=bz+1.5)
return Compound(children=[many([box(2,.4,lz+1,x,y,0) for x,y in ((0,D*.3),(-D*.3,-D*.2),(D*.3,-D*.2))],SILVER,'solder lugs'),
    paint(pcyl(D+2,3,z=lz),BLACK,'insulator'),paint(bush,SILVER,'threaded body'),paint(pcyl(cp,bl-2,z=bz+1.5),SILVER,'centre pin'),
    paint(hexagon(D*1.45,2,bz+1),SILVER,'nut'),paint(tube(D+3,sd,1.2,bz+bl-1.2),SILVER,'front flange')])""",
        sizes=[("M8, 5.5 × 2.1 mm (approx.)", {}), ("M11, 5.5 × 2.1 mm (DC-022B, approx.)", dict(diameter=11, bushing_length=10, socket_diameter=6.4)),
               ("M12, 5.5 × 2.5 mm (approx.)", dict(diameter=12, bushing_length=12, socket_diameter=6.4, pin_diameter=2.5))],
        mates="Threaded body (diameter) passes a panel hole of that size and is clamped by the nut; plug enters from above"),
    "screw_terminal": dict(title="PCB screw terminal block", category="Connectors & wiring", color=TERM_BLUE, metallic=0, density=3800, multi=True,
        summary="KF301 / DG301 PCB screw terminal, 5.08 mm pitch, 7.6 deep × 10 mm high, wire entries face -Y, 2-3 poles (stackable)",
        note="Rated ~16 A 300 V, 26-12 AWG wire; colour 1 blue, 2 green",
        params=[("poles", "Poles", 2, 1, 12, "count"), ("pitch", "Pitch", 5.08, 2.54, 7.62, "mm"), ("depth", "Body depth", 7.6, 5, 12, "mm"),
                ("height", "Body height", 10, 6, 15, "mm"), ("pin_length", "Pin length", 3.5, 2, 5, "mm"), ("colour", "Colour (1 blue, 2 green)", 1, 1, 2, "count")],
        build="""n=p['poles']; pt=p['pitch']; dep=p['depth']; pl=p['pin_length']
parts=terminal(n,0,0,pl,0,pt,dep,p['height'],TERM_BLUE if p['colour']<1.5 else GREEN)
return Compound(children=parts+[many(grid(Box(.8,.8,pl+.5,align=AMIN),n,1,pt,1,0,dep*.12,0),SILVER,'pins')])""",
        sizes=[("KF301-2P 5.08 mm", {}), ("KF301-3P 5.08 mm", dict(poles=3)), ("4P 5.08 mm (2 × 2P stacked)", dict(poles=4)),
               ("6P 5.08 mm (stacked)", dict(poles=6)), ("MKDS 4P 5.08 mm green (approx.)", dict(poles=4, colour=2, depth=8, height=9)),
               ("KF350-2P 3.5 mm (approx.)", dict(pitch=3.5, depth=7, height=8.5)), ("2.54 mm 3P (approx.)", dict(poles=3, pitch=2.54, depth=6, height=7))],
        mates="Pins at the pitch into Ø1.3 mm PCB holes; wires enter from -Y and clamp under the top screws"),
    "usb_breakout": dict(title="USB connector breakout", category="Connectors & wiring", color=PCB_BLACK, metallic=0, density=1800, multi=True,
        summary="USB socket on a small breakout board with a 0.1 in header (VBUS D- D+ GND …); USB-C, micro-B, USB-A and mini-B",
        note="Connector: 1 USB-C, 2 micro-B, 3 USB-A, 4 mini-B; the cable plugs in along +Y; header pins point down",
        params=[("connector", "Connector (1-4)", 1, 1, 4, "count"), ("width", "Board length", 15, 10, 30, "mm"), ("depth", "Board width", 12, 8, 25, "mm"),
                ("height", "Board thickness", 1.6, .8, 1.6, "mm"), ("pins", "Header pins", 6, 4, 8, "count"), ("pin_length", "Pin length below (0 = no header)", 6, 0, 10, "mm")],
        build="""k=int(round(p['connector'])); w=p['width']; d=p['depth']
parts,z=breakout(w,d,p['height'],PCB_BLACK if k==1 else PCB_BLUE,p['pins'],p['pin_length'])
L=[7.3,5.6,14,9.2][k-1]
parts.append(usb(k,0,d/2-L/2+1,z,90))
return Compound(children=parts)""",
        sizes=[("USB-C, 6 pin (approx.)", {}), ("Micro-B, 5 pin (approx.)", dict(connector=2, width=14, pins=5)),
               ("Mini-B, 5 pin (approx.)", dict(connector=4, width=18, depth=13, pins=5)),
               ("USB-A female, 4 pin (approx.)", dict(connector=3, width=20, depth=17, pins=4))],
        mates="Header 0.1 in into a breadboard or PCB; the connector lip overhangs the +Y edge by 1 mm for an enclosure cut-out"),
    "wago_lever_connector": dict(title="Lever splicing connector (WAGO 221)", category="Connectors & wiring", color=(.80, .82, .84), metallic=0, density=2300, multi=True,
        summary="WAGO 221-413 style 3-conductor lever connector, 18.8 × 18.3 × 8.2 mm, clear housing, orange levers, 0.2-4 mm² wire, 11 mm strip",
        params=[("poles", "Conductors", 3, 2, 5, "count"), ("pole_pitch", "Conductor pitch", 5.6, 4, 9, "mm"), ("depth", "Length", 18.3, 12, 30, "mm"),
                ("height", "Height", 8.2, 5, 14, "mm"), ("entry_diameter", "Wire entry diameter", 3.5, 1.5, 6, "mm")],
        build="""n=int(round(p['poles'])); pp=p['pole_pitch']; d=p['depth']; h=p['height']; ed=p['entry_diameter']; w=n*pp+2
xs=[(i-(n-1)/2)*pp for i in range(n)]
body=rbox(w,d,h*.75,.8)-[ycyl(ed,10,x,-d/2+4,h*.36) for x in xs]
levers=[Pos(x,d*.05,h*.75)*Rot(-8,0,0)*Box(pp*.8,d*.62,h*.22,align=AMIN) for x in xs]
return Compound(children=[paint(body,(.80,.82,.84),'housing'),many(levers,ORANGE,'levers')])""",
        sizes=[("221-412 (2 conductor)", dict(poles=2)), ("221-413 (3 conductor)", {}), ("221-415 (5 conductor)", dict(poles=5))],
        mates="Stripped wires (11 mm) push into the -Y entries with the levers up; mounts on a WAGO carrier or adhesive pad"),
    "wire_segment": dict(title="Hook-up wire", category="Connectors & wiring", color=RED, metallic=0, density=3500, multi=True,
        summary="Straight stranded hook-up wire along Y, 22 AWG (Ø0.64 mm copper, ~Ø1.6 mm PVC), 100 mm long with 5 mm stripped ends",
        note="Colour: 1 red, 2 black, 3 blue, 4 yellow, 5 green, 6 white, 7 orange; copper Ø = 0.127 × 92^((36-AWG)/39); density is a copper/PVC average",
        params=[("awg", "Gauge (AWG)", 22, 8, 30, "count"), ("length", "Length", 100, 10, 1000, "mm"), ("strip_length", "Stripped length each end", 5, 0, 20, "mm"),
                ("colour", "Colour (1-7)", 1, 1, 7, "count")],
        build="""awg=p['awg']; L=p['length']; sl=p['strip_length']; c=int(round(p['colour']))
cd=.127*92**((36-awg)/39); od=cd+2*(.25+.03*(30-awg))
rgb=[RED,BLACK,(.15,.35,.95),YELLOW,GREEN,WHITE,ORANGE][c-1]
parts=[paint(ycyl(od,L-2*sl,0,0,od/2),rgb,'insulation')]
if sl>0:
    parts.append(many([ycyl(cd,sl,0,sy*(L/2-sl/2),od/2) for sy in (-1,1)],COPPER,'conductor'))
return Compound(children=parts)""",
        sizes=[("30 AWG wire-wrap", dict(awg=30, colour=3)), ("26 AWG", dict(awg=26, colour=4)), ("24 AWG", dict(awg=24, colour=5)),
               ("22 AWG red", {}), ("22 AWG black", dict(colour=2)), ("20 AWG", dict(awg=20, colour=6)), ("18 AWG", dict(awg=18, colour=1)),
               ("16 AWG", dict(awg=16, colour=2, strip_length=6)), ("14 AWG silicone", dict(awg=14, colour=1, strip_length=7)),
               ("12 AWG battery lead", dict(awg=12, colour=2, length=150, strip_length=8)), ("10 AWG", dict(awg=10, colour=1, length=150, strip_length=8))],
        mates="Stripped ends solder into cups or pads, or clamp in screw / lever terminals; insulation OD decides heat-shrink and grommet size"),
    "perfboard": dict(title="Perfboard / stripboard", category="Connectors & wiring", color=PCB_GREEN, metallic=0, density=1850, multi=True,
        summary="Prototype board on a 2.54 mm grid, 50 × 70 mm double-sided FR4 with copper pads (style 1) or phenolic stripboard with copper strips (style 2)",
        note="Copper pads are drawn as one plate divided by grid lines (holes not modelled)",
        params=[("width", "Length", 50, 15, 160, "mm"), ("depth", "Width", 70, 15, 240, "mm"), ("height", "Thickness", 1.6, 1, 2.4, "mm"),
                ("style", "Style (1 pads, 2 strips)", 1, 1, 2, "count")],
        build="""w=p['width']; d=p['depth']; t=p['height']; strips=p['style']>1.5; nx=int((w-4)/2.54); ny=int((d-4)/2.54); ax=nx*2.54; ay=ny*2.54
parts=[pcb(w,d,t,(.62,.42,.22) if strips else PCB_GREEN,(),0,.5)]
if strips:
    parts.append(many(grid(Box(ax,2.0,.05,align=AMIN),1,ny,1,2.54,0,0,t),COPPER,'copper strips'))
else:
    parts+=[blk(ax,ay,.04,0,0,t,COPPER,'pads'),many(grid(Box(ax,.6,.05,align=AMIN),1,ny+1,1,2.54,0,0,t)+grid(Box(.6,ay,.05,align=AMIN),nx+1,1,2.54,1,0,0,t),PCB_GREEN,'pad gaps')]
return Compound(children=parts)""",
        sizes=[("20 × 80 mm", dict(width=20, depth=80)), ("30 × 70 mm", dict(width=30, depth=70)), ("40 × 60 mm", dict(width=40, depth=60)),
               ("50 × 70 mm", {}), ("70 × 90 mm", dict(width=70, depth=90)), ("90 × 150 mm", dict(width=90, depth=150)),
               ("Stripboard 64 × 95 mm", dict(width=64, depth=95, style=2)), ("Stripboard 100 × 160 mm (Eurocard)", dict(width=100, depth=160, style=2))],
        mates="Through-hole parts at 2.54 mm pitch solder into the grid; mount on M3 standoffs (drill holes at the corners) or slide into card guides"),
})

# ------------------------------------------------------------------ power & batteries
_DCDC_PARAMS = [("width", "Board length", 43, 12, 70, "mm"), ("depth", "Board width", 21, 8, 40, "mm"), ("height", "Board thickness", 1.6, .8, 1.6, "mm"),
                ("cap_diameter", "Electrolytic cap diameter (0 = none)", 8, 0, 13, "mm"), ("cap_height", "Electrolytic cap height", 11, 4, 20, "mm"),
                ("inductor_size", "Inductor size", 12, 3, 22, "mm"), ("inductor_height", "Inductor height", 7, 1.5, 14, "mm"),
                ("hole_diameter", "Mounting hole diameter (0 = none)", 3, 0, 3.4, "mm")]


def _dcdc_params(**defaults):
    return [(n, l, defaults.get(n, d), lo, hi, u) for n, l, d, lo, hi, u in _DCDC_PARAMS]


_DCDC = """w=p['width']; d=p['depth']; t=p['height']; cdm=p['cap_diameter']; L=p['inductor_size']; hd=p['hole_diameter']; s=min(1,d/21)
holes=[(-w/2+hd/2+1.5,d/2-hd/2-1.5),(w/2-hd/2-1.5,-d/2+hd/2+1.5)] if hd>0 else ()
parts=[pcb(w,d,t,PCB_BLUE,holes,hd,.6)]
if cdm>0:
    for x in (-w/2+cdm/2+3.5,w/2-cdm/2-3.5):
        parts+=ecap(cdm,p['cap_height'],x,d*.15,t)
parts+=[blk(L,L,p['inductor_height'],w*.08,d*.12,t,DARK,'inductor'),blk(d*.45,d*.4,min(4.5,d*.2),-w*.17,-d*.28,t,CHIP,'regulator'),
        blk(d*.2,d*.15,min(2.2,d*.1),-w*.17+d*.38,-d*.28,t,CHIP,'diode')]
parts+=trimpot(w*.25,-d*.3,t,0,s)
parts.append(many([box(2.5,2.5,.05,sx*(w/2-1.6),sy*d*.2,t) for sx in (-1,1) for sy in (-1,1)],SILVER,'IN / OUT pads'))
return Compound(children=parts)"""

CATALOG.update({
    "li_ion_cell": dict(title="Li-ion cylindrical cell", category="Power & batteries", color=(.15, .30, .75), metallic=.2, density=2800, multi=True,
        summary="Cylindrical lithium-ion cell, 21700 size (Ø21.1 × 70.15 mm, ~70 g, 3.6 V 4-5 Ah), positive button up; 10440 to 32700 presets",
        note="Sizes are DDLLL (diameter, length in 0.1 mm); sleeve colour 1 blue, 2 teal, 3 red, 4 black, 5 purple, 6 pink; protected cells are ~2-3 mm longer",
        params=[("diameter", "Diameter", 21.1, 8, 35, "mm"), ("height", "Length", 70.15, 25, 80, "mm"), ("colour", "Sleeve colour (1-6)", 1, 1, 6, "count")],
        build="""D=p['diameter']; H=p['height']; c=int(round(p['colour'])); bt=min(1,H*.015)
rgb=[(.15,.30,.75),(0,.52,.58),(.75,.12,.12),(.12,.12,.13),(.40,.16,.58),(.90,.45,.60)][c-1]
return Compound(children=[paint(pcyl(D-.6,.2),STEEL,'negative can'),paint(pcyl(D,H-bt-.4,z=.2),rgb,'sleeve'),paint(pcyl(D-1,.2,z=H-bt-.2),STEEL,'top cap'),
    paint(tube(D-1.2,D*.45,.05,H-bt),WHITE,'insulator ring'),paint(pcyl(D*.4,bt,z=H-bt),STEEL,'positive button')])""",
        sizes=[("10440 (AAA size)", dict(diameter=10, height=44)), ("14500 (AA size)", dict(diameter=14, height=50)), ("16340 (CR123A size)", dict(diameter=16, height=34)),
               ("18350", dict(diameter=18, height=35)), ("18650", dict(diameter=18.4, height=65.2)), ("20700", dict(diameter=20, height=70)), ("21700", {}),
               ("26650", dict(diameter=26.2, height=65.4)), ("32700 (LiFePO4)", dict(diameter=32.2, height=70.5, colour=2))],
        mates="Diameter fits a holder, tube or 3D-printed cradle of that bore (+0.3-0.5 mm); spot-welded nickel strip or holder springs on the ends"),
    "alkaline_cell": dict(title="Alkaline / NiMH cell", category="Power & batteries", color=(.12, .12, .13), metallic=.3, density=2800, multi=True,
        summary="Standard dry cell, AA (Ø14.5 × 50.5 mm, 23 g, 1.5 V) with the positive nub up; AAAA to D, N and 23A presets",
        note="Colour 1 black / copper top, 2 silver, 3 green (NiMH rechargeable, 1.2 V)",
        params=[("diameter", "Diameter", 14.5, 7, 35, "mm"), ("height", "Length incl. nub", 50.5, 20, 65, "mm"), ("colour", "Colour (1-3)", 1, 1, 3, "count")],
        build="""D=p['diameter']; H=p['height']; c=int(round(p['colour'])); nh=min(1.5,H*.025); bh=H-nh
main=[(.12,.12,.13),SILVER,(.10,.55,.30)][c-1]
parts=[paint(pcyl(D-.8,.2),STEEL,'negative end'),paint(pcyl(D*.38,nh,z=bh),STEEL,'positive nub')]
if c==1:
    parts+=[paint(pcyl(D,bh*.72-.2,z=.2),main,'sleeve'),paint(pcyl(D,bh*.28,z=bh*.72),COPPER,'copper top')]
else:
    parts.append(paint(pcyl(D,bh-.2,z=.2),main,'sleeve'))
return Compound(children=parts)""",
        sizes=[("AAAA (LR61)", dict(diameter=8.3, height=42.5)), ("AAA (LR03)", dict(diameter=10.5, height=44.5)), ("AA (LR6)", {}),
               ("AA NiMH", dict(colour=3)), ("C (LR14)", dict(diameter=26.2, height=50)), ("D (LR20)", dict(diameter=34.2, height=61.5)),
               ("N (LR1)", dict(diameter=12, height=30.2, colour=2)), ("23A (12 V)", dict(diameter=10.3, height=28.5, colour=2))],
        mates="Diameter and length fit a battery holder of the same size (spring on the negative end)"),
    "battery_9v": dict(title="9 V battery (PP3)", category="Power & batteries", color=(.12, .12, .13), metallic=.2, density=2100, multi=True,
        summary="PP3 / 6LR61 9 V battery, 26.5 × 17.5 × 48.5 mm (~45 g), snap terminals on top 12.7 mm apart (round +, hexagonal -)",
        note="Colour 1 black / copper, 2 blue / silver (lithium), 3 green / white (NiMH 8.4 V)",
        params=[("width", "Width", 26.5, 20, 30, "mm"), ("depth", "Depth", 17.5, 14, 20, "mm"), ("height", "Height incl. terminals", 48.5, 40, 52, "mm"),
                ("colour", "Colour (1-3)", 1, 1, 3, "count")],
        build="""w=p['width']; d=p['depth']; H=p['height']; c=int(round(p['colour'])); bh=H-2.1
main=[(.12,.12,.13),(.15,.30,.75),(.10,.55,.30)][c-1]; band=[COPPER,SILVER,WHITE][c-1]
neg=Pos(6.35,0,0)*(hexagon(8.2,2.1,bh)-pcyl(5.9,2.1,0,0,bh+.4))
return Compound(children=[paint(rbox(w,d,bh-1.5,2),main,'sleeve'),paint(rbox(w,d,1.5,2,0,0,bh-1.5),band,'top band'),
    paint(pcyl(5.8,2.1,-6.35,0,bh),SILVER,'positive snap'),paint(neg,SILVER,'negative snap')])""",
        sizes=[("PP3 alkaline (6LR61)", {}), ("PP3 lithium", dict(colour=2)), ("PP3 NiMH 8.4 V", dict(colour=3))],
        mates="Snap clip on the terminals (12.7 mm spacing); fits a 26.5 × 17.5 mm battery box or clip"),
    "coin_cell": dict(title="Coin cell", category="Power & batteries", color=STAINLESS, metallic=.8, density=2900, multi=True,
        summary="Lithium coin cell, CR2032 (Ø20 × 3.2 mm, 3 g, 3 V 220 mAh), positive face up; CR1220 to CR2477 and LR44 presets",
        note="Name = CR + diameter (mm) + thickness (0.1 mm)",
        params=[("diameter", "Diameter", 20, 5, 30, "mm"), ("height", "Thickness", 3.2, 1, 8, "mm")],
        build="""D=p['diameter']; h=p['height']
return Compound(children=[paint(pcyl(D*.8,h*.15),STAINLESS,'negative cap'),paint(tube(D-.3,D*.8,h*.15),DARK,'gasket'),paint(pcyl(D,h*.85,z=h*.15),STAINLESS,'positive can'),
    many([box(D*.25,D*.05,.02,0,0,h),box(D*.05,D*.25,.02,0,0,h)],DARK,'plus mark')])""",
        sizes=[("CR1220", dict(diameter=12.5, height=2)), ("CR1632", dict(diameter=16, height=3.2)), ("CR2016", dict(height=1.6)), ("CR2025", dict(height=2.5)),
               ("CR2032", {}), ("CR2450", dict(diameter=24.5, height=5)), ("LR44 / AG13", dict(diameter=11.6, height=5.4)), ("CR2477", dict(diameter=24.5, height=7.7))],
        mates="Drops into a coin-cell holder whose pocket (inner_diameter) is the cell diameter + 0.4 mm"),
    "coin_cell_holder": dict(title="Coin cell holder (PCB)", category="Power & batteries", color=BLACK, metallic=0, density=2000, multi=True,
        summary="Through-hole CR2032 holder: Ø20.4 mm pocket open at -Y for sliding the cell in, spring clip (+) over the top, 2 pins",
        params=[("inner_diameter", "Pocket diameter", 20.4, 6, 26, "mm"), ("cell_height", "Cell thickness", 3.2, 1, 8, "mm"), ("height", "Wall height", 4.4, 2, 10, "mm")],
        build="""idd=p['inner_diameter']; ch=p['cell_height']; h=p['height']; od=idd+3; pl=3
wall=tube(od,idd,h-1,pl+1)-box(idd*.7,od,h,0,-od/2,pl+.9)
clip=box(6,od*.62,.3,0,od/2-od*.31,pl+1+ch)+box(6,.3,ch+1.3,0,od/2+.15,pl)
return Compound(children=[paint(pcyl(od,1,z=pl)+wall,BLACK,'holder'),paint(pcyl(idd*.35,.3,z=pl+1),GOLD,'negative contact'),paint(clip,SILVER,'positive clip'),
    many([box(.8,.4,pl+.5,0,od/2+.15,0),box(.8,.4,pl+1,0,-idd*.15,0)],SILVER,'pins')])""",
        sizes=[("CR1220", dict(inner_diameter=12.9, cell_height=2, height=3.4)), ("CR1632", dict(inner_diameter=16.4, height=4.4)),
               ("CR2025", dict(cell_height=2.5)), ("CR2032", {}), ("CR2450", dict(inner_diameter=24.9, cell_height=5, height=6.2))],
        mates="Pocket (inner_diameter) takes the coin cell of that diameter; 2 pins into PCB holes"),
    "battery_holder_18650": dict(title="Cylindrical cell holder (18650)", category="Power & batteries", color=BLACK, metallic=0, density=1000, multi=True,
        summary="Open-top holder for 1-4 18650 cells side by side, 77 mm long, 21 mm per cell, spring (-) and flat (+) contacts; 21700 and 26650 presets",
        note="Cells lie along X with + towards +X; set cells_fitted = 1 to show the cells in place",
        params=[("cells", "Cells", 1, 1, 4, "count"), ("cell_diameter", "Cell diameter", 18.4, 10, 33, "mm"), ("cell_length", "Cell length", 65.2, 30, 75, "mm"),
                ("width", "Holder length", 77, 40, 90, "mm"), ("cell_pitch", "Cell pitch", 21, 11, 36, "mm"), ("cells_fitted", "Cells fitted (0/1)", 0, 0, 1, "count")],
        build="""n=int(round(p['cells'])); cd=p['cell_diameter']; cl=p['cell_length']; w=p['width']; pt=p['cell_pitch']; base=1.2; dd=n*pt+1.5; h=base+cd+.8; zc=base+cd/2
ys=[(i-(n-1)/2)*pt for i in range(n)]
body=box(w,dd,h)-[xcyl(cd+.4,w-5,0,y,zc) for y in ys]-box(w-5,dd+1,h,0,0,base+cd*.62)
x0=w/2-2.9-cl; sl=max(.5,x0+w/2-2.5)
parts=[paint(body,BLACK,'holder'),many([xcyl(cd*.55,sl,-w/2+2.5+sl/2,y,zc) for y in ys],STEEL,'springs'),
       many([box(.4,cd*.55,cd*.55,w/2-2.7,y,zc-cd*.275) for y in ys],STEEL,'contacts')]
if p['cells_fitted']>.5:
    parts.append(many([xcyl(cd-.2,cl,x0+cl/2,y,zc) for y in ys],(.15,.30,.75),'cells'))
return Compound(children=parts)""",
        sizes=[("1 × 18650", {}), ("2 × 18650", dict(cells=2, cell_pitch=20.5)), ("2 × 18650 with cells", dict(cells=2, cell_pitch=20.5, cells_fitted=1)),
               ("3 × 18650", dict(cells=3, cell_pitch=20.5)), ("4 × 18650", dict(cells=4, cell_pitch=20.5)),
               ("1 × 21700 (approx.)", dict(cell_diameter=21.2, cell_length=70.2, width=82, cell_pitch=23.5)),
               ("1 × 26650 (approx.)", dict(cell_diameter=26.3, cell_length=65.5, width=78, cell_pitch=28.5))],
        mates="Screw or tape the flat base down (2 × M3 countersunk through the floor); cells drop in from above; red/black leads from the end contacts"),
    "buck_converter": dict(title="Buck converter module", category="Power & batteries", color=PCB_BLUE, metallic=0, density=2500, multi=True,
        summary="LM2596S step-down module, 43 × 21 mm: 4.5-40 V in, 1.25-37 V / 3 A out set by the blue multi-turn pot; IN pads -X, OUT pads +X",
        params=_dcdc_params(), build=_DCDC,
        sizes=[("Mini-360 (17 × 11, 1.8 A)", dict(width=17, depth=11.2, cap_diameter=0, inductor_size=4.5, inductor_height=3, hole_diameter=0)),
               ("MP1584EN (22 × 17, 3 A)", dict(width=22, depth=17, cap_diameter=0, inductor_size=5.5, inductor_height=4, hole_diameter=0)),
               ("LM2596S (43 × 21, 3 A)", {}),
               ("XL4015 (51 × 26, 5 A, approx.)", dict(width=51, depth=26.3, cap_diameter=10, cap_height=13, inductor_size=16, inductor_height=9))],
        mates="Solder wires to the IN/OUT pads or pins; M3 standoffs in the two diagonal holes; leave the pot reachable"),
    "boost_converter": dict(title="Boost converter module", category="Power & batteries", color=PCB_BLUE, metallic=0, density=1500, multi=True,
        summary="MT3608 step-up module, 36 × 17 mm: 2-24 V in, up to 28 V / 2 A out set by the blue multi-turn pot; IN pads -X, OUT pads +X",
        params=_dcdc_params(width=36, depth=17, cap_diameter=0, inductor_size=6, inductor_height=3.5, hole_diameter=0), build=_DCDC,
        sizes=[("MT3608 (36 × 17, 2 A)", {}), ("SX1308 mini (23 × 16, approx.)", dict(width=23, depth=16, inductor_size=4.5, inductor_height=3)),
               ("XL6009 (43 × 21, 4 A)", dict(width=43, depth=21, cap_diameter=8, cap_height=11, inductor_size=12, inductor_height=7, hole_diameter=3)),
               ("XL6009 buck-boost (48 × 25, approx.)", dict(width=48, depth=25, cap_diameter=8, cap_height=11, inductor_size=12, inductor_height=7, hole_diameter=3))],
        mates="Solder wires to the IN/OUT pads or pins; small modules sit on double-sided tape; leave the pot reachable"),
    "bms_board": dict(title="Li-ion BMS / protection board", category="Power & batteries", color=PCB_GREEN, metallic=0, density=3400, multi=True,
        summary="Series Li-ion protection board (3S 20 A, 56 × 21 mm): MOSFET bank, protection IC, B-/P-/P+ power pads, JST XH balance header",
        note="Protects over-charge (4.25 V/cell), over-discharge (2.5-2.8 V/cell), over-current and short circuit; series 1 = single-cell DW01 strip",
        params=[("series", "Cells in series (S)", 3, 1, 6, "count"), ("width", "Board length", 56, 20, 100, "mm"), ("depth", "Board width", 21, 4, 70, "mm"),
                ("height", "Board thickness", 1.6, .8, 2, "mm"), ("mosfets", "MOSFETs", 6, 1, 16, "count")],
        build="""n=int(round(p['series'])); w=p['width']; d=p['depth']; t=p['height']; f=int(round(p['mosfets'])); fs=min(5,d*.4)
cols=max(1,(f+1)//2); rows=1 if f<2 else 2
parts=[pcb(w,d,t,PCB_GREEN,(),0,.6),many(grid(Box(fs,fs*1.2,min(1.6,fs*.4),align=AMIN),cols,rows,fs+1.5,fs*1.2+1.5,w*.12,0,t),CHIP,'MOSFETs'),
       blk(min(5,d*.4),min(4,d*.3),1.2,-w*.3,d*.2,t,CHIP,'protection IC'),many([box(4,min(4,d*.22),.1,w/2-2.5,y,t) for y in (-d*.3,0,d*.3)],SILVER,'power pads')]
if n>=2:
    hl=(n+1)*2.5+2.4
    parts+=[blk(hl,5.75,7,-w/2+hl/2+1,-d/2+2.9,t,NATURAL,'balance header')]
return Compound(children=parts)""",
        sizes=[("1S 3 A (DW01, approx.)", dict(series=1, width=40, depth=6, height=1, mosfets=1)), ("2S 10 A (approx.)", dict(series=2, width=45, depth=16, mosfets=4)),
               ("3S 20 A (approx.)", {}), ("4S 30 A (approx.)", dict(series=4, width=60, depth=45, mosfets=8)),
               ("6S 40 A (approx.)", dict(series=6, width=80, depth=50, mosfets=12))],
        mates="B- to pack negative, balance header (XH, S+1 pins) to the cell taps, P-/P+ to the load; sits flat on the pack under heat-shrink"),
    "tp4056_charger": dict(title="TP4056 Li-ion charger module", category="Power & batteries", color=PCB_BLUE, metallic=0, density=3200, multi=True,
        summary="1S Li-ion charger, 26 × 17.5 mm, micro-USB in, 1 A CC/CV to 4.2 V, with DW01 + 8205A protection (B+/B- and OUT+/OUT- pads)",
        note="Connector 1 USB-C, 2 micro-USB (cable along -X); red LED charging, blue done; change R_PROG for lower current",
        params=[("width", "Board length", 26, 18, 35, "mm"), ("depth", "Board width", 17.5, 12, 25, "mm"), ("height", "Board thickness", 1.2, .8, 1.6, "mm"),
                ("connector", "Connector (1 USB-C, 2 micro)", 2, 1, 2, "count"), ("protection", "Protection (0/1)", 1, 0, 1, "count")],
        build="""w=p['width']; d=p['depth']; t=p['height']; k=int(round(p['connector'])); pr=p['protection']>.5; L=[7.3,5.6][k-1]
parts=[pcb(w,d,t,PCB_BLUE,(),0,.5),usb(k,-w/2+L/2-1,0,t,180),blk(5,6.2,1.6,-w*.02,d*.1,t,CHIP,'TP4056'),
       led_smd(-w*.08,-d*.32,t,RED),led_smd(w*.02,-d*.32,t,(.15,.35,.95)),blk(1.6,.8,.5,-w*.02,-d*.15,t,CHIP,'R prog')]
if pr:
    parts+=[blk(3,1.6,1.1,w*.22,-d*.22,t,CHIP,'DW01'),blk(3,4.4,1.1,w*.22,d*.15,t,CHIP,'8205A')]
ys=(d/2-2,-(d/2-2),d/2-6.5,-(d/2-6.5)) if pr else (d/2-2,-(d/2-2))
parts.append(many([box(2.5,2.5,.06,w/2-1.25,y,t) for y in ys]+[box(2.5,2.5,.06,-w/2+1.25,y,t) for y in (d/2-2,-(d/2-2))],SILVER,'pads'))
return Compound(children=parts)""",
        sizes=[("Micro-USB, with protection", {}), ("Micro-USB, charger only (approx.)", dict(width=25, depth=19, protection=0)),
               ("USB-C, with protection (approx.)", dict(width=28, connector=1)), ("USB-C, charger only (approx.)", dict(width=25, depth=19, connector=1, protection=0))],
        mates="Cable plugs in along -X; B+/B- solder to the cell, OUT+/OUT- to the load; double-sided tape or a printed slot"),
    "lipo_pouch": dict(title="LiPo pouch cell (1S)", category="Power & batteries", color=(.80, .80, .82), metallic=.4, density=2300, multi=True,
        summary="Single-cell 3.7 V lithium-polymer pouch, 603450 size (6 × 34 × 50 mm, ~1200 mAh), protection PCB under yellow tape, leads with a JST PH plug",
        note="Name = thickness (0.1 mm) + width + length; allow ~10 % thickness swell in the pocket",
        params=[("width", "Width", 34, 8, 80, "mm"), ("length", "Length (incl. PCM)", 50, 12, 120, "mm"), ("height", "Thickness", 6, 1.5, 15, "mm"),
                ("lead_length", "Lead length (0 = none)", 50, 0, 150, "mm"), ("plug", "JST PH plug (0/1)", 1, 0, 1, "count")],
        build="""w=p['width']; L=p['length']; t=p['height']; ll=p['lead_length']; pc=min(5,L*.12)
parts=[paint(rbox(w,L-pc,t,1.5,0,-pc/2,0),(.80,.80,.82),'pouch'),blk(w*.9,pc,min(t,3),0,L/2-pc/2,0,YELLOW,'protection PCB (tape)')]
if ll>0:
    parts+=[paint(ycyl(1.1,ll,-1,L/2+ll/2,.8),RED,'red lead'),paint(ycyl(1.1,ll,1,L/2+ll/2,.8),BLACK,'black lead')]
    if p['plug']>.5:
        parts.append(blk(6,4.5,3,0,L/2+ll+2.25,0,NATURAL,'JST PH plug'))
return Compound(children=parts)""",
        sizes=[("402030 (~200 mAh)", dict(width=20, length=30, height=4)), ("502030 (~250 mAh)", dict(width=20, length=30, height=5)),
               ("503035 (~500 mAh)", dict(width=30, length=35, height=5)), ("523450 (~1000 mAh)", dict(height=5.2)), ("603450 (~1200 mAh)", {}),
               ("103450 (~1800 mAh)", dict(height=10)), ("803860 (~2000 mAh)", dict(width=38, length=60, height=8))],
        mates="Lies in a pocket width × length × (thickness + 10 %); the JST PH 2.0 plug mates a PH header on the charger / board"),
})


_LABELS = {k: {n: label for n, label, *_ in s["params"]} for k, s in CATALOG.items()}
_COUNTS = {k: [n for n, _, _, _, _, u in s["params"] if u == "count"] for k, s in CATALOG.items()}
_SERVOS = ("micro_servo", "standard_servo", "continuous_servo")
_DEVBOARDS = {"arduino_nano": None, "esp32_devkitc": None, "nodemcu_esp8266": None, "stm32_bluepill": None,
              "teensy_4": 15.24, "raspberry_pi_pico": 17.78, "stepstick_driver": 12.7}


def _need(ok, message):
    if not ok:
        raise ValueError(message)


def validate(kind, v):
    """Reject dimension combinations that would build a broken or physically impossible part."""
    if kind not in CATALOG:
        return
    for n in _COUNTS[kind]:
        _need(abs(v[n] - round(v[n])) < 1e-6, f"{_LABELS[kind][n]} must be a whole number")
    g = v.get

    # ---- steppers
    if kind in ("nema_stepper", "leadscrew_stepper", "geared_stepper", "closed_loop_stepper"):
        _need(g("mount_spacing") + g("mount_hole_diameter") + 2 <= g("width"), "The mount holes must sit inside the frame (hole spacing + hole + 2 mm ≤ frame size)")
        if g("pilot_diameter"):
            _need(g("pilot_diameter") < g("mount_spacing") * 1.414 - g("mount_hole_diameter"), "The pilot boss must clear the mount holes")
            _need(g("shaft_diameter") < g("pilot_diameter"), "The shaft must be smaller than the pilot boss")
    if kind == "leadscrew_stepper" and g("nut_position") > 0:
        _need(g("nut_position") + 1.9 * g("shaft_diameter") <= g("shaft_length"), "The nut must sit on the screw (nut height + nut length ≤ screw length)")
    if kind == "geared_stepper":
        _need(g("shaft_diameter") < g("gearbox_diameter") * .45, "The output shaft must be smaller than the gearbox's bearing boss (0.45 × gearbox diameter)")
    if kind == "byj48_stepper":
        _need(g("shaft_offset") + g("shaft_diameter") / 2 + 1 <= g("body_diameter") / 2, "The shaft must sit on the can (offset + shaft radius + 1 ≤ can radius)")
        _need(g("ear_spacing") >= g("body_diameter") + 2, "The mount ears must stand outside the can")

    # ---- DC motors
    if kind == "can_motor":
        D, q, hd = g("diameter"), g("mount_spacing") / 2, g("mount_hole_diameter")
        _need(g("flat_width") <= D, "Across flats cannot exceed the can diameter")
        _need(g("shaft_diameter") + 1 <= g("boss_diameter") < g("flat_width"), "The bearing boss must be wider than the shaft and fit on the end face")
        if q > 0:
            _need(q + hd / 2 < D / 2 - .5 and q - hd / 2 > g("boss_diameter") / 2, "Face screws must sit between the bearing boss and the can edge")
    if kind == "jga25_gearmotor":
        _need(g("shaft_diameter") < g("diameter") * .28, "The shaft must be smaller than the bearing boss (0.28 × gearbox diameter)")
    if kind == "gearmotor_37mm":
        _need(g("shaft_offset") + g("diameter") * .16 <= g("diameter") / 2 - .5, "The offset shaft bushing must stay on the gearbox face")
        _need(g("shaft_diameter") < g("diameter") * .32, "The shaft must be smaller than its bushing (0.32 × gearbox diameter)")
    if kind == "vibration_motor":
        if g("coin") > .5:
            _need(g("height") <= 6, "Coin vibration motors are at most 6 mm thick")
        else:
            _need(g("weight_diameter") <= g("diameter") + 1, "The eccentric weight cannot be much wider than the motor")
    if kind == "worm_gearmotor":
        _need(g("shaft_diameter") < 10, "The output shaft must be smaller than the 10 mm boss")
    if kind == "linear_actuator":
        _need(g("rod_diameter") <= g("tube_diameter") - 2, "The rod must fit inside the tube")
        _need(g("height") - 34 - max(18, .8 * g("motor_diameter")) >= g("stroke") + 10,
              "Retracted length is too short for the stroke (about stroke + 60 mm is needed)")

    # ---- servos
    if kind in _SERVOS:
        w, span, hs, hd = g("width"), g("tab_span"), g("hole_spacing"), g("hole_diameter")
        _need(span > w, "Length over the tabs must exceed the case length")
        _need(w < hs < span - hd, "Tab holes must lie on the tabs (case length < hole spacing < tab span - hole)")
        _need(g("tab_level") + min(2.5, .2 * g("depth")) <= g("height"), "The tabs must sit within the case height")
        _need(g("shaft_diameter") < g("depth") * .9, "The output spline must fit on the case top")
    if kind == "micro_linear_servo":
        _need(g("height") >= g("stroke") + 15, "Body length must be at least stroke + 15 mm")
        _need(g("rod_diameter") + 3 <= g("width"), "The rod must be narrower than the body")
    if kind == "servo_horn":
        _need(g("inner_diameter") <= g("hub_diameter") - 1.5, "The hub must be at least 1.5 mm wider than the spline bore")
        _need(g("radius") >= g("hub_diameter") / 2 + 2, "Arm length must reach at least 2 mm past the hub")
        _need(g("height") >= g("thickness"), "Overall height cannot be less than the arm thickness")
        _need(g("hole_diameter") < .4 * g("radius"), "Arm holes are too large for the arm length")
    if kind == "bus_servo":
        _need(g("shaft_offset") < g("width") / 2, "The horn axis must lie in the half of the case nearest its end")

    # ---- brushless
    if kind == "outrunner_motor":
        _need(g("shaft_diameter") < .4 * g("bell_diameter"), "The shaft is too thick for the bell")
        _need(min(g("hole_spacing_a"), g("hole_spacing_b")) / 2 - g("mount_hole_diameter") / 2 > g("shaft_diameter") / 2 + .5,
              "Base screws must clear the shaft")
    if kind == "inrunner_motor" and g("mount_spacing") > 0:
        q, hd, D = g("mount_spacing") / 2, g("mount_hole_diameter"), g("diameter")
        _need(q + hd / 2 < D / 2 - .3 and q - hd / 2 > max(3 * g("shaft_diameter"), .25 * D) / 2,
              "Face screws must sit between the bearing boss and the can edge")
    if kind == "gimbal_motor":
        B, bore, hd = g("bell_diameter"), g("inner_diameter"), g("mount_hole_diameter")
        _need(bore + 2 < B * .84, "The hollow bore is too large for the motor")
        for n, rim in (("top_hole_circle", B / 2 - .5), ("base_hole_circle", B * .45 - .3)):
            r = g(n) / 2
            _need(r - hd / 2 > bore / 2 + .5 and r + hd / 2 < rim, f"{_LABELS[kind][n]} must lie between the bore and the rim")
    if kind == "esc_board":
        _need(3.2 * g("wire_diameter") <= g("depth") and g("wire_diameter") <= g("height") + .5, "The leads are too thick for the ESC")
    if kind == "prop_adapter":
        hd = g("hub_diameter")
        _need(hd >= g("inner_diameter") + 2.5 and g("inner_diameter") < .7 * hd, "The collet must be at least 2.5 mm wider than the shaft bore")
        _need(hd >= g("shaft_diameter") + 1, "The collet must be wider than the prop stud")
    if kind == "motor_x_mount":
        a, b, hd = g("hole_spacing_a") / 2, g("hole_spacing_b") / 2, g("mount_hole_diameter")
        _need(g("inner_diameter") / 2 < min(a, b) - hd / 2 - .5, "The centre hole must clear the motor screw holes")
        _need(g("width") / 2 - g("arm_width") / 2 > max(a, b) + hd / 2 + 3.7, "Arm span is too short: the frame holes would hit the motor pattern")

    # ---- boards
    if kind in _DEVBOARDS:
        rows = _DEVBOARDS[kind] or g("row_spacing")
        pins = 8 if kind == "stepstick_driver" else (20 if kind == "raspberry_pi_pico" else g("pins_per_side"))
        _need(pins * 2.54 <= g("width") + .5, f"{int(pins)} pins at 2.54 mm need a board at least {pins * 2.54 - .5:.1f} mm long")
        _need(rows + 2.54 <= g("depth") + .5, f"Pin rows {rows:g} mm apart need a board at least {rows + 2.04:.1f} mm wide")
    if kind == "relay_module":
        n = round(g("channels"))
        if n == 1:
            _need(g("width") >= 45 and g("depth") >= 17, "A 1-channel board needs at least 45 × 17 mm")
        else:
            _need(g("depth") >= 36 and (g("width") - 6) / n >= 16.5, "Each relay channel needs about 16.5 mm of length and the board 36 mm of width")
    if kind in ("mpu6050_imu", "vl53l0x_tof"):
        _need(g("pins") * 2.54 <= g("width") + .5, "The header is longer than the board")

    # ---- sensors
    if kind == "limit_switch":
        _need(g("hole_spacing") + g("hole_diameter") + 1 < g("width"), "Mount holes must sit inside the body")
    if kind == "pir_sensor":
        _need(g("dome_diameter") <= min(g("width") - 4 - g("mount_hole_diameter"), g("depth")), "The lens dome must fit between the mount holes")
    if kind == "rotary_encoder_module":
        _need(g("diameter") >= g("shaft_diameter") + .5, "The bushing must be wider than the shaft")
    if kind == "load_cell_bar":
        w, h, s, hd = g("width"), g("height"), g("hole_spacing"), g("hole_diameter")
        _need(w / 2 - 5 - s - hd / 2 > w * .075 + h * .28, "The inner holes run into the strain-gauge cut-out: shorten the hole spacing or lengthen the bar")
        _need(hd < g("depth") - 1, "Holes are too large for the bar width")
    if kind == "hx711_board":
        _need(6 * 2.54 <= g("depth") + .5, "The 6-pin load-cell header needs a board at least 14.7 mm wide")
    if kind == "camera_module":
        _need(g("lens_size") <= min(g("width"), g("depth")), "The lens holder is larger than the board")
    if kind == "line_follower_array":
        n, pit, s = round(g("channels")), g("sensor_pitch"), g("sensor_size")
        _need(s <= pit, "Sensors overlap: sensor length must not exceed the pitch")
        _need((n - 1) * pit + s <= g("width") and (n + 2) * 2.54 <= g("width"), "The sensors or header do not fit on the board")
    if kind == "gps_module":
        _need(g("patch_size") <= min(g("width"), g("depth")) + 1, "The patch antenna is larger than the board")

    # ---- switches & controls
    if kind == "toggle_switch":
        _need(g("diameter") <= min(g("width"), g("depth")) + 2, "The bushing cannot be much wider than the body")
    if kind == "slide_switch":
        _need(g("pins") * g("pitch") <= g("width") + .5, "The pins do not fit under the body")
    if kind == "arcade_button":
        _need(g("cap_diameter") + 2 <= g("bezel_diameter") and g("diameter") < g("bezel_diameter"),
              "The bezel must be wider than both the body and the plunger (+2 mm)")
    if kind == "panel_potentiometer":
        _need(g("diameter") >= g("shaft_diameter") + .5 and g("body_diameter") > g("diameter"), "Sizes must step down: body > bushing > shaft")
        if g("knob") > .5:
            _need(g("knob_diameter") >= g("shaft_diameter") + 3, "The knob must be wider than the shaft")
    if kind == "control_knob":
        _need(g("inner_diameter") <= g("knob_diameter") - 4, "The bore leaves no wall in the knob")
        _need(g("skirt_diameter") == 0 or g("skirt_diameter") >= g("knob_diameter") + 2, "The skirt must be 0 (none) or at least 2 mm wider than the knob")
    if kind == "slide_potentiometer":
        _need(g("travel") + 8 <= g("width"), "Body length must be at least travel + 8 mm")
    if kind == "emergency_stop":
        _need(g("head_diameter") >= g("diameter"), "The mushroom head must be at least as wide as the bushing")
        _need(g("legend_diameter") == 0 or g("legend_diameter") >= g("diameter") + 4, "The legend plate must be 0 (none) or wider than the bushing")

    # ---- LEDs & displays
    if kind == "led_round":
        _need(g("height") >= g("diameter") / 2 + 1.5, "The lens is too short for its diameter")
    if kind == "led_strip":
        _need(g("leds") * g("led_pitch") <= 1000.5, "Segments are limited to 1 m: reduce LEDs or pitch")
    if kind == "neopixel_ring":
        od, idd, n = g("outer_diameter"), g("inner_diameter"), round(g("leds"))
        _need(idd == 0 or (od - idd) / 2 >= 5.5, "The ring must be at least 5.5 mm wide for the 5 mm LEDs")
        _need(n * 5.6 <= pi * (od + idd) / 2, "Too many LEDs for the ring circumference")
    if kind == "oled_display":
        w, d, gw, gd, n = g("width"), g("depth"), g("glass_width"), g("glass_depth"), g("pins")
        if w > 2 * d:
            _need(gw <= w - 3 and gd <= d + .5 and n * 2.54 <= d + .5, "Glass and end header do not fit on the board")
        else:
            _need(gw <= w + .5 and gd <= d - 4 and n * 2.54 <= w, "Glass and header do not fit on the board (glass width ≤ board width - 4 mm)")
    if kind == "lcd_character":
        _need(g("bezel_width") <= g("width") + .5 and g("bezel_depth") <= g("depth") - 5, "The bezel must fit on the PCB, leaving 5 mm for the header row")
        _need(g("window_width") <= g("bezel_width") - 2 and g("window_depth") <= g("bezel_depth") - 2, "The window must be at least 2 mm smaller than the bezel")
        _need(g("width") >= 50.7, "The 16-pin header needs a PCB at least 50.7 mm long")
    if kind == "seven_segment_display":
        H, n = g("digit_height"), round(g("digits"))
        _need(round(g("pins")) % 2 == 0, "Pins come in two equal rows: use an even number")
        _need(g("pins") / 2 * 2.54 <= g("width") + .5, "The pin rows are longer than the body")
        _need(g("row_spacing") + 1 <= g("depth") and H <= g("depth") - 1, "Digit height and pin rows must fit in the body width")
        _need(n * .85 * H <= g("width") + 1.5, "The digits do not fit along the body")
    if kind == "tft_display":
        _need(g("glass_width") + 3.5 <= g("width") and g("glass_depth") <= g("depth") + .5, "The glass does not fit on the board beside the header")
        _need(g("pins") * 2.54 <= g("depth") + .5, "The header is longer than the board width")
    if kind == "led_matrix_8x8":
        _need(g("matrix_size") <= g("depth") + .5, "The matrix is wider than the board")
        _need(g("modules") * g("matrix_size") + 2 * g("margin") <= 300, "The chain is limited to 300 mm")

    # ---- connectors & wiring
    if kind == "pin_header_male" and g("right_angle") > .5:
        _need(round(g("rows")) == 1, "Right-angle headers are single-row here")
    if kind == "xt_connector":
        cd = g("contact_diameter")
        _need(g("contact_spacing") + 1.3 * cd + 1 <= g("width") and 1.3 * cd + 1 <= g("depth"), "The contacts do not fit in the housing")
    if kind == "dc_barrel_jack":
        sd = g("socket_diameter")
        _need(sd + 1.5 <= g("depth") and sd <= .82 * g("height") - 1, "The socket opening is too large for the body")
        _need(g("pin_diameter") <= sd - 1, "The centre pin must be at least 1 mm smaller than the socket")
    if kind == "dc_panel_jack":
        _need(g("socket_diameter") <= g("diameter") - 1.2, "The socket leaves no wall in the threaded body")
        _need(g("pin_diameter") <= g("socket_diameter") - 1.5, "The centre pin must be smaller than the socket")
    if kind == "usb_breakout":
        k = round(g("connector")) - 1
        _need(g("pins") * 2.54 <= g("width") + .5, "The header is longer than the board")
        _need([8.94, 7.5, 13.1, 7.7][k] <= g("width") and [7.3, 5.6, 14, 9.2][k] - 1 <= g("depth"), "The connector does not fit on the board")
    if kind == "wago_lever_connector":
        _need(g("entry_diameter") <= g("pole_pitch") - .8 and g("entry_diameter") <= .7 * g("height"), "Wire entries are too large for the housing")
    if kind == "wire_segment":
        _need(2 * g("strip_length") <= g("length") - 1, "Stripped ends are longer than the wire")

    # ---- power & batteries
    if kind == "coin_cell":
        _need(g("height") <= g("diameter") / 2, "A coin cell is at most half as thick as it is wide")
    if kind == "coin_cell_holder":
        _need(g("cell_height") + .4 <= g("height"), "The wall must be at least 0.4 mm taller than the cell")
    if kind == "battery_holder_18650":
        _need(g("cell_pitch") >= g("cell_diameter") + 1.2, "Cell pitch must be at least cell diameter + 1.2 mm")
        _need(g("width") >= g("cell_length") + 8, "The holder must be at least cell length + 8 mm long for the contacts")
    if kind in ("buck_converter", "boost_converter"):
        w, d, cdm, L = g("width"), g("depth"), g("cap_diameter"), g("inductor_size")
        _need(L <= d - 2 and cdm <= d - 2, "Inductor and capacitors must be at least 2 mm narrower than the board")
        if cdm > 0:
            _need(2 * (cdm + 3.5) + L <= w, "Two capacitors and the inductor do not fit along the board")
    if kind == "bms_board":
        f, d = round(g("mosfets")), g("depth")
        fs = min(5, .4 * d)
        _need((f + 1) // 2 * (fs + 1.5) <= .8 * g("width"), "Too many MOSFETs for the board length")
        _need(f < 2 or d >= 13.5, "Two rows of MOSFETs need a board at least 13.5 mm wide")
        if g("series") >= 2:
            _need(d >= 12 and (g("series") + 1) * 2.5 + 4.4 <= .45 * g("width"), "The balance header needs a larger board")
    if kind == "lipo_pouch":
        _need(g("height") < g("width"), "Thickness must be less than the width")
