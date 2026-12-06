"""Mechanical library families: standoffs and spacers, pins and clips, linear motion, shafts
and couplings, belts and pulleys, springs, mechanisms, extrusions and profiles, brackets
and plates, hinges and hardware, pneumatics, wheels and casters (mm, Z up).

Same format and mate contract as ``library_parts``: ``diameter`` / ``thread_diameter`` =
pin and ``inner_diameter`` / ``bore_diameter`` = bore, both on the vertical axis through
the part's centre; ``shaft_diameter`` + ``shaft_length`` = shaft (or piston rod) standing
on top; ``height`` = vertical (axial) length. Holes that are not vertical through the
centre (pillow blocks, shaft supports, cam and link eyes) use other names so they are not
offered as mates. Sizes follow the named standard or vendor series; presets labelled
"typical" are common catalogue dimensions rather than a published standard.
"""
from math import cos, pi, sin

from .library_parts import (HELPERS as BASE_HELPERS, BLACK_OXIDE, ZINC, STAINLESS, STEEL, BRASS, ALUMINIUM,
                            NYLON_BLUE, BLACK, SILVER, WHITE)

MIN = "align=(Align.CENTER, Align.CENTER, Align.MIN)"

NYLON = (.92, .91, .86)
RUBBER = (.10, .10, .11)
PHOSPHATE = (.22, .23, .25)
SPRING_STEEL = (.62, .63, .65)
CAST_IRON = (.27, .28, .30)
HOUSING_GREY = (.47, .49, .52)
BLACK_ANODISED = (.11, .11, .12)
BRONZE = (.70, .52, .32)
NICKEL = (.80, .81, .83)
PU_BLUE = (.10, .45, .85)
RED = (.80, .12, .10)
YELLOW = (.96, .78, .12)
GREY_RUBBER = (.33, .34, .36)

HELPERS = BASE_HELPERS + f'''
def box(w, d, h, x=0, y=0, z=0):
    return Pos(x, y, z) * Box(w, d, h, {MIN})
def xcyl(d, L, x=0, y=0, z=0):
    return Pos(x, y, z) * Rot(0, 90, 0) * Cylinder(d / 2, L)
def ycyl(d, L, x=0, y=0, z=0):
    return Pos(x, y, z) * Rot(90, 0, 0) * Cylinder(d / 2, L)
def circles(pts, d):
    shapes = [Pos(q[0], q[1]) * Circle(d / 2) for q in pts]
    return shapes[0] + shapes[1:] if len(shapes) > 1 else shapes[0]
def holes(pts, d, h, z=0):
    return Pos(0, 0, z) * extrude(circles(pts, d), amount=h)
def polar(n, r, a0=0):
    return [(r * cos(radians(a0 + 360 * i / n)), r * sin(radians(a0 + 360 * i / n))) for i in range(n)]
def xz(face, L):
    return extrude(Plane.XZ * face, amount=L / 2, both=True)
def turned(pts):
    return revolve(Plane.XZ * Polygon(*pts, align=None), Axis.Z)
def coil(D, wire, pitch, turns, z=0, cone=0):
    path = Pos(0, 0, z) * Helix(pitch=pitch, height=pitch * turns, radius=(D - wire) / 2, cone_angle=cone)
    return sweep(Plane(origin=path @ 0, z_dir=path % 0) * Circle(wire / 2), path, is_frenet=True)
def rod(a, b, d):
    v = Vector(*b) - Vector(*a)
    return Plane(origin=a, z_dir=v) * Cylinder(d / 2, v.length, {MIN})
def barrel(d, L, R):
    e = max(d * .18, d / 2 - (L * .35) ** 2 / (2 * R))
    q = max(d * .3, d / 2 - (L * .18) ** 2 / (2 * R))
    return turned([(0, -L / 2), (e, -L / 2), (q, -L / 4), (d / 2, 0), (q, L / 4), (e, L / 2), (0, L / 2)])
def tslot(u, cols, rows, slot, bore, vee=0):
    w, d = u * cols, u * rows
    lip, c1, c2, dep = u * .09, u * .275, u * .14, u * .305
    cut = Pos(0, -lip / 2) * Rectangle(slot, lip + .2)
    cut = cut + Polygon((-c1, -lip), (c1, -lip), (c2, -dep), (-c2, -dep), align=None)
    if vee:
        cut = cut + Polygon((-slot / 2 - lip, .1), (slot / 2 + lip, .1), (slot / 2 + lip, 0), (slot / 2, -lip), (-slot / 2, -lip), (-slot / 2 - lip, 0), align=None)
    tools = []
    for i in range(cols):
        x = -w / 2 + u * (i + .5)
        tools += [Pos(x, d / 2) * cut, Pos(x, -d / 2) * Rot(0, 0, 180) * cut]
    for j in range(rows):
        y = -d / 2 + u * (j + .5)
        tools += [Pos(w / 2, y) * Rot(0, 0, -90) * cut, Pos(-w / 2, y) * Rot(0, 0, 90) * cut]
    for i in range(cols):
        for j in range(rows):
            x, y = -w / 2 + u * (i + .5), -d / 2 + u * (j + .5)
            if bore > 0:
                tools.append(Pos(x, y) * Circle(bore / 2))
            if i < cols - 1:
                tools.append(Pos(x + u / 2, y) * Rectangle(u * .22, u * .4))
            if j < rows - 1:
                tools.append(Pos(x, y + u / 2) * Rectangle(u * .4, u * .22))
    return Rectangle(w, d) - tools
def caster(p, swivel):
    D = p['diameter']; w = p['wheel_width']; H = p['height']; s = p['plate_size']; q = p['hole_spacing'] / 2
    t = max(2, D * .04); race = t * 1.6 if swivel else 0; off = D * .28 if swivel else 0
    top = H - t - race
    metal = box(s, s, t, 0, 0, H - t) - holes([(x, y) for x in (-q, q) for y in (-q, q)], max(3.5, t * 1.4), t, H - t)
    if swivel:
        metal = metal + cyl(s * .55, race, top)
    fx = w / 2 + t * .6 + 1
    metal = metal + box(2 * fx + t, off + D * .4, t, 0, -off / 2, top - t)
    side = box(t, off + D * .4, top - t - D * .35, 0, -off / 2, D * .35)
    metal = metal + Pos(-fx, 0, 0) * side + Pos(fx, 0, 0) * side
    ad = max(4, D * .08)
    tyre = xcyl(D, w, 0, -off, D / 2) - xcyl(D * .62, w + 1, 0, -off, D / 2)
    hub = xcyl(D * .62, w, 0, -off, D / 2) - xcyl(ad, w + 1, 0, -off, D / 2)
    axle = xcyl(ad, 2 * fx + 2 * t, 0, -off, D / 2)
    return Compound(children=[paint(metal, {ZINC}, 'plate and fork'), paint(tyre, {RUBBER}, 'tyre'),
                              paint(hub, (.85, .85, .82), 'wheel centre'), paint(axle, {STEEL}, 'axle')])
'''

# Standard tables {size: (values...)} scaled with iso() from library_parts.
CLEVIS = "{3:(5,1,.8,1.6),4:(6,1,1,2.2),5:(8,1.6,1.2,2.9),6:(10,2,1.6,3.2),8:(14,3,2,3.5),10:(18,4,3.2,4.5),12:(20,4,3.2,5.5),16:(25,4.5,4,6),20:(30,5,5,8)}"
SHOULDER = "{4:(3,7,3,2.5,5),5:(4,9,3.5,3,6.5),6:(5,10,4.5,3,9.75),8:(6,13,5.5,4,11.25),10:(8,16,7,5,13.25),12:(10,18,8,6,16.4),16:(12,24,10,8,18.4),20:(16,30,14,10,22.4)}"


def s(label, **values):
    return (label, values)


CATALOG = {
    # ================================================================ standoffs & spacers
    "nylon_hex_standoff": dict(title="Nylon hex standoff (female-female)", category="Standoffs & spacers", color=NYLON, metallic=0, density=1140,
        summary="Insulating nylon PCB spacer threaded through (M3 × 10, 5.5 mm hex by default)",
        params=[("bore_diameter", "Thread size (M)", 3, 2, 6, "mm"), ("across_flats", "Across flats", 5.5, 3.2, 12, "mm"), ("height", "Length", 10, 2, 60, "mm")],
        build="return hexagon(p['across_flats'],p['height'])-cyl(p['bore_diameter'],p['height'])",
        sizes=[s("M2 × 5 (4 mm hex)", bore_diameter=2, across_flats=4, height=5), s("M2 × 10", bore_diameter=2, across_flats=4, height=10),
               s("M2.5 × 6 (5 mm hex)", bore_diameter=2.5, across_flats=5, height=6), s("M2.5 × 10", bore_diameter=2.5, across_flats=5, height=10),
               s("M2.5 × 20", bore_diameter=2.5, across_flats=5, height=20), s("M3 × 5 (5.5 mm hex)", bore_diameter=3, across_flats=5.5, height=5),
               s("M3 × 10", bore_diameter=3, across_flats=5.5, height=10), s("M3 × 15", bore_diameter=3, across_flats=5.5, height=15),
               s("M3 × 20", bore_diameter=3, across_flats=5.5, height=20), s("M3 × 30", bore_diameter=3, across_flats=5.5, height=30),
               s("M4 × 10 (7 mm hex)", bore_diameter=4, across_flats=7, height=10), s("M4 × 20", bore_diameter=4, across_flats=7, height=20)],
        mates="Thread size decides it: an M3 standoff takes M3 screws at both ends; its length sets the board spacing"),
    "mm_hex_standoff": dict(title="Hex standoff (male-male)", category="Standoffs & spacers", color=BRASS, metallic=.4, density=8500,
        summary="Brass spacer with a threaded stud at each end (M3 × 10 body, 6 mm studs by default)",
        params=[("thread_diameter", "Thread size (M)", 3, 2, 6, "mm"), ("across_flats", "Across flats", 5, 3.2, 12, "mm"), ("height", "Body length", 10, 3, 60, "mm"),
                ("stud_length", "Stud length (each end)", 6, 2, 20, "mm")],
        build="""d=p['thread_diameter']; L=p['height']; st=p['stud_length']
return cyl(d,st)+hexagon(p['across_flats'],L,st)+cyl(d,st,st+L)""",
        sizes=[s("M2.5 × 6 + 5/5", thread_diameter=2.5, across_flats=5, height=6, stud_length=5), s("M2.5 × 10 + 5/5", thread_diameter=2.5, across_flats=5, height=10, stud_length=5),
               s("M3 × 10 + 6/6", thread_diameter=3, across_flats=5, height=10, stud_length=6), s("M3 × 20 + 6/6", thread_diameter=3, across_flats=5, height=20, stud_length=6),
               s("M3 × 30 + 6/6", thread_diameter=3, across_flats=5, height=30, stud_length=6), s("M4 × 20 + 8/8 (7 mm hex)", thread_diameter=4, across_flats=7, height=20, stud_length=8)],
        mates="Studs screw into female standoffs, nuts or tapped holes of the same M size"),
    "round_spacer": dict(title="Round spacer (unthreaded)", category="Standoffs & spacers", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Plain aluminium spacer tube for a through screw (M3: Ø6 × Ø3.2 × 10 by default)",
        params=[("diameter", "Outer diameter", 6, 2.5, 40, "mm"), ("inner_diameter", "Hole", 3.2, 1, 30, "mm"), ("height", "Length", 10, .5, 100, "mm")],
        build="return tube(p['diameter'],p['inner_diameter'],p['height'])",
        sizes=[s("M2 (Ø4 × Ø2.2) × 5", diameter=4, inner_diameter=2.2, height=5), s("M2.5 (Ø5 × Ø2.7) × 5", diameter=5, inner_diameter=2.7, height=5),
               s("M3 (Ø6 × Ø3.2) × 5", diameter=6, inner_diameter=3.2, height=5), s("M3 × 10", diameter=6, inner_diameter=3.2, height=10),
               s("M3 × 15", diameter=6, inner_diameter=3.2, height=15), s("M3 × 20", diameter=6, inner_diameter=3.2, height=20),
               s("M4 (Ø8 × Ø4.3) × 10", diameter=8, inner_diameter=4.3, height=10), s("M5 (Ø10 × Ø5.3) × 10", diameter=10, inner_diameter=5.3, height=10),
               s("M6 (Ø12 × Ø6.4) × 15", diameter=12, inner_diameter=6.4, height=15), s("M8 (Ø16 × Ø8.4) × 20", diameter=16, inner_diameter=8.4, height=20)],
        mates="Hole decides the screw (3.2 mm passes M3); the outside fits a bore of the same diameter"),
    "pcb_snap_spacer": dict(title="PCB support (snap-lock spacer)", category="Standoffs & spacers", color=NYLON, metallic=0, density=1140,
        summary="Nylon board support with a locking arrow at each end (3.2 mm holes, 10 mm spacing, 1.6 mm boards by default)",
        params=[("diameter", "PCB hole", 3.2, 2.4, 5, "mm"), ("height", "Board spacing", 10, 3, 40, "mm"), ("board_thickness", "Board thickness", 1.6, .8, 3.2, "mm")],
        build="""d=p['diameter']; h=p['height']; t=p['board_thickness']; a=d*.9; r=d*.95; n=d*.46; b=d*.62
z1=a+t; z2=z1+h; top=z2+t+a
body=turned([(0,0),(d*.3,0),(b,a),(n,a),(n,z1),(r,z1),(r,z2),(n,z2),(n,z2+t),(b,z2+t),(d*.3,top),(0,top)])
slit=box(d*.28,3*d,a+t*.8)
return body-slit-Pos(0,0,top-a-t*.8)*slit""",
        sizes=[s("3.2 mm hole × 5", diameter=3.2, height=5), s("3.2 mm hole × 6.4", diameter=3.2, height=6.4), s("3.2 mm hole × 8", diameter=3.2, height=8),
               s("3.2 mm hole × 10", diameter=3.2, height=10), s("3.2 mm hole × 12.7", diameter=3.2, height=12.7), s("3.2 mm hole × 15", diameter=3.2, height=15),
               s("3.2 mm hole × 20", diameter=3.2, height=20), s("3.2 mm hole × 25", diameter=3.2, height=25), s("4 mm hole × 10", diameter=4, height=10),
               s("4 mm hole × 15", diameter=4, height=15)],
        mates="Arrow ends snap into PCB holes of the stated diameter in boards of the stated thickness"),
    "shoulder_spacer": dict(title="Shoulder washer (top-hat spacer)", category="Standoffs & spacers", color=NYLON, metallic=0, density=1140,
        summary="Nylon flanged bush that centres and insulates a screw in a panel hole (M3: Ø3.2 / Ø5 / Ø7 by default)",
        params=[("inner_diameter", "Hole", 3.2, 1.5, 13, "mm"), ("diameter", "Shoulder diameter", 5, 2.5, 18, "mm"), ("flange_diameter", "Flange diameter", 7, 4, 26, "mm"),
                ("height", "Overall height", 3.2, 1, 20, "mm"), ("flange_thickness", "Flange thickness", 1, .3, 5, "mm")],
        build="""ft=p['flange_thickness']
return cyl(p['flange_diameter'],ft)+cyl(p['diameter'],p['height']-ft,ft)-cyl(p['inner_diameter'],p['height'])""",
        sizes=[s("M2 (Ø2.2 / 3.5 / 5.5)", inner_diameter=2.2, diameter=3.5, flange_diameter=5.5, height=2.5, flange_thickness=.8),
               s("M2.5 (Ø2.7 / 4 / 6)", inner_diameter=2.7, diameter=4, flange_diameter=6, height=2.8, flange_thickness=.8),
               s("M3 (Ø3.2 / 5 / 7)", inner_diameter=3.2, diameter=5, flange_diameter=7, height=3.2, flange_thickness=1),
               s("M4 (Ø4.3 / 6 / 9)", inner_diameter=4.3, diameter=6, flange_diameter=9, height=4, flange_thickness=1.2),
               s("M5 (Ø5.3 / 7.5 / 11)", inner_diameter=5.3, diameter=7.5, flange_diameter=11, height=4.5, flange_thickness=1.5),
               s("M6 (Ø6.4 / 8.5 / 12)", inner_diameter=6.4, diameter=8.5, flange_diameter=12, height=5, flange_thickness=1.5),
               s("M8 (Ø8.4 / 11 / 16)", inner_diameter=8.4, diameter=11, flange_diameter=16, height=6, flange_thickness=2)],
        mates="Shoulder fits a panel hole of its diameter; the hole passes the screw of that M size"),
    # ================================================================ pins & clips
    "dowel_pin": dict(title="Dowel pin", category="Pins & clips", color=STEEL, metallic=.35, density=7850,
        summary="ISO 8734 hardened ground dowel, m6 tolerance (Ø4 × 16 by default)",
        params=[("diameter", "Diameter", 4, 1, 25, "mm"), ("height", "Length", 16, 2, 150, "mm")],
        build="""d=p['diameter']; h=p['height']; c=min(d*.12+.1,h*.2)
return turned([(0,0),(d/2-c,0),(d/2,c),(d/2,h-c),(d/2-c,h),(0,h)])""",
        sizes=[s("2 × 8", diameter=2, height=8), s("3 × 10", diameter=3, height=10), s("3 × 16", diameter=3, height=16), s("4 × 12", diameter=4, height=12),
               s("4 × 20", diameter=4, height=20), s("5 × 16", diameter=5, height=16), s("5 × 24", diameter=5, height=24), s("6 × 20", diameter=6, height=20),
               s("6 × 30", diameter=6, height=30), s("8 × 24", diameter=8, height=24), s("8 × 40", diameter=8, height=40), s("10 × 30", diameter=10, height=30),
               s("10 × 50", diameter=10, height=50), s("12 × 40", diameter=12, height=40)],
        mates="Press fit in an H7 reamed hole of the same diameter (slip fit in a slightly larger one)"),
    "clevis_pin": dict(title="Clevis pin", category="Pins & clips", color=ZINC, metallic=.3, density=7850,
        summary="ISO 2341 B headed pin with a split-pin hole (Ø6 × 20 by default)",
        params=[("diameter", "Pin diameter", 6, 3, 20, "mm"), ("height", "Length under head", 20, 6, 150, "mm")],
        build=f"""d=p['diameter']; L=p['height']; dk,k,dl,le=iso({CLEVIS},d)
pin=turned([(0,0),(d/2-d*.1,0),(d/2,d*.1),(d/2,L),(dk/2,L),(dk/2,L+k*.7),(dk/2-k*.3,L+k),(0,L+k)])
return pin-xcyl(dl,d*2,0,0,le)""",
        sizes=[s("4 × 16", diameter=4, height=16), s("5 × 20", diameter=5, height=20), s("6 × 20", diameter=6, height=20), s("6 × 30", diameter=6, height=30),
               s("8 × 25", diameter=8, height=25), s("8 × 40", diameter=8, height=40), s("10 × 30", diameter=10, height=30), s("10 × 50", diameter=10, height=50),
               s("12 × 40", diameter=12, height=40), s("16 × 60", diameter=16, height=60), s("20 × 80", diameter=20, height=80)],
        mates="Fits clevis and rod-eye holes of the same diameter; the cross hole takes the ISO 1234 split pin listed for that size"),
    "cotter_pin": dict(title="Split pin (cotter pin)", category="Pins & clips", color=ZINC, metallic=.3, density=7850,
        summary="ISO 1234 split pin: two half-round legs and an eye (3.2 × 20 by default)",
        params=[("diameter", "Nominal size (hole)", 3.2, .6, 13, "mm"), ("height", "Leg length", 20, 4, 160, "mm")],
        build="""sz=p['diameter']; L=p['height']; d=sz*.9; r=d/2
leg=cyl(d,L)&box(d,r,L,0,r/2,0)
short=Pos(0,0,min(L*.15,sz*.8))*(cyl(d,L)&box(d,r,L,0,-r/2,0))&cyl(d,L)
R=d*.7; rm=d*.3
eye=Pos(0,0,L+R-rm)*Rot(0,90,0)*Torus(R,rm)
return leg+short+eye""",
        sizes=[s("1 × 10", diameter=1, height=10), s("1.6 × 12", diameter=1.6, height=12), s("2 × 16", diameter=2, height=16), s("2.5 × 20", diameter=2.5, height=20),
               s("3.2 × 20", diameter=3.2, height=20), s("3.2 × 32", diameter=3.2, height=32), s("4 × 25", diameter=4, height=25), s("4 × 40", diameter=4, height=40),
               s("5 × 32", diameter=5, height=32), s("6.3 × 40", diameter=6.3, height=40), s("8 × 50", diameter=8, height=50), s("10 × 63", diameter=10, height=63)],
        mates="Nominal size = the cross hole it passes (e.g. 1.6 for the hole in an ISO 2341 Ø6 clevis pin)"),
    "spring_pin": dict(title="Spring pin (slotted roll pin)", category="Pins & clips", color=STEEL, metallic=.35, density=7850,
        summary="ISO 8752 heavy-duty slotted spring pin (Ø4 × 20 by default)",
        params=[("diameter", "Nominal diameter", 4, 1, 20, "mm"), ("height", "Length", 20, 4, 120, "mm")],
        build="""d=p['diameter']; w=d*.2
ring=Circle(d/2)-Circle(d/2-w)-Pos(d/2,0)*Rectangle(w*3,max(.15,d*.1))
return extrude(ring,p['height'])""",
        sizes=[s("2 × 10", diameter=2, height=10), s("2.5 × 12", diameter=2.5, height=12), s("3 × 16", diameter=3, height=16), s("3 × 20", diameter=3, height=20),
               s("4 × 20", diameter=4, height=20), s("4 × 30", diameter=4, height=30), s("5 × 24", diameter=5, height=24), s("5 × 40", diameter=5, height=40),
               s("6 × 30", diameter=6, height=30), s("6 × 50", diameter=6, height=50), s("8 × 40", diameter=8, height=40), s("10 × 50", diameter=10, height=50),
               s("12 × 60", diameter=12, height=60), s("16 × 80", diameter=16, height=80)],
        mates="Driven into a drilled hole equal to the nominal diameter (the free pin is slightly oversize)"),
    "e_clip": dict(title="E-clip (retaining washer)", category="Pins & clips", color=PHOSPHATE, metallic=.3, density=7850,
        summary="DIN 6799 E-clip pushed sideways into a shaft groove (size 3.2: for 4–5 mm shafts by default)",
        params=[("inner_diameter", "Groove diameter", 3.2, .8, 24, "mm"), ("outer_diameter", "Outer diameter", 7, 2, 45, "mm"), ("height", "Thickness", .6, .2, 3, "mm")],
        build="""g=p['inner_diameter']/2; R=p['outer_diameter']/2; ri=g+(R-g)*.3; w=max(.3,g*.5); x0=g*.8; w2=(R-g)*.35
tips=Pos(0,-ri)*Rectangle(w,2*ri)+Pos(x0+w2/2,ri/2)*Rectangle(w2,ri)+Pos(-x0-w2/2,ri/2)*Rectangle(w2,ri)
prongs=(Circle(ri+.01)-Circle(g))&tips
prof=Circle(R)-Circle(ri)+prongs-Pos(0,R)*Rectangle(2*x0,2*R)
return extrude(prof,p['height'])""",
        sizes=[s("1.2 (shaft 1.4–2)", inner_diameter=1.2, outer_diameter=3, height=.3), s("1.5 (shaft 2–2.5)", inner_diameter=1.5, outer_diameter=4, height=.4),
               s("1.9 (shaft 2.5–3)", inner_diameter=1.9, outer_diameter=4.5, height=.5), s("2.3 (shaft 3–4)", inner_diameter=2.3, outer_diameter=6, height=.6),
               s("3.2 (shaft 4–5)", inner_diameter=3.2, outer_diameter=7, height=.6), s("4 (shaft 5–7)", inner_diameter=4, outer_diameter=9, height=.7),
               s("5 (shaft 6–8)", inner_diameter=5, outer_diameter=11, height=.7), s("6 (shaft 7–9)", inner_diameter=6, outer_diameter=12, height=.7),
               s("7 (shaft 8–11)", inner_diameter=7, outer_diameter=14, height=.9), s("8 (shaft 9–12)", inner_diameter=8, outer_diameter=16, height=1),
               s("9 (shaft 10–14)", inner_diameter=9, outer_diameter=18.5, height=1.1), s("10 (shaft 11–15)", inner_diameter=10, outer_diameter=20, height=1.2),
               s("12 (shaft 13–18)", inner_diameter=12, outer_diameter=23, height=1.3), s("15 (shaft 16–24)", inner_diameter=15, outer_diameter=29, height=1.5),
               s("19 (shaft 20–31)", inner_diameter=19, outer_diameter=37, height=1.75), s("24 (shaft 25–38)", inner_diameter=24, outer_diameter=44, height=2)],
        mates="Groove diameter decides it: DIN 6799 size 3.2 sits in a 3.2 mm groove on a 4–5 mm shaft"),
    "external_circlip": dict(title="External circlip (shaft)", category="Pins & clips", color=PHOSPHATE, metallic=.3, density=7850,
        summary="DIN 471 retaining ring for shafts, shown installed (10 mm shaft, 9.6 mm groove by default)",
        params=[("inner_diameter", "Groove diameter", 9.6, 2, 100, "mm"), ("radial_width", "Ring width", 1.8, .5, 10, "mm"), ("lug_width", "Lug height", 3.3, 1.5, 12, "mm"),
                ("hole_diameter", "Plier hole", 1.5, .6, 4, "mm"), ("height", "Thickness", 1, .3, 4, "mm")],
        build="""g=p['inner_diameter']/2; b=p['radial_width']; a=p['lug_width']; hd=p['hole_diameter']
rl=a*.45; yc=g+a-rl; gap=max(.6,hd*.7); xc=gap/2+rl
prof=Circle(g+b)
for sx in (-1,1):
    prof=prof+Pos(sx*xc,yc)*Circle(rl)+Pos(sx*xc,(g+yc)/2)*Rectangle(2*rl,yc-g)
prof=prof-Circle(g)-Pos(0,g+a)*Rectangle(gap,2*(g+a))-circles([(-xc,yc),(xc,yc)],hd)
return extrude(prof,p['height'])""",
        sizes=[s("4 mm shaft", inner_diameter=3.8, radial_width=.9, height=.4, lug_width=2.2, hole_diameter=1),
               s("5 mm shaft", inner_diameter=4.8, radial_width=1.1, height=.6, lug_width=2.5, hole_diameter=1),
               s("6 mm shaft", inner_diameter=5.7, radial_width=1.3, height=.7, lug_width=2.7, hole_diameter=1.2),
               s("8 mm shaft", inner_diameter=7.6, radial_width=1.5, height=.8, lug_width=3.2, hole_diameter=1.2),
               s("10 mm shaft", inner_diameter=9.6, radial_width=1.8, height=1, lug_width=3.3, hole_diameter=1.5),
               s("12 mm shaft", inner_diameter=11.5, radial_width=1.8, height=1, lug_width=3.3, hole_diameter=1.7),
               s("15 mm shaft", inner_diameter=14.3, radial_width=2.2, height=1, lug_width=3.6, hole_diameter=1.7),
               s("17 mm shaft", inner_diameter=16.2, radial_width=2.3, height=1, lug_width=3.8, hole_diameter=1.7),
               s("20 mm shaft", inner_diameter=19, radial_width=2.6, height=1.2, lug_width=4, hole_diameter=2),
               s("25 mm shaft", inner_diameter=23.9, radial_width=3, height=1.2, lug_width=4.4, hole_diameter=2),
               s("30 mm shaft", inner_diameter=28.6, radial_width=3.5, height=1.5, lug_width=5, hole_diameter=2),
               s("35 mm shaft", inner_diameter=33, radial_width=3.9, height=1.5, lug_width=5.6, hole_diameter=2.5),
               s("40 mm shaft", inner_diameter=37.5, radial_width=4.4, height=1.75, lug_width=6, hole_diameter=2.5),
               s("50 mm shaft", inner_diameter=47, radial_width=5.1, height=2, lug_width=6.9, hole_diameter=2.5)],
        mates="Sits in the DIN 471 groove of its shaft size (10 mm shaft: 9.6 mm groove, 1.1 mm wide)"),
    "internal_circlip": dict(title="Internal circlip (bore)", category="Pins & clips", color=PHOSPHATE, metallic=.3, density=7850,
        summary="DIN 472 retaining ring for bores, shown installed (22 mm bore of a 608 bearing seat by default)",
        params=[("diameter", "Groove diameter", 23, 8, 110, "mm"), ("radial_width", "Ring width", 2.5, .5, 10, "mm"), ("lug_width", "Lug height", 4.2, 1.5, 12, "mm"),
                ("hole_diameter", "Plier hole", 2, .6, 4, "mm"), ("height", "Thickness", 1, .3, 4, "mm")],
        build="""G=p['diameter']/2; b=p['radial_width']; a=p['lug_width']; hd=p['hole_diameter']
rl=a*.45; yc=G-a+rl; gap=max(.6,hd*.7); xc=gap/2+rl
prof=Circle(G)-Circle(G-b)
for sx in (-1,1):
    prof=prof+Pos(sx*xc,yc)*Circle(rl)+Pos(sx*xc,(yc+G)/2)*Rectangle(2*rl,G-yc)
prof=(prof&Circle(G))-Pos(0,G)*Rectangle(gap,G)-circles([(-xc,yc),(xc,yc)],hd)
return extrude(prof,p['height'])""",
        sizes=[s("8 mm bore", diameter=8.4, height=.8, lug_width=2.4, radial_width=1.1, hole_diameter=1),
               s("10 mm bore", diameter=10.4, height=1, lug_width=3.2, radial_width=1.4, hole_diameter=1.2),
               s("12 mm bore", diameter=12.5, height=1, lug_width=3.4, radial_width=1.7, hole_diameter=1.5),
               s("15 mm bore", diameter=15.7, height=1, lug_width=3.7, radial_width=2, hole_diameter=1.7),
               s("16 mm bore", diameter=16.8, height=1, lug_width=3.7, radial_width=2, hole_diameter=1.7),
               s("19 mm bore", diameter=20, height=1, lug_width=4.1, radial_width=2.2, hole_diameter=2),
               s("22 mm bore (608)", diameter=23, height=1, lug_width=4.2, radial_width=2.5, hole_diameter=2),
               s("24 mm bore", diameter=25.2, height=1.2, lug_width=4.4, radial_width=2.6, hole_diameter=2),
               s("26 mm bore (6000)", diameter=27.2, height=1.2, lug_width=4.7, radial_width=2.8, hole_diameter=2),
               s("28 mm bore (6001)", diameter=29.4, height=1.2, lug_width=4.8, radial_width=2.9, hole_diameter=2),
               s("30 mm bore", diameter=31.4, height=1.2, lug_width=4.8, radial_width=3, hole_diameter=2),
               s("32 mm bore (6002)", diameter=33.7, height=1.2, lug_width=5.4, radial_width=3.2, hole_diameter=2.5),
               s("35 mm bore (6003)", diameter=37, height=1.5, lug_width=5.4, radial_width=3.4, hole_diameter=2.5),
               s("42 mm bore (6004)", diameter=44.5, height=1.75, lug_width=5.9, radial_width=4.1, hole_diameter=2.5),
               s("47 mm bore (6204)", diameter=49.5, height=1.75, lug_width=6.4, radial_width=4.4, hole_diameter=2.5),
               s("52 mm bore (6205)", diameter=55, height=2, lug_width=6.7, radial_width=4.5, hole_diameter=2.5)],
        mates="Sits in the DIN 472 groove of its bore size (22 mm bore: 23 mm groove) to retain a bearing of that outer diameter"),
    "shoulder_bolt": dict(title="Shoulder screw", category="Pins & clips", color=BLACK_OXIDE, metallic=.3, density=7850,
        summary="ISO 7379 socket shoulder screw: precision shoulder as a pivot pin (Ø8 × 20 shoulder, M6 thread by default)",
        params=[("diameter", "Shoulder diameter", 8, 4, 20, "mm"), ("height", "Shoulder length", 20, 3, 120, "mm")],
        build=f"""d=p['diameter']; L=p['height']; dt,dk,k,sk,lt=iso({SHOULDER},d)
body=cyl(dt*.98,lt)+cyl(d,L,lt)+cyl(dk,k,lt+L)
return body-hexagon(sk,k*.6,lt+L+k*.4)""",
        sizes=[s("4 × 8 (M3)", diameter=4, height=8), s("5 × 10 (M4)", diameter=5, height=10), s("6 × 10 (M5)", diameter=6, height=10), s("6 × 20 (M5)", diameter=6, height=20),
               s("8 × 16 (M6)", diameter=8, height=16), s("8 × 30 (M6)", diameter=8, height=30), s("10 × 20 (M8)", diameter=10, height=20), s("10 × 40 (M8)", diameter=10, height=40),
               s("12 × 30 (M10)", diameter=12, height=30), s("12 × 50 (M10)", diameter=12, height=50), s("16 × 40 (M12)", diameter=16, height=40), s("20 × 60 (M16)", diameter=20, height=60)],
        mates="Shoulder is a pivot for bores and bearings of its diameter; the thread (one size down, ISO 7379) goes in a tapped hole"),
    # ================================================================ linear motion
    "mgn_rail": dict(title="Miniature linear rail (MGN)", category="Linear motion", color=STEEL, metallic=.35, density=7850,
        summary="MGN profile rail lying along Y with counterbored holes (MGN12: 12 × 8 mm, M3 on 25 mm pitch, 300 mm by default)",
        params=[("width", "Rail width", 12, 5, 25, "mm"), ("height", "Rail height", 8, 3, 20, "mm"), ("length", "Length", 300, 20, 1500, "mm"),
                ("hole_pitch", "Hole pitch", 25, 10, 80, "mm"), ("hole_diameter", "Through hole", 3.5, 2, 7, "mm"),
                ("counterbore_diameter", "Counterbore diameter", 6, 3, 12, "mm"), ("counterbore_depth", "Counterbore depth", 4.5, .5, 10, "mm")],
        build="""w=p['width']; h=p['height']; L=p['length']; P=p['hole_pitch']; cd=p['counterbore_depth']
prof=Rectangle(w,h,align=(Align.CENTER,Align.MIN))-Pos(-w/2,h*.68)*Circle(max(.4,w*.07))-Pos(w/2,h*.68)*Circle(max(.4,w*.07))
rail=xz(prof,L)
n=max(1,int(L/P+1e-6))
pts=[(0,-(n-1)*P/2+i*P) for i in range(n)]
return rail-holes(pts,p['hole_diameter'],h)-holes(pts,p['counterbore_diameter'],cd,h-cd)""",
        sizes=[s("MGN5 (5 × 3.6, M2)", width=5, height=3.6, length=200, hole_pitch=15, hole_diameter=2.4, counterbore_diameter=3.6, counterbore_depth=.8),
               s("MGN7 (7 × 5, M2)", width=7, height=5, length=300, hole_pitch=15, hole_diameter=2.4, counterbore_diameter=4.2, counterbore_depth=2.3),
               s("MGN9 (9 × 6.5, M3)", width=9, height=6.5, length=300, hole_pitch=20, hole_diameter=3.5, counterbore_diameter=6, counterbore_depth=3.5),
               s("MGN12 (12 × 8, M3)", width=12, height=8, length=300, hole_pitch=25, hole_diameter=3.5, counterbore_diameter=6, counterbore_depth=4.5),
               s("MGN12 × 500", width=12, height=8, length=500, hole_pitch=25, hole_diameter=3.5, counterbore_diameter=6, counterbore_depth=4.5),
               s("MGN15 (15 × 10, M3)", width=15, height=10, length=400, hole_pitch=40, hole_diameter=3.5, counterbore_diameter=6, counterbore_depth=4.5),
               s("MGW7 wide (14 × 5.2, M3)", width=14, height=5.2, length=300, hole_pitch=30, hole_diameter=3.5, counterbore_diameter=6, counterbore_depth=3.2),
               s("MGW9 wide (18 × 7.3, M3)", width=18, height=7.3, length=300, hole_pitch=30, hole_diameter=3.5, counterbore_diameter=6, counterbore_depth=4.5),
               s("MGW12 wide (24 × 8.5, M4)", width=24, height=8.5, length=400, hole_pitch=40, hole_diameter=4.5, counterbore_diameter=8, counterbore_depth=4.5)],
        mates="Rail size decides the carriage (MGN12 rail takes MGN12C/H blocks); counterbored holes take M3 cap screws (M2 for MGN5/7)"),
    "mgn_carriage": dict(title="Miniature linear carriage (MGN block)", category="Linear motion", color=STEEL, metallic=.35, density=6500, multi=True,
        summary="MGN carriage with end caps and seals, rail channel underneath (MGN12H: 27 × 45.4 mm, M3 on 20 × 20 by default)",
        params=[("width", "Block width", 27, 10, 40, "mm"), ("length", "Length with seals", 45.4, 14, 70, "mm"), ("height", "Block height", 10, 4, 16, "mm"),
                ("body_length", "Steel body length", 32.4, 8, 50, "mm"), ("rail_width", "Rail width", 12, 5, 25, "mm"), ("channel_depth", "Rail channel depth", 5, 1.5, 10, "mm"),
                ("hole_spacing", "Hole spacing across", 20, 6, 30, "mm"), ("hole_pitch", "Hole spacing along (0 = one row)", 20, 0, 30, "mm"),
                ("hole_diameter", "Thread size (M)", 3, 2, 4, "mm")],
        build=f"""W=p['width']; L=p['length']; h=p['height']; L1=p['body_length']; c=(L-L1)/2; cd=p['channel_depth']
chan=box(p['rail_width']+.3,L+1,cd)
B=p['hole_spacing']/2; C=p['hole_pitch']/2
pts=[(x,y) for x in (-B,B) for y in ((-C,C) if C>0 else (0,))]
body=box(W,L1,h)-chan-holes(pts,p['hole_diameter'],h)
cap=box(W*.97,c*.75,h*.92)-chan
seal=box(W*.95,c*.25,h*.86)-chan
parts=[paint(body,{STEEL},'steel block')]
for sy in (-1,1):
    parts.append(paint(Pos(0,sy*(L1/2+c*.375),0)*cap,{BLACK},'end cap'))
    parts.append(paint(Pos(0,sy*(L1/2+c*.875),0)*seal,{RED},'end seal'))
return Compound(children=parts)""",
        sizes=[s("MGN7C", width=17, length=22.5, height=6.5, body_length=13.5, rail_width=7, channel_depth=3.5, hole_spacing=12, hole_pitch=8, hole_diameter=2),
               s("MGN7H", width=17, length=30.8, height=6.5, body_length=21.8, rail_width=7, channel_depth=3.5, hole_spacing=12, hole_pitch=13, hole_diameter=2),
               s("MGN9C", width=20, length=28.9, height=8, body_length=18.9, rail_width=9, channel_depth=4.5, hole_spacing=15, hole_pitch=10, hole_diameter=3),
               s("MGN9H", width=20, length=39.9, height=8, body_length=29.9, rail_width=9, channel_depth=4.5, hole_spacing=15, hole_pitch=16, hole_diameter=3),
               s("MGN12C", width=27, length=34.7, height=10, body_length=21.7, rail_width=12, channel_depth=5, hole_spacing=20, hole_pitch=15, hole_diameter=3),
               s("MGN12H", width=27, length=45.4, height=10, body_length=32.4, rail_width=12, channel_depth=5, hole_spacing=20, hole_pitch=20, hole_diameter=3),
               s("MGN15C", width=32, length=42.1, height=12, body_length=26.7, rail_width=15, channel_depth=6, hole_spacing=25, hole_pitch=20, hole_diameter=3),
               s("MGN15H", width=32, length=58.8, height=12, body_length=43.4, rail_width=15, channel_depth=6, hole_spacing=25, hole_pitch=25, hole_diameter=3)],
        note="Rides on the MGN rail of the same size with a Slider mate along the rail; the block's underside sits 1.5–4 mm above the rail base",
        mates="Rail width decides it (MGN12H runs on a 12 mm MGN12 rail); the top takes M3 screws on 20 × 20 mm"),
    "sk_shaft_support": dict(title="Shaft support (SK)", category="Linear motion", color=ALUMINIUM, metallic=.2, density=2700,
        summary="SK-series clamp block holding a rail shaft along Y (SK8: 8 mm shaft at 20 mm height by default)",
        params=[("shaft_bore", "Shaft bore", 8, 4, 40, "mm"), ("center_height", "Shaft centre height", 20, 8, 60, "mm"), ("width", "Base width", 42, 20, 100, "mm"),
                ("length", "Thickness along shaft", 14, 8, 40, "mm"), ("height", "Overall height", 32.8, 14, 90, "mm"), ("base_thickness", "Base thickness", 6, 3, 16, "mm"),
                ("tower_width", "Tower width", 18, 10, 50, "mm"), ("bolt_spacing", "Bolt spacing", 32, 12, 80, "mm"), ("bolt_hole", "Bolt hole", 5.5, 3, 11, "mm")],
        build="""d=p['shaft_bore']; hc=p['center_height']; W=p['width']; H=p['height']; G=p['base_thickness']; T=p['tower_width']; c=T*.18
prof=Rectangle(W,G,align=(Align.CENTER,Align.MIN))+Polygon((-T/2,0),(T/2,0),(T/2,H-c),(T/2-c,H),(-T/2+c,H),(-T/2,H-c),align=None)
prof=prof-Pos(0,hc)*Circle(d/2)-Pos(0,(hc+H)/2)*Rectangle(1,H-hc)
body=xz(prof,p['length'])-holes([(-p['bolt_spacing']/2,0),(p['bolt_spacing']/2,0)],p['bolt_hole'],G)
return body-xcyl(min(4.5,(H-hc-d/2)*.6),T+2,0,0,(hc+d/2+H)/2)""",
        sizes=[s("SK8", shaft_bore=8, center_height=20, width=42, length=14, height=32.8, base_thickness=6, tower_width=18, bolt_spacing=32, bolt_hole=5.5),
               s("SK10", shaft_bore=10, center_height=20, width=42, length=14, height=32.8, base_thickness=6, tower_width=18, bolt_spacing=32, bolt_hole=5.5),
               s("SK12", shaft_bore=12, center_height=23, width=42, length=14, height=37.5, base_thickness=6, tower_width=20, bolt_spacing=32, bolt_hole=5.5),
               s("SK16", shaft_bore=16, center_height=27, width=48, length=16, height=44, base_thickness=8, tower_width=25, bolt_spacing=38, bolt_hole=5.5),
               s("SK20", shaft_bore=20, center_height=31, width=60, length=20, height=51, base_thickness=10, tower_width=30, bolt_spacing=45, bolt_hole=6.6),
               s("SK25", shaft_bore=25, center_height=35, width=70, length=24, height=60, base_thickness=12, tower_width=38, bolt_spacing=56, bolt_hole=6.6),
               s("SK30", shaft_bore=30, center_height=42, width=84, length=28, height=70, base_thickness=12, tower_width=44, bolt_spacing=64, bolt_hole=9)],
        mates="Bore holds a precision rod of the same diameter (SK8 → 8 mm rod) along Y; base takes two M5 (SK8–16) bolts"),
    "sc_linear_block": dict(title="Linear bearing block (SCxUU)", category="Linear motion", color=ALUMINIUM, metallic=.2, density=3500, multi=True,
        summary="Aluminium pillow block housing an LM-UU bearing, shaft along Y (SC8UU: 8 mm shaft, 34 × 30 × 22 by default)",
        params=[("rod_bore", "Shaft diameter", 8, 3, 30, "mm"), ("bearing_diameter", "Bearing OD", 15, 7, 45, "mm"), ("center_height", "Shaft centre height", 11, 5, 35, "mm"),
                ("width", "Width", 34, 15, 90, "mm"), ("length", "Length", 30, 12, 80, "mm"), ("height", "Height", 22, 10, 60, "mm"),
                ("hole_spacing", "Hole spacing across", 24, 8, 70, "mm"), ("hole_pitch", "Hole spacing along", 18, 6, 60, "mm"), ("hole_diameter", "Thread size (M)", 4, 2, 8, "mm")],
        build=f"""W=p['width']; L=p['length']; H=p['height']; hc=p['center_height']; bd=p['bearing_diameter']; hd=p['hole_diameter']
x=p['hole_spacing']/2; y=p['hole_pitch']/2; dep=min(H*.6,3*hd)
body=box(W,L,H)-ycyl(bd,L+1,0,0,hc)-holes([(-x,-y),(-x,y),(x,-y),(x,y)],hd,dep,H-dep)
bearing=ycyl(bd,L,0,0,hc)-ycyl(p['rod_bore'],L+1,0,0,hc)
return Compound(children=[paint(body,{ALUMINIUM},'housing'),paint(bearing,{STEEL},'LM bearing')])""",
        sizes=[s("SC6UU", rod_bore=6, bearing_diameter=12, center_height=9, width=30, length=25, height=18, hole_spacing=20, hole_pitch=15, hole_diameter=4),
               s("SC8UU", rod_bore=8, bearing_diameter=15, center_height=11, width=34, length=30, height=22, hole_spacing=24, hole_pitch=18, hole_diameter=4),
               s("SC10UU", rod_bore=10, bearing_diameter=19, center_height=13, width=40, length=35, height=26, hole_spacing=28, hole_pitch=21, hole_diameter=5),
               s("SC12UU", rod_bore=12, bearing_diameter=21, center_height=15, width=42, length=36, height=28, hole_spacing=30.5, hole_pitch=26, hole_diameter=5),
               s("SC16UU", rod_bore=16, bearing_diameter=28, center_height=19, width=50, length=44, height=38.5, hole_spacing=36, hole_pitch=34, hole_diameter=5),
               s("SC20UU", rod_bore=20, bearing_diameter=32, center_height=21, width=54, length=50, height=41, hole_spacing=40, hole_pitch=40, hole_diameter=6),
               s("SC25UU", rod_bore=25, bearing_diameter=40, center_height=26, width=76, length=67, height=51.5, hole_spacing=54, hole_pitch=50, hole_diameter=8),
               s("SC30UU", rod_bore=30, bearing_diameter=45, center_height=30, width=78, length=72, height=59.5, hole_spacing=58, hole_pitch=58, hole_diameter=8)],
        note="Slider-mate it on a precision rod of the shaft diameter",
        mates="Runs on a precision rod of the shaft diameter (SC8UU → 8 mm rod); the top takes four M4 screws on 24 × 18 mm"),
    "flanged_linear_bearing": dict(title="Flanged linear bearing (LMF-UU)", category="Linear motion", color=STEEL, metallic=.35, density=6500,
        summary="Round-flange ball bushing, flange at the bottom (LMF8UU: 8 × 15 × 24, Ø32 flange by default)",
        params=[("diameter", "Body diameter", 15, 6, 60, "mm"), ("inner_diameter", "Bore (shaft)", 8, 3, 50, "mm"), ("height", "Length", 24, 10, 120, "mm"),
                ("flange_diameter", "Flange diameter", 32, 12, 100, "mm"), ("flange_thickness", "Flange thickness", 5, 2, 15, "mm"),
                ("bolt_circle", "Bolt circle", 24, 8, 90, "mm"), ("bolt_hole", "Bolt hole", 3.5, 2, 9, "mm")],
        build="""D=p['diameter']; h=p['height']; ft=p['flange_thickness']
body=cyl(p['flange_diameter'],ft)+cyl(D,h-ft,ft)
for z in (ft+(h-ft)*.25,h-(h-ft)*.2):
    body=body-tube(D+1,D-.9,min(1.1,h*.05),z)
return body-holes(polar(4,p['bolt_circle']/2,45),p['bolt_hole'],ft)-cyl(p['inner_diameter'],h)""",
        sizes=[s("LMF6UU", diameter=12, inner_diameter=6, height=19, flange_diameter=28, flange_thickness=5, bolt_circle=20, bolt_hole=3.5),
               s("LMF8UU", diameter=15, inner_diameter=8, height=24, flange_diameter=32, flange_thickness=5, bolt_circle=24, bolt_hole=3.5),
               s("LMF8LUU (long)", diameter=15, inner_diameter=8, height=45, flange_diameter=32, flange_thickness=5, bolt_circle=24, bolt_hole=3.5),
               s("LMF10UU", diameter=19, inner_diameter=10, height=29, flange_diameter=40, flange_thickness=6, bolt_circle=29, bolt_hole=4.5),
               s("LMF12UU", diameter=21, inner_diameter=12, height=30, flange_diameter=42, flange_thickness=6, bolt_circle=32, bolt_hole=4.5),
               s("LMF12LUU (long)", diameter=21, inner_diameter=12, height=57, flange_diameter=42, flange_thickness=6, bolt_circle=32, bolt_hole=4.5),
               s("LMF16UU", diameter=28, inner_diameter=16, height=37, flange_diameter=48, flange_thickness=6, bolt_circle=38, bolt_hole=4.5),
               s("LMF20UU", diameter=32, inner_diameter=20, height=42, flange_diameter=54, flange_thickness=8, bolt_circle=43, bolt_hole=5.5),
               s("LMF25UU", diameter=40, inner_diameter=25, height=59, flange_diameter=62, flange_thickness=8, bolt_circle=51, bolt_hole=5.5),
               s("LMF30UU", diameter=45, inner_diameter=30, height=64, flange_diameter=74, flange_thickness=10, bolt_circle=60, bolt_hole=6.6)],
        note="Slider-mate the bore on a precision rod of the same diameter",
        mates="Bore runs on a precision rod of its size (LMF8UU → 8 mm); flange takes four M3 (LMF6/8) or M4 screws"),
    "lead_screw": dict(title="Lead screw (trapezoidal)", category="Linear motion", color=STAINLESS, metallic=.35, density=7900,
        summary="Acme/trapezoidal lead screw, axis vertical (T8: 8 mm, 2 mm pitch, 8 mm lead, 300 mm by default)",
        params=[("diameter", "Diameter", 8, 4, 40, "mm"), ("height", "Length", 300, 20, 1500, "mm"), ("pitch", "Thread pitch", 2, .5, 10, "mm"),
                ("lead", "Lead (travel per turn)", 8, .5, 40, "mm")],
        build="""d=p['diameter']; L=p['height']; P=max(p['pitch'],L/70); n=int(L/P); r=d/2; ri=r-min(p['pitch']*.5,d*.12)
pts=[(0,0),(ri,0)]
for i in range(n):
    z=i*P
    pts+=[(ri,z+P*.1),(r,z+P*.35),(r,z+P*.65),(ri,z+P*.9)]
return turned(pts+[(ri,L),(0,L)])""",
        sizes=[s("T6 × 1 (single start) × 200", diameter=6, height=200, pitch=1, lead=1), s("T8 × 2 (single start) × 300", diameter=8, height=300, pitch=2, lead=2),
               s("T8 × 4 (2-start) × 400", diameter=8, height=400, pitch=2, lead=4), s("T8 × 8 (4-start) × 300", diameter=8, height=300, pitch=2, lead=8),
               s("T8 × 8 × 500", diameter=8, height=500, pitch=2, lead=8), s("Tr10 × 2 × 500", diameter=10, height=500, pitch=2, lead=2),
               s("Tr12 × 3 × 500", diameter=12, height=500, pitch=3, lead=3), s("Tr16 × 4 × 600", diameter=16, height=600, pitch=4, lead=4),
               s("Tr20 × 4 × 800", diameter=20, height=800, pitch=4, lead=4)],
        note="Rings show the thread pitch (no helix); give the nut a Lead-screw drive with this lead. Very long screws are drawn with fewer, wider rings",
        mates="Diameter × lead decides the nut (T8 × 8 takes a T8 8 mm-lead nut); the plain ends fit 8 mm couplers and bearings"),
    "lead_screw_nut": dict(title="Lead screw nut (flanged)", category="Linear motion", color=BRASS, metallic=.4, density=8500,
        summary="Brass flange nut for a trapezoidal lead screw, flange at the bottom (T8: Ø22 flange, Ø10.2 body, 15 long by default)",
        params=[("inner_diameter", "Screw diameter", 8, 4, 40, "mm"), ("diameter", "Body diameter", 10.2, 6, 60, "mm"), ("height", "Overall length", 15, 6, 80, "mm"),
                ("flange_diameter", "Flange diameter", 22, 10, 100, "mm"), ("flange_thickness", "Flange thickness", 3.5, 1.5, 15, "mm"),
                ("bolt_circle", "Bolt circle", 16, 7, 90, "mm"), ("bolt_hole", "Bolt hole", 3.5, 1.5, 9, "mm")],
        build="""h=p['height']; ft=p['flange_thickness']
body=cyl(p['flange_diameter'],ft)+cyl(p['diameter'],h-ft,ft)
return body-holes(polar(4,p['bolt_circle']/2,45),p['bolt_hole'],ft)-cyl(p['inner_diameter'],h)""",
        sizes=[s("T6 (typical)", inner_diameter=6, diameter=9.5, height=13, flange_diameter=19, flange_thickness=3, bolt_circle=14, bolt_hole=3),
               s("T8 (Ø22 flange)", inner_diameter=8, diameter=10.2, height=15, flange_diameter=22, flange_thickness=3.5, bolt_circle=16, bolt_hole=3.5),
               s("Tr10 (typical)", inner_diameter=10, diameter=15, height=20, flange_diameter=28, flange_thickness=4, bolt_circle=21, bolt_hole=3.5),
               s("Tr12 (typical)", inner_diameter=12, diameter=18, height=25, flange_diameter=32, flange_thickness=5, bolt_circle=24, bolt_hole=4.5),
               s("Tr16 (typical)", inner_diameter=16, diameter=25, height=35, flange_diameter=42, flange_thickness=6, bolt_circle=33, bolt_hole=4.5),
               s("Tr20 (typical)", inner_diameter=20, diameter=32, height=40, flange_diameter=52, flange_thickness=8, bolt_circle=42, bolt_hole=5.5)],
        mates="Bore threads onto the lead screw of the same diameter and lead; flange takes four M3 screws (T8) on Ø16"),
    "ball_screw_nut": dict(title="Ball screw nut (SFU)", category="Linear motion", color=STEEL, metallic=.35, density=7850,
        summary="Flanged ball nut, DIN 69051 form B style flange with flats, flange at the bottom (SFU1605: 16 mm screw, 5 mm lead by default)",
        params=[("inner_diameter", "Screw diameter", 16, 8, 50, "mm"), ("diameter", "Body diameter", 28, 14, 80, "mm"), ("height", "Nut length", 42, 15, 120, "mm"),
                ("flange_diameter", "Flange diameter", 48, 24, 120, "mm"), ("flange_thickness", "Flange thickness", 10, 4, 20, "mm"),
                ("bolt_circle", "Bolt circle", 38, 18, 100, "mm"), ("bolt_hole", "Bolt hole", 5.5, 3, 11, "mm"), ("flat_width", "Width across flange flats", 40, 18, 110, "mm")],
        build="""h=p['height']; ft=p['flange_thickness']; fd=p['flange_diameter']; r=p['bolt_circle']/2
fl=(Circle(fd/2)&Rectangle(fd,p['flat_width']))-circles([(r*cos(radians(a)),r*sin(radians(a))) for a in (0,45,135,180,225,315)],p['bolt_hole'])
body=extrude(fl,ft)+cyl(p['diameter'],h-ft,ft)
return body-cyl(p['inner_diameter'],h)""",
        sizes=[s("SFU1204 (12 mm, 4 lead)", inner_diameter=12, diameter=22, height=35, flange_diameter=42, flange_thickness=8, bolt_circle=32, bolt_hole=4.5, flat_width=30),
               s("SFU1605 (16 mm, 5 lead)", inner_diameter=16, diameter=28, height=42, flange_diameter=48, flange_thickness=10, bolt_circle=38, bolt_hole=5.5, flat_width=40),
               s("SFU1610 (16 mm, 10 lead)", inner_diameter=16, diameter=28, height=57, flange_diameter=48, flange_thickness=10, bolt_circle=38, bolt_hole=5.5, flat_width=40),
               s("SFU2005 (20 mm, 5 lead)", inner_diameter=20, diameter=36, height=51, flange_diameter=58, flange_thickness=10, bolt_circle=47, bolt_hole=6.6, flat_width=44),
               s("SFU2505 (25 mm, 5 lead)", inner_diameter=25, diameter=40, height=51, flange_diameter=62, flange_thickness=10, bolt_circle=51, bolt_hole=6.6, flat_width=48),
               s("SFU3205 (32 mm, 5 lead)", inner_diameter=32, diameter=50, height=52, flange_diameter=80, flange_thickness=12, bolt_circle=65, bolt_hole=9, flat_width=62)],
        note="Give it a Lead-screw drive with the SFU lead (last two digits) on a screw of the same diameter",
        mates="Runs on the ball screw of the same diameter and lead (SFU1605 → 16 mm, 5 mm lead); BK12/BF12 end supports carry that screw"),
    "screw_end_support": dict(title="Ball screw end support (BK/BF)", category="Linear motion", color=BLACK_ANODISED, metallic=.2, density=7000, multi=True,
        summary="Bearing block for a ball screw end, screw axis along Y; BK = fixed side, BF = floating side (BK12 by default)",
        params=[("shaft_bore", "Bearing bore", 10, 6, 30, "mm"), ("center_height", "Shaft centre height", 25, 12, 50, "mm"), ("width", "Base width", 60, 40, 120, "mm"),
                ("length", "Thickness along screw", 25, 15, 50, "mm"), ("height", "Overall height", 43, 25, 80, "mm"), ("block_width", "Block width", 34, 20, 70, "mm"),
                ("shoulder_height", "Shoulder height", 25, 8, 50, "mm"), ("bolt_spacing", "Bolt spacing", 46, 30, 100, "mm"), ("bolt_hole", "Bolt hole", 6.6, 4, 11, "mm")],
        build=f"""d=p['shaft_bore']; hc=p['center_height']; L=p['length']; sh=p['shoulder_height']; bo=d*1.6+10; X=p['bolt_hole']
prof=Rectangle(p['block_width'],p['height'],align=(Align.CENTER,Align.MIN))+Rectangle(p['width'],sh,align=(Align.CENTER,Align.MIN))
body=xz(prof-Pos(0,hc)*Circle(bo/2),L)
pts=[(-p['bolt_spacing']/2,0),(p['bolt_spacing']/2,0)]
body=body-holes(pts,X,sh)-holes(pts,X*1.65,X*.75,sh-X*.75)
bearing=ycyl(bo,L-2,0,0,hc)-ycyl(d,L,0,0,hc)
return Compound(children=[paint(body,{BLACK_ANODISED},'housing'),paint(bearing,{STEEL},'bearings')])""",
        sizes=[s("BK10 (fixed, 10 mm)", shaft_bore=10, center_height=22, width=60, length=25, height=39, block_width=34, shoulder_height=22, bolt_spacing=46, bolt_hole=6.6),
               s("BK12 (fixed, 12 mm)", shaft_bore=12, center_height=25, width=60, length=25, height=43, block_width=34, shoulder_height=25, bolt_spacing=46, bolt_hole=6.6),
               s("BK15 (fixed, 15 mm)", shaft_bore=15, center_height=28, width=70, length=27, height=48, block_width=40, shoulder_height=28, bolt_spacing=54, bolt_hole=6.6),
               s("BK17 (fixed, 17 mm)", shaft_bore=17, center_height=39, width=86, length=35, height=64, block_width=50, shoulder_height=39, bolt_spacing=68, bolt_hole=9),
               s("BK20 (fixed, 20 mm)", shaft_bore=20, center_height=34, width=88, length=35, height=60, block_width=52, shoulder_height=34, bolt_spacing=70, bolt_hole=9),
               s("BF10 (floating, 8 mm)", shaft_bore=8, center_height=22, width=60, length=20, height=39, block_width=34, shoulder_height=22, bolt_spacing=46, bolt_hole=6.6),
               s("BF12 (floating, 10 mm)", shaft_bore=10, center_height=25, width=60, length=20, height=43, block_width=34, shoulder_height=25, bolt_spacing=46, bolt_hole=6.6),
               s("BF15 (floating, 15 mm)", shaft_bore=15, center_height=28, width=70, length=20, height=48, block_width=40, shoulder_height=28, bolt_spacing=54, bolt_hole=6.6),
               s("BF17 (floating, 17 mm)", shaft_bore=17, center_height=39, width=86, length=23, height=64, block_width=50, shoulder_height=39, bolt_spacing=68, bolt_hole=9),
               s("BF20 (floating, 20 mm)", shaft_bore=20, center_height=34, width=88, length=26, height=60, block_width=52, shoulder_height=34, bolt_spacing=70, bolt_hole=9)],
        mates="Bore takes the machined screw end (BK12/BF12 for SFU16xx screws, BK10/BF10 for SFU12xx); two M6 or M8 bolts hold it down"),
    # ================================================================ shafts & couplings
    "d_shaft": dict(title="D-shaft", category="Shafts & couplings", color=STEEL, metallic=.35, density=7850,
        summary="Round shaft with a flat for set screws and D-bores (5 mm NEMA 17 shaft, 0.5 mm flat by default)",
        params=[("diameter", "Diameter", 5, 2, 25, "mm"), ("height", "Length", 50, 5, 1000, "mm"), ("flat_depth", "Flat depth", .5, .1, 5, "mm"),
                ("flat_length", "Flat length (from top)", 20, 1, 1000, "mm")],
        build="""d=p['diameter']; h=p['height']; fl=min(p['flat_length'],h)
return cyl(d,h)-box(d,d,fl,d-p['flat_depth'],0,h-fl)""",
        sizes=[s("3 mm (N20, 2.5 across flat)", diameter=3, height=10, flat_depth=.5, flat_length=9), s("4 mm (3.5 across flat)", diameter=4, height=30, flat_depth=.5, flat_length=15),
               s("5 mm (NEMA 17, 4.5 across flat)", diameter=5, height=24, flat_depth=.5, flat_length=20), s("6 mm (5.5 across flat)", diameter=6, height=50, flat_depth=.5, flat_length=25),
               s("6.35 mm (¼\" NEMA 23, 5.8 across flat)", diameter=6.35, height=21, flat_depth=.55, flat_length=15),
               s("¼\" D-shaft × 300 (full flat)", diameter=6.35, height=300, flat_depth=.55, flat_length=300),
               s("8 mm (NEMA 23/24, 7.5 across flat)", diameter=8, height=24, flat_depth=.5, flat_length=20),
               s("10 mm (9.5 across flat)", diameter=10, height=100, flat_depth=.5, flat_length=30), s("12 mm (11 across flat)", diameter=12, height=150, flat_depth=1, flat_length=40)],
        mates="Diameter decides the bore (5 mm into a 5 mm D-bore or coupler); set screws bite on the flat"),
    "keyed_shaft": dict(title="Keyed shaft", category="Shafts & couplings", color=STEEL, metallic=.35, density=7850,
        summary="Shaft with a DIN 6885 keyway open at the top (12 mm shaft, 4 × 2.5 keyway by default)",
        params=[("diameter", "Diameter", 12, 6, 60, "mm"), ("height", "Length", 80, 10, 1000, "mm"), ("key_width", "Key width", 4, 2, 18, "mm"),
                ("key_depth", "Keyway depth", 2.5, 1, 7, "mm"), ("keyway_length", "Keyway length", 25, 5, 200, "mm")],
        build="""d=p['diameter']; h=p['height']; b=p['key_width']; t=p['key_depth']; kl=min(p['keyway_length'],h)
slot=Plane.YZ.offset(d/2-t)*SlotOverall(kl+b,b,rotation=90)
return cyl(d,h)-Pos(0,0,h-kl/2+b/2)*extrude(slot,amount=t+1)""",
        sizes=[s("8 mm (2 × 1.2 key)", diameter=8, height=50, key_width=2, key_depth=1.2, keyway_length=15),
               s("10 mm (3 × 1.8 key)", diameter=10, height=60, key_width=3, key_depth=1.8, keyway_length=20),
               s("12 mm (4 × 2.5 key)", diameter=12, height=80, key_width=4, key_depth=2.5, keyway_length=25),
               s("15 mm (5 × 3 key)", diameter=15, height=100, key_width=5, key_depth=3, keyway_length=30),
               s("16 mm (5 × 3 key)", diameter=16, height=100, key_width=5, key_depth=3, keyway_length=30),
               s("20 mm (6 × 3.5 key)", diameter=20, height=120, key_width=6, key_depth=3.5, keyway_length=36),
               s("25 mm (8 × 4 key)", diameter=25, height=150, key_width=8, key_depth=4, keyway_length=45),
               s("30 mm (8 × 4 key)", diameter=30, height=180, key_width=8, key_depth=4, keyway_length=50),
               s("35 mm (10 × 5 key)", diameter=35, height=200, key_width=10, key_depth=5, keyway_length=56),
               s("40 mm (12 × 5 key)", diameter=40, height=220, key_width=12, key_depth=5, keyway_length=63),
               s("50 mm (14 × 5.5 key)", diameter=50, height=250, key_width=14, key_depth=5.5, keyway_length=70)],
        mates="Diameter and key width decide it: a 12 mm shaft takes hubs bored 12 mm with a 4 mm keyway (DIN 6885 A key 4 × 4)"),
    "hex_shaft": dict(title="Hex shaft", category="Shafts & couplings", color=STEEL, metallic=.35, density=7850,
        summary="Hexagonal drive shaft, optionally with turned corners and a through bore (½\" FRC hex, 150 mm by default)",
        params=[("across_flats", "Across flats", 12.7, 3, 40, "mm"), ("height", "Length", 150, 5, 1500, "mm"),
                ("corner_diameter", "Turned corner diameter (0 = sharp)", 0, 0, 46, "mm"), ("bore_diameter", "Through bore (0 = solid)", 0, 0, 25, "mm")],
        build="""af=p['across_flats']; h=p['height']; sh=hexagon(af,h)
if p['corner_diameter']>0:
    sh=sh&cyl(p['corner_diameter'],h)
if p['bore_diameter']>0:
    sh=sh-cyl(p['bore_diameter'],h)
return sh""",
        sizes=[s("¼\" hex (6.35)", across_flats=6.35, height=150, corner_diameter=0, bore_diameter=0), s("8 mm hex", across_flats=8, height=150, corner_diameter=0, bore_diameter=0),
               s("⅜\" hex (9.53)", across_flats=9.525, height=200, corner_diameter=0, bore_diameter=0), s("10 mm hex", across_flats=10, height=200, corner_diameter=0, bore_diameter=0),
               s("½\" hex (12.7, FRC)", across_flats=12.7, height=300, corner_diameter=0, bore_diameter=0),
               s("½\" rounded hex (Ø13.97 corners)", across_flats=12.7, height=300, corner_diameter=13.97, bore_diameter=0),
               s("½\" rounded hex, Ø5.1 bore", across_flats=12.7, height=300, corner_diameter=13.97, bore_diameter=5.1),
               s("⅝\" hex (15.88)", across_flats=15.875, height=300, corner_diameter=0, bore_diameter=0), s("¾\" hex (19.05)", across_flats=19.05, height=300, corner_diameter=0, bore_diameter=0),
               s("22 mm hex", across_flats=22, height=300, corner_diameter=0, bore_diameter=0)],
        mates="Across-flats decides the hex bore it drives (½\" hex hubs, bearings and sprockets)"),
    "jaw_coupler": dict(title="Jaw coupling (spider)", category="Shafts & couplings", color=ALUMINIUM, metallic=.2, density=2500, multi=True,
        summary="Two aluminium jaw hubs with an elastomer spider (D25 × 30, 5 mm to 8 mm by default)",
        params=[("diameter", "Outer diameter", 25, 10, 80, "mm"), ("height", "Overall length", 30, 12, 120, "mm"), ("bore_diameter", "Lower bore", 5, 2, 40, "mm"),
                ("inner_diameter", "Upper bore", 8, 2, 40, "mm"), ("jaws", "Jaws per hub", 3, 2, 6, "count")],
        build=f"""D=p['diameter']; H=p['height']; n=int(round(p['jaws'])); jh=H*.3; hb=(H-jh)/2; ri=D*.22
def jaws(a0):
    wedges=[]
    for i in range(n):
        a=radians(a0+360*i/n); da=pi/n*.42
        wedges.append(Polygon((0,0),(D*cos(a-da),D*sin(a-da)),(D*cos(a+da),D*sin(a+da)),align=None))
    return (Circle(D/2)-Circle(ri))&(wedges[0]+wedges[1:])
lower=cyl(D,hb)+Pos(0,0,hb)*extrude(jaws(0),jh)-cyl(p['bore_diameter'],hb)
upper=cyl(D,hb,hb+jh)+Pos(0,0,hb)*extrude(jaws(180/n),jh)-cyl(p['inner_diameter'],hb,hb+jh)
lower=lower-xcyl(min(3,hb*.5),D/2,D/4,0,hb/2)
upper=upper-xcyl(min(3,hb*.5),D/2,D/4,0,H-hb/2)
spider=Pos(0,0,hb)*extrude(Circle(D*.48)-Circle(max(p['bore_diameter'],p['inner_diameter'])/2+.5)-jaws(0)-jaws(180/n),jh)
return Compound(children=[paint(lower,{ALUMINIUM},'hub'),paint(spider,{RED},'spider'),paint(upper,{ALUMINIUM},'hub')])""",
        sizes=[s("D20 L30, 5–5 mm", diameter=20, height=30, bore_diameter=5, inner_diameter=5), s("D20 L30, 5–8 mm", diameter=20, height=30, bore_diameter=5, inner_diameter=8),
               s("D25 L30, 5–8 mm (NEMA 17 to T8)", diameter=25, height=30, bore_diameter=5, inner_diameter=8),
               s("D25 L30, 6.35–8 mm", diameter=25, height=30, bore_diameter=6.35, inner_diameter=8), s("D30 L35, 8–10 mm", diameter=30, height=35, bore_diameter=8, inner_diameter=10),
               s("D30 L40, 8–12 mm", diameter=30, height=40, bore_diameter=8, inner_diameter=12), s("D40 L50, 10–14 mm", diameter=40, height=50, bore_diameter=10, inner_diameter=14),
               s("D40 L50, 12–16 mm", diameter=40, height=50, bore_diameter=12, inner_diameter=16)],
        note="Flexible coupling: mate each bore Revolute/Fixed to its shaft; the spider takes small misalignment",
        mates="Each hub bore fits its own shaft (default 5 mm motor shaft to 8 mm lead screw)"),
    "oldham_coupler": dict(title="Oldham coupling", category="Shafts & couplings", color=ALUMINIUM, metallic=.2, density=2300, multi=True,
        summary="Two tenon hubs and a slotted acetal centre disc for parallel offset (Ø25 × 29, 5 mm to 8 mm by default)",
        params=[("diameter", "Outer diameter", 25, 10, 60, "mm"), ("height", "Overall length", 29, 10, 80, "mm"), ("bore_diameter", "Lower bore", 5, 2, 30, "mm"),
                ("inner_diameter", "Upper bore", 8, 2, 30, "mm")],
        build=f"""D=p['diameter']; H=p['height']; td=H*.22; tt=td*.35; hh=(H-td)/2; w=max(D*.32,max(p['bore_diameter'],p['inner_diameter'])+2)
lower=cyl(D,hh)+(box(D,w,tt,0,0,hh)&cyl(D,tt,hh))-cyl(p['bore_diameter'],hh+tt)
upper=cyl(D,hh,hh+td)+(box(w,D,tt,0,0,hh+td-tt)&cyl(D,tt,hh+td-tt))-cyl(p['inner_diameter'],hh+tt,hh+td-tt)
disc=cyl(D,td,hh)-box(D+1,w,tt,0,0,hh)-box(w,D+1,tt,0,0,hh+td-tt)
return Compound(children=[paint(lower,{ALUMINIUM},'hub'),paint(disc,{BLACK},'acetal disc'),paint(upper,{ALUMINIUM},'hub')])""",
        sizes=[s("Ø16 × 23, 3–5 mm (typical)", diameter=16, height=23, bore_diameter=3, inner_diameter=5), s("Ø20 × 25, 5–5 mm (typical)", diameter=20, height=25, bore_diameter=5, inner_diameter=5),
               s("Ø25 × 29, 5–8 mm (typical)", diameter=25, height=29, bore_diameter=5, inner_diameter=8), s("Ø25 × 29, 6.35–8 mm (typical)", diameter=25, height=29, bore_diameter=6.35, inner_diameter=8),
               s("Ø32 × 37, 8–10 mm (typical)", diameter=32, height=37, bore_diameter=8, inner_diameter=10), s("Ø40 × 45, 10–14 mm (typical)", diameter=40, height=45, bore_diameter=10, inner_diameter=14)],
        mates="Each hub bore fits its own shaft; the disc takes parallel offset between them"),
    "universal_joint": dict(title="Universal joint (single)", category="Shafts & couplings", color=STEEL, metallic=.35, density=7850, multi=True,
        summary="DIN 808 single Cardan joint: two yokes and a cross (Ø16 × 62, 8 mm bores by default)",
        params=[("diameter", "Outer diameter", 16, 8, 60, "mm"), ("height", "Overall length", 62, 20, 200, "mm"), ("bore_diameter", "Lower bore", 8, 2, 40, "mm"),
                ("inner_diameter", "Upper bore", 8, 2, 40, "mm")],
        build=f"""D=p['diameter']; H=p['height']; t=D*.2; w=D*.55; c=H/2; hub=c-D*.4; eh=c+D*.35-hub
def yoke(b):
    ears=(box(D+2,w,eh,0,0,hub)&cyl(D,eh,hub))-box(D-2*t,w+1,eh,0,0,hub)-xcyl(D*.3,D+1,0,0,c)
    return (cyl(D,hub)-cyl(b,hub))+ears
lower=yoke(p['bore_diameter'])
upper=Pos(0,0,H)*Rot(0,180,0)*Rot(0,0,90)*yoke(p['inner_diameter'])
k=D-2*t-.6
cross=box(k,k,k,0,0,c-k/2)+xcyl(D*.3,D-.4,0,0,c)+ycyl(D*.3,D-.4,0,0,c)
return Compound(children=[paint(lower,{STEEL},'yoke'),paint(cross,{BLACK_OXIDE},'cross'),paint(upper,{STEEL},'yoke')])""",
        sizes=[s("DIN 808 Ø16 × 62, 8 mm", diameter=16, height=62, bore_diameter=8, inner_diameter=8), s("DIN 808 Ø20 × 68, 10 mm", diameter=20, height=68, bore_diameter=10, inner_diameter=10),
               s("DIN 808 Ø25 × 74, 12 mm", diameter=25, height=74, bore_diameter=12, inner_diameter=12), s("DIN 808 Ø32 × 86, 16 mm", diameter=32, height=86, bore_diameter=16, inner_diameter=16),
               s("DIN 808 Ø40 × 108, 20 mm", diameter=40, height=108, bore_diameter=20, inner_diameter=20), s("DIN 808 Ø50 × 140, 25 mm", diameter=50, height=140, bore_diameter=25, inner_diameter=25)],
        note="Keep the joint angle under about 45°; a single joint does not transmit constant speed at an angle",
        mates="Each bore fits its own shaft (DIN 808 Ø16 → 8 mm H7, pinned or keyed)"),
    "pillow_block_bearing": dict(title="Pillow block bearing", category="Shafts & couplings", color=HOUSING_GREY, metallic=.3, density=7000, multi=True,
        summary="Mounted bearing unit with the shaft along Y (KP08: 8 mm shaft at 15 mm height by default; UCP20x cast iron sizes)",
        params=[("shaft_bore", "Shaft bore", 8, 5, 60, "mm"), ("center_height", "Shaft centre height", 15, 8, 80, "mm"), ("width", "Base length", 55, 30, 250, "mm"),
                ("depth", "Base width (along shaft)", 13, 8, 70, "mm"), ("height", "Overall height", 28, 15, 150, "mm"), ("base_thickness", "Base thickness", 5, 3, 30, "mm"),
                ("bolt_spacing", "Bolt spacing", 42, 20, 200, "mm"), ("bolt_hole", "Bolt hole", 5, 3, 25, "mm"), ("bearing_diameter", "Bearing OD", 22, 10, 100, "mm")],
        build=f"""d=p['shaft_bore']; hc=p['center_height']; W=p['width']; A=p['depth']; G=p['base_thickness']; R=p['height']-hc; bo=p['bearing_diameter']; N=p['bolt_hole']
prof=Rectangle(W,G,align=(Align.CENTER,Align.MIN))+Pos(0,hc)*Circle(R)+Polygon((-R*1.1,G/2),(R*1.1,G/2),(R*.8,hc),(-R*.8,hc),align=None)
housing=xz(prof-Pos(0,hc)*Circle(bo/2),A)
slots=Pos(-p['bolt_spacing']/2,0)*SlotOverall(N*1.4,N)+Pos(p['bolt_spacing']/2,0)*SlotOverall(N*1.4,N)
housing=housing-extrude(slots,G)
bearing=ycyl(bo,A,0,0,hc)-ycyl(d,A+5,0,0,hc)+ycyl(d+(bo-d)*.35,A+4,0,0,hc)-ycyl(d,A+5,0,0,hc)
return Compound(children=[paint(housing,{HOUSING_GREY},'housing'),paint(bearing,{STEEL},'bearing insert')])""",
        sizes=[s("KP08 (8 mm, zinc alloy)", shaft_bore=8, center_height=15, width=55, depth=13, height=28, base_thickness=5, bolt_spacing=42, bolt_hole=5, bearing_diameter=22),
               s("UCP201 (12 mm)", shaft_bore=12, center_height=33.3, width=127, depth=38, height=65, base_thickness=14, bolt_spacing=95, bolt_hole=13, bearing_diameter=47),
               s("UCP204 (20 mm)", shaft_bore=20, center_height=33.3, width=127, depth=38, height=65, base_thickness=14, bolt_spacing=95, bolt_hole=13, bearing_diameter=47),
               s("UCP205 (25 mm)", shaft_bore=25, center_height=36.5, width=140, depth=38, height=71, base_thickness=15, bolt_spacing=105, bolt_hole=13, bearing_diameter=52),
               s("UCP206 (30 mm)", shaft_bore=30, center_height=42.9, width=165, depth=48, height=83, base_thickness=17, bolt_spacing=121, bolt_hole=17, bearing_diameter=62),
               s("UCP207 (35 mm)", shaft_bore=35, center_height=47.6, width=167, depth=48, height=93, base_thickness=18, bolt_spacing=127, bolt_hole=17, bearing_diameter=72),
               s("UCP208 (40 mm)", shaft_bore=40, center_height=49.2, width=184, depth=54, height=98, base_thickness=18, bolt_spacing=137, bolt_hole=17, bearing_diameter=80)],
        mates="Bore takes a shaft of the same diameter along Y (KP08 → 8 mm, UCP204 → 20 mm) held by the insert's set screws"),
    "flange_bearing": dict(title="Flange bearing (2-bolt)", category="Shafts & couplings", color=HOUSING_GREY, metallic=.3, density=7000, multi=True,
        summary="Oval 2-bolt flange bearing unit lying flat, shaft vertical (KFL08: 8 mm, 37 mm bolt spacing by default)",
        params=[("inner_diameter", "Shaft bore", 8, 5, 60, "mm"), ("width", "Length (bolt axis)", 48, 30, 250, "mm"), ("depth", "Width", 27, 15, 150, "mm"),
                ("height", "Overall height", 13, 6, 60, "mm"), ("flange_thickness", "Flange thickness", 5, 2, 25, "mm"), ("bolt_spacing", "Bolt spacing", 37, 20, 200, "mm"),
                ("bolt_hole", "Bolt hole", 4.8, 3, 25, "mm"), ("bearing_diameter", "Bearing OD", 22, 10, 100, "mm")],
        build=f"""L=p['width']; Wd=p['depth']; H=p['height']; ft=p['flange_thickness']; J=p['bolt_spacing']/2; re=(L-2*J)/2; bo=p['bearing_diameter']
fl=Circle(Wd/2)+Pos(-J,0)*Circle(re)+Pos(J,0)*Circle(re)+Polygon((-J,re),(0,Wd/2),(J,re),(J,-re),(0,-Wd/2),(-J,-re),align=None)
fl=fl-circles([(-J,0),(J,0)],p['bolt_hole'])
housing=extrude(fl,ft,dir=(0,0,1))+cyl(min(bo+2*max(2,bo*.12),Wd),H-ft,ft)-cyl(bo,H)
bearing=tube(bo,p['inner_diameter'],H)
return Compound(children=[paint(housing,{HOUSING_GREY},'housing'),paint(bearing,{STEEL},'bearing insert')])""",
        sizes=[s("KFL08 (8 mm, zinc alloy)", inner_diameter=8, width=48, depth=27, height=13, flange_thickness=5, bolt_spacing=37, bolt_hole=4.8, bearing_diameter=22),
               s("KFL000 (10 mm, typical)", inner_diameter=10, width=60, depth=36, height=15.5, flange_thickness=6, bolt_spacing=45, bolt_hole=6.8, bearing_diameter=26),
               s("KFL001 (12 mm, typical)", inner_diameter=12, width=63, depth=38, height=16, flange_thickness=6, bolt_spacing=48, bolt_hole=6.8, bearing_diameter=28),
               s("UCFL201 (12 mm)", inner_diameter=12, width=113, depth=60, height=33, flange_thickness=11, bolt_spacing=90, bolt_hole=12, bearing_diameter=47),
               s("UCFL204 (20 mm)", inner_diameter=20, width=113, depth=60, height=33, flange_thickness=11, bolt_spacing=90, bolt_hole=12, bearing_diameter=47),
               s("UCFL205 (25 mm)", inner_diameter=25, width=130, depth=68, height=35, flange_thickness=13, bolt_spacing=99, bolt_hole=16, bearing_diameter=52),
               s("UCFL206 (30 mm)", inner_diameter=30, width=148, depth=80, height=39, flange_thickness=13, bolt_spacing=117, bolt_hole=16, bearing_diameter=62)],
        mates="Bore takes a shaft of the same diameter (KFL08 → 8 mm); two M4 (KFL08) or M10–M14 (UCFL) bolts fix the flange"),
    # ================================================================ belts & pulleys
    "htd_pulley": dict(title="HTD timing pulley", category="Belts & pulleys", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Curvilinear-tooth pulley for HTD belts (5M, 20 teeth, 15 mm belt, 8 mm bore by default)",
        params=[("teeth", "Teeth", 20, 10, 72, "count"), ("pitch", "Pitch (3, 5, 8 or 14 mm)", 5, 3, 14, "mm"), ("height", "Belt section", 17, 4, 90, "mm"),
                ("bore_diameter", "Bore", 8, 2, 60, "mm"), ("hub_diameter", "Hub diameter", 22, 6, 120, "mm"), ("hub_height", "Hub height", 8, 0, 40, "mm")],
        build="""n=int(round(p['teeth'])); P=p['pitch']; h=p['height']; hub=p['hub_height']
a=.381 if P<4 else .5715 if P<6 else .686 if P<10 else 1.397
od=n*P/pi-2*a; rg=P*.3; fl=max(1,P*.25)
teeth=Circle(od/2)-circles(polar(n,od/2-rg*.4),2*rg)
body=cyl(od+P*.8,fl,hub)+Pos(0,0,hub+fl)*extrude(teeth,h)+cyl(od+P*.8,fl,hub+fl+h)
if hub>0:
    body=body+cyl(p['hub_diameter'],hub)
return body-cyl(p['bore_diameter'],hub+h+2*fl)""",
        sizes=[s("HTD3M 15T, 9 mm belt, 5 mm bore", teeth=15, pitch=3, height=11, bore_diameter=5, hub_diameter=11, hub_height=7),
               s("HTD3M 20T, 9 mm belt, 6.35 mm bore", teeth=20, pitch=3, height=11, bore_diameter=6.35, hub_diameter=15, hub_height=7),
               s("HTD3M 30T, 9 mm belt, 8 mm bore", teeth=30, pitch=3, height=11, bore_diameter=8, hub_diameter=20, hub_height=8),
               s("HTD3M 40T, 15 mm belt, 8 mm bore", teeth=40, pitch=3, height=17, bore_diameter=8, hub_diameter=24, hub_height=8),
               s("HTD5M 15T, 15 mm belt, 8 mm bore", teeth=15, pitch=5, height=17, bore_diameter=8, hub_diameter=18, hub_height=8),
               s("HTD5M 20T, 15 mm belt, 8 mm bore", teeth=20, pitch=5, height=17, bore_diameter=8, hub_diameter=22, hub_height=8),
               s("HTD5M 30T, 15 mm belt, 10 mm bore", teeth=30, pitch=5, height=17, bore_diameter=10, hub_diameter=30, hub_height=10),
               s("HTD5M 40T, 15 mm belt, 12 mm bore", teeth=40, pitch=5, height=17, bore_diameter=12, hub_diameter=40, hub_height=10),
               s("HTD5M 60T, 25 mm belt, 14 mm bore", teeth=60, pitch=5, height=27, bore_diameter=14, hub_diameter=50, hub_height=12),
               s("HTD8M 22T, 20 mm belt, 14 mm bore", teeth=22, pitch=8, height=22, bore_diameter=14, hub_diameter=38, hub_height=12),
               s("HTD8M 30T, 30 mm belt, 20 mm bore", teeth=30, pitch=8, height=32, bore_diameter=20, hub_diameter=50, hub_height=14),
               s("HTD14M 30T, 40 mm belt, 30 mm bore", teeth=30, pitch=14, height=42, bore_diameter=30, hub_diameter=80, hub_height=20)],
        mates="Pitch and belt width decide it (HTD5M pulley takes 5M belts up to the belt section); bore fits the shaft of that diameter"),
    "v_belt_pulley": dict(title="V-belt pulley", category="Belts & pulleys", color=CAST_IRON, metallic=.3, density=7200,
        summary="ISO 4183 grooved sheave turned from one profile (SPZ, 63 mm datum diameter, one groove, 14 mm bore by default)",
        params=[("pitch_diameter", "Datum (pitch) diameter", 63, 20, 500, "mm"), ("grooves", "Grooves", 1, 1, 6, "count"),
                ("groove_width", "Datum width (8.5 SPZ/Z, 11 SPA/A, 14 SPB/B)", 8.5, 5, 32, "mm"), ("bore_diameter", "Bore", 14, 3, 100, "mm")],
        build="""dd=p['pitch_diameter']; n=int(round(p['grooves'])); wd=p['groove_width']; rb=p['bore_diameter']/2
e=wd*1.38; f=wd*.92; b=wd*.245; ht=wd*1.27; t=tan(radians(19))
ro=dd/2+b; a=wd/2+b*t; c=a-ht*t; F=(n-1)*e+2*f
pts=[(rb,0),(ro,0)]
for i in range(n):
    zc=f+i*e
    pts+=[(ro,zc-a),(ro-ht,zc-c),(ro-ht,zc+c),(ro,zc+a)]
return turned(pts+[(ro,F),(rb,F)])""",
        sizes=[s("SPZ 56 × 1, 12 mm bore", pitch_diameter=56, grooves=1, groove_width=8.5, bore_diameter=12),
               s("SPZ 63 × 1, 14 mm bore", pitch_diameter=63, grooves=1, groove_width=8.5, bore_diameter=14),
               s("SPZ 80 × 2, 19 mm bore", pitch_diameter=80, grooves=2, groove_width=8.5, bore_diameter=19),
               s("SPZ 100 × 2, 24 mm bore", pitch_diameter=100, grooves=2, groove_width=8.5, bore_diameter=24),
               s("SPA 100 × 1, 19 mm bore", pitch_diameter=100, grooves=1, groove_width=11, bore_diameter=19),
               s("SPA 125 × 2, 24 mm bore", pitch_diameter=125, grooves=2, groove_width=11, bore_diameter=24),
               s("SPA 160 × 3, 28 mm bore", pitch_diameter=160, grooves=3, groove_width=11, bore_diameter=28),
               s("SPB 160 × 2, 28 mm bore", pitch_diameter=160, grooves=2, groove_width=14, bore_diameter=28),
               s("SPB 200 × 3, 38 mm bore", pitch_diameter=200, grooves=3, groove_width=14, bore_diameter=38),
               s("SPB 250 × 4, 42 mm bore", pitch_diameter=250, grooves=4, groove_width=14, bore_diameter=42)],
        note="Drawn as a solid disc: large real pulleys have arms or a web and weigh less",
        mates="Groove section decides the belt (SPZ/Z 10 mm, SPA/A 13 mm, SPB/B 17 mm top width); bore fits the shaft"),
    "gt2_idler": dict(title="GT2 toothed idler", category="Belts & pulleys", color=ALUMINIUM, metallic=.2, density=2900, multi=True,
        summary="Flanged toothed idler running on internal bearings (20 teeth, 5 mm bore, 6 mm belt by default)",
        params=[("teeth", "Teeth", 20, 12, 60, "count"), ("inner_diameter", "Bore (bearing ID)", 5, 2, 12, "mm"), ("height", "Belt section", 7, 5, 16, "mm")],
        build=f"""n=int(round(p['teeth'])); od=n*2/pi-.508; h=p['height']; d=p['inner_diameter']; bo=min(d*2,od-3)
teeth=Circle(od/2)-circles(polar(n,od/2),1.1)
body=cyl(od+3,1)+Pos(0,0,1)*extrude(teeth,h)+cyl(od+3,1,h+1)-cyl(bo,h+2)
bearing=tube(bo,d,h+2)
return Compound(children=[paint(body,{ALUMINIUM},'pulley'),paint(bearing,{STEEL},'bearings')])""",
        sizes=[s("GT2 16T, 3 mm bore", teeth=16, inner_diameter=3, height=7), s("GT2 20T, 3 mm bore", teeth=20, inner_diameter=3, height=7),
               s("GT2 20T, 5 mm bore", teeth=20, inner_diameter=5, height=7), s("GT2 20T, 5 mm bore, 10 mm belt", teeth=20, inner_diameter=5, height=11),
               s("GT2 30T, 5 mm bore", teeth=30, inner_diameter=5, height=7), s("GT2 40T, 8 mm bore", teeth=40, inner_diameter=8, height=7)],
        mates="GT2 2 mm pitch, runs a 6 mm GT2 belt (10 mm with the wide section); bore rides on a bolt or pin of that diameter"),
    "smooth_idler": dict(title="Smooth flanged idler", category="Belts & pulleys", color=ALUMINIUM, metallic=.2, density=3200, multi=True,
        summary="Toothless flanged idler on bearings, belt back runs on it (Ø12 / Ø18, 5 mm bore, 6 mm belt by default)",
        params=[("running_diameter", "Running diameter", 12, 6, 40, "mm"), ("flange_diameter", "Flange diameter", 18, 8, 50, "mm"), ("height", "Belt section", 7, 4, 30, "mm"),
                ("inner_diameter", "Bore (bearing ID)", 5, 2, 15, "mm")],
        build=f"""h=p['height']; d=p['inner_diameter']; fd=p['flange_diameter']; bo=min(d*2,p['running_diameter']-2)
body=cyl(fd,1)+cyl(p['running_diameter'],h,1)+cyl(fd,1,h+1)-cyl(bo,h+2)
bearing=tube(bo,d,h+2)
return Compound(children=[paint(body,{ALUMINIUM},'idler'),paint(bearing,{STEEL},'bearings')])""",
        sizes=[s("Toothless GT2 idler, 3 mm bore", running_diameter=12, flange_diameter=18, height=7, inner_diameter=3),
               s("Toothless GT2 idler, 5 mm bore", running_diameter=12, flange_diameter=18, height=7, inner_diameter=5),
               s("Toothless idler, 5 mm bore, 10 mm belt", running_diameter=12, flange_diameter=18, height=11, inner_diameter=5),
               s("2 × F623ZZ stack (3 mm)", running_diameter=10, flange_diameter=11.5, height=6, inner_diameter=3),
               s("2 × F695ZZ stack (5 mm)", running_diameter=13, flange_diameter=15, height=6, inner_diameter=5),
               s("2 × F625ZZ stack (5 mm)", running_diameter=16, flange_diameter=18, height=8, inner_diameter=5),
               s("2 × F608ZZ stack (8 mm)", running_diameter=22, flange_diameter=25, height=12, inner_diameter=8)],
        mates="Belt width up to the belt section; bore rides on a bolt or pin of that diameter"),
    "timing_belt_loop": dict(title="Closed timing belt", category="Belts & pulleys", color=RUBBER, metallic=0, density=1250,
        summary="Endless belt drawn as a flat band wrapped round two equal pulleys (GT2 6 mm, 200 mm = 100 teeth, on 20T pulleys by default)",
        params=[("teeth", "Belt teeth", 100, 30, 800, "count"), ("pitch", "Pitch", 2, 1, 14, "mm"), ("pulley_teeth", "Pulley teeth (both ends)", 20, 10, 80, "count"),
                ("height", "Belt width", 6, 3, 100, "mm"), ("thickness", "Belt thickness", 1.38, .6, 10, "mm")],
        build="""L=p['teeth']*p['pitch']; d=p['pulley_teeth']*p['pitch']/pi; t=p['thickness']; C=(L-pi*d)/2
ro=d/2+t*.45; ri=d/2-t*.55
band=SlotOverall(C+2*ro,2*ro)-SlotOverall(C+2*ri,2*ri)
return extrude(band,p['height'])""",
        sizes=[s("GT2-6 110 mm (55 T)", teeth=55, pitch=2, pulley_teeth=20, height=6, thickness=1.38), s("GT2-6 158 mm (79 T)", teeth=79, pitch=2, pulley_teeth=20, height=6, thickness=1.38),
               s("GT2-6 200 mm (100 T)", teeth=100, pitch=2, pulley_teeth=20, height=6, thickness=1.38), s("GT2-6 280 mm (140 T)", teeth=140, pitch=2, pulley_teeth=20, height=6, thickness=1.38),
               s("GT2-6 400 mm (200 T)", teeth=200, pitch=2, pulley_teeth=20, height=6, thickness=1.38), s("GT2-6 610 mm (305 T)", teeth=305, pitch=2, pulley_teeth=20, height=6, thickness=1.38),
               s("GT2-10 400 mm (200 T)", teeth=200, pitch=2, pulley_teeth=20, height=10, thickness=1.38), s("GT2-6 852 mm (426 T)", teeth=426, pitch=2, pulley_teeth=20, height=6, thickness=1.38),
               s("HTD3M-9 300 mm (100 T)", teeth=100, pitch=3, pulley_teeth=20, height=9, thickness=2.4), s("HTD5M-15 500 mm (100 T)", teeth=100, pitch=5, pulley_teeth=20, height=15, thickness=3.8),
               s("HTD5M-15 1000 mm (200 T)", teeth=200, pitch=5, pulley_teeth=30, height=15, thickness=3.8), s("HTD8M-20 800 mm (100 T)", teeth=100, pitch=8, pulley_teeth=22, height=20, thickness=5.6)],
        note="Centre distance = (belt length − π × pulley pitch diameter) / 2 for two equal pulleys; teeth are not drawn",
        mates="Pitch and width decide the pulleys (GT2-6 runs on 6 mm GT2 pulleys); the loop is sized for two of the stated pulleys"),
    "belt_tensioner": dict(title="Idler-arm belt tensioner", category="Belts & pulleys", color=BLACK_OXIDE, metallic=.3, density=4000, multi=True,
        summary="Pivoting arm carrying a flanged idler, pivot at −Y (40 mm arm, Ø18 idler for 6 mm belt by default)",
        params=[("length", "Arm length (pivot to idler)", 40, 15, 150, "mm"), ("idler_diameter", "Idler running diameter", 18, 8, 80, "mm"), ("height", "Belt section", 7, 4, 40, "mm"),
                ("arm_thickness", "Arm thickness", 4, 2, 12, "mm"), ("pivot_hole", "Pivot hole", 5, 2, 16, "mm")],
        build=f"""L=p['length']; D=p['idler_diameter']; h=p['height']; t=p['arm_thickness']; ph=p['pivot_hole']
ax=max(3,D*.25); w=max(ph*2.2,ax*2.4)
arm=extrude(SlotOverall(L+w,w,rotation=90),t)-holes([(0,-L/2)],ph,t)-holes([(0,L/2)],ax,t)
arm=arm+Pos(0,-L/2,0)*tube(w*.98,ph,t*2)
idler=cyl(D+3,1,t+.5)+cyl(D,h,t+1.5)+cyl(D+3,1,t+1.5+h)-cyl(ax*1.8,h+2,t+.5)
bolt=Pos(0,L/2,0)*(cyl(ax,t+h+4)+cyl(ax*1.8,h+2,t+.5)+cyl(ax*1.8,1.5,t+h+4))
return Compound(children=[paint(arm,{BLACK_OXIDE},'arm'),paint(Pos(0,L/2,0)*idler,{ALUMINIUM},'idler'),paint(bolt,{STEEL},'axle and bearing')])""",
        sizes=[s("GT2 6 mm belt, 40 mm arm (typical)", length=40, idler_diameter=18, height=7, arm_thickness=4, pivot_hole=5),
               s("GT2 10 mm belt, 50 mm arm (typical)", length=50, idler_diameter=18, height=11, arm_thickness=4, pivot_hole=5),
               s("HTD5M 15 mm belt, 80 mm arm (typical)", length=80, idler_diameter=40, height=17, arm_thickness=6, pivot_hole=8),
               s("HTD8M 20 mm belt, 120 mm arm (typical)", length=120, idler_diameter=60, height=22, arm_thickness=8, pivot_hole=12)],
        note="Revolute-mate the pivot hole on a pin and pull the arm with a spring so the idler presses on the belt back",
        mates="Idler running diameter and belt section must clear the belt; pivot hole goes on a pin or shoulder screw of that diameter"),
    # ================================================================ springs
    "compression_spring": dict(title="Compression spring", category="Springs", color=SPRING_STEEL, metallic=.4, density=7850,
        summary="Helical spring with ground ends, swept round wire (Ø10 OD × 1 mm wire × 30 free length, 10 coils by default)",
        params=[("diameter", "Outer diameter", 10, 2, 100, "mm"), ("wire_diameter", "Wire diameter", 1, .2, 10, "mm"), ("height", "Free length", 30, 3, 400, "mm"),
                ("coils", "Total coils", 10, 2, 60, "count")],
        build="""D=p['diameter']; w=p['wire_diameter']; L=p['height']; n=int(round(p['coils']))
return coil(D,w,L/n,n)&box(D*1.5,D*1.5,L)""",
        sizes=[s("0.5 × Ø4 × 20, 10 coils", diameter=4, wire_diameter=.5, height=20, coils=10), s("0.6 × Ø5 × 15, 8 coils", diameter=5, wire_diameter=.6, height=15, coils=8),
               s("0.8 × Ø6 × 25, 9 coils", diameter=6, wire_diameter=.8, height=25, coils=9), s("1 × Ø10 × 30, 10 coils", diameter=10, wire_diameter=1, height=30, coils=10),
               s("1.2 × Ø12 × 40, 10 coils", diameter=12, wire_diameter=1.2, height=40, coils=10), s("1.6 × Ø16 × 50, 9 coils", diameter=16, wire_diameter=1.6, height=50, coils=9),
               s("2 × Ø20 × 60, 9 coils", diameter=20, wire_diameter=2, height=60, coils=9), s("2.5 × Ø25 × 80, 9 coils", diameter=25, wire_diameter=2.5, height=80, coils=9),
               s("3 × Ø32 × 100, 8 coils", diameter=32, wire_diameter=3, height=100, coils=8)],
        note="Rate k = G·d⁴ / (8·Dm³·na) with G ≈ 79 GPa for spring steel (Dm = OD − wire, na ≈ coils − 2); solid length ≈ coils × wire",
        mates="Outer diameter fits a bore at least 0.5 mm larger; the inside (OD − 2 × wire) slides over a pin"),
    "extension_spring": dict(title="Extension spring", category="Springs", color=SPRING_STEEL, metallic=.4, density=7850,
        summary="Close-wound tension spring with a machine loop at each end (Ø10 OD × 1 mm wire, 20 body coils by default)",
        params=[("diameter", "Outer diameter", 10, 2, 80, "mm"), ("wire_diameter", "Wire diameter", 1, .2, 8, "mm"), ("coils", "Body coils", 20, 3, 150, "count")],
        build="""D=p['diameter']; w=p['wire_diameter']; n=int(round(p['coils'])); R=(D-w)/2; P=w*1.05; z0=R+w/2
top=z0+P*n
body=coil(D,w,P,n,z0)
return Compound(children=[body,Pos(0,0,z0)*Rot(90,0,0)*Torus(R,w/2),Pos(0,0,top)*Rot(90,0,0)*Torus(R,w/2)])""",
        sizes=[s("0.5 × Ø5, 20 coils", diameter=5, wire_diameter=.5, coils=20), s("0.8 × Ø6, 25 coils", diameter=6, wire_diameter=.8, coils=25),
               s("1 × Ø8, 30 coils", diameter=8, wire_diameter=1, coils=30), s("1 × Ø10, 20 coils", diameter=10, wire_diameter=1, coils=20),
               s("1.5 × Ø12, 25 coils", diameter=12, wire_diameter=1.5, coils=25), s("2 × Ø16, 30 coils", diameter=16, wire_diameter=2, coils=30),
               s("2.5 × Ø20, 30 coils", diameter=20, wire_diameter=2.5, coils=30)],
        note="Rate k = G·d⁴ / (8·Dm³·n) with G ≈ 79 GPa; close-wound springs carry an initial tension before they open",
        mates="Loops hook over pins or holes smaller than the loop inside diameter (OD − 2 × wire)"),
    "torsion_spring": dict(title="Torsion spring", category="Springs", color=SPRING_STEEL, metallic=.4, density=7850,
        summary="Helical torsion spring with two tangential legs (Ø10 OD × 1 mm wire, 5 coils, 90° legs by default)",
        params=[("diameter", "Outer diameter", 10, 3, 60, "mm"), ("wire_diameter", "Wire diameter", 1, .3, 6, "mm"), ("coils", "Body coils", 5, 1, 30, "count"),
                ("leg_length", "Leg length", 20, 3, 150, "mm"), ("leg_angle", "Angle between legs", 90, 0, 360, "deg")],
        build="""D=p['diameter']; w=p['wire_diameter']; R=(D-w)/2; P=w*1.1; Ll=p['leg_length']
turns=int(round(p['coils']))+p['leg_angle']/360; a=radians(p['leg_angle']); z1=w/2+P*turns
body=coil(D,w,P,turns,w/2)
leg1=rod((R,.01,w/2),(R,-Ll,w/2),w)
e=(R*cos(a),R*sin(a),z1)
leg2=rod((e[0]+.01*sin(a),e[1]-.01*cos(a),z1),(e[0]-Ll*sin(a),e[1]+Ll*cos(a),z1),w)
return Compound(children=[body,leg1,leg2])""",
        sizes=[s("0.5 × Ø4, 4 coils, 90°", diameter=4, wire_diameter=.5, coils=4, leg_length=15, leg_angle=90),
               s("0.8 × Ø6, 5 coils, 90°", diameter=6, wire_diameter=.8, coils=5, leg_length=20, leg_angle=90),
               s("1 × Ø8, 6 coils, 180°", diameter=8, wire_diameter=1, coils=6, leg_length=25, leg_angle=180),
               s("1.2 × Ø10, 6 coils, 90°", diameter=10, wire_diameter=1.2, coils=6, leg_length=30, leg_angle=90),
               s("1.5 × Ø12, 6 coils, 270°", diameter=12, wire_diameter=1.5, coils=6, leg_length=35, leg_angle=270),
               s("2 × Ø16, 5 coils, 180°", diameter=16, wire_diameter=2, coils=5, leg_length=40, leg_angle=180)],
        note="Torque rate ≈ E·d⁴ / (64·Dm·n) per radian (E ≈ 207 GPa); wind it tighter, never open it",
        mates="Body slides over an arbor about 10 % smaller than its inside diameter (OD − 2 × wire)"),
    "conical_spring": dict(title="Conical compression spring", category="Springs", color=SPRING_STEEL, metallic=.4, density=7850,
        summary="Tapered compression spring that nests flat (Ø20 to Ø10, 1.2 mm wire, 25 mm free length by default)",
        params=[("diameter", "Large end OD", 20, 5, 100, "mm"), ("small_diameter", "Small end OD", 10, 3, 90, "mm"), ("wire_diameter", "Wire diameter", 1.2, .3, 8, "mm"),
                ("height", "Free length", 25, 4, 200, "mm"), ("coils", "Total coils", 6, 2, 30, "count")],
        build="""D=p['diameter']; w=p['wire_diameter']; L=p['height']; n=int(round(p['coils']))
cone=-degrees(atan((D-p['small_diameter'])/2/L))
return coil(D,w,L/n,n,0,cone)&box(D*1.5,D*1.5,L)""",
        sizes=[s("Ø8 → Ø4, 0.5 wire × 8 (battery contact)", diameter=8, small_diameter=4, wire_diameter=.5, height=8, coils=4),
               s("Ø12 → Ø6, 0.6 wire × 12", diameter=12, small_diameter=6, wire_diameter=.6, height=12, coils=5),
               s("Ø20 → Ø10, 1.2 wire × 25", diameter=20, small_diameter=10, wire_diameter=1.2, height=25, coils=6),
               s("Ø30 → Ø15, 2 wire × 40", diameter=30, small_diameter=15, wire_diameter=2, height=40, coils=6),
               s("Ø40 → Ø20, 2.5 wire × 50", diameter=40, small_diameter=20, wire_diameter=2.5, height=50, coils=6)],
        note="Rate rises as the large coils bottom out; solid height can be close to one wire diameter",
        mates="Large end sits in a bore of its outer diameter; the small end locates on a boss or pin"),
    "disc_spring": dict(title="Disc spring (Belleville washer)", category="Springs", color=PHOSPHATE, metallic=.3, density=7850,
        summary="DIN 2093 series A conical disc spring (Ø20 × Ø10.2 × 1.1, free height 1.55 by default)",
        params=[("diameter", "Outer diameter", 20, 6, 250, "mm"), ("inner_diameter", "Inner diameter", 10.2, 3.2, 130, "mm"), ("thickness", "Thickness", 1.1, .2, 15, "mm"),
                ("height", "Free height", 1.55, .3, 20, "mm")],
        build="""De=p['diameter']/2; Di=p['inner_diameter']/2; t=p['thickness']; l0=p['height']
return turned([(Di,l0-t),(De,0),(De,t),(Di,l0)])""",
        sizes=[s("8 × 4.2 × 0.4", diameter=8, inner_diameter=4.2, thickness=.4, height=.6), s("10 × 5.2 × 0.5", diameter=10, inner_diameter=5.2, thickness=.5, height=.75),
               s("12.5 × 6.2 × 0.7", diameter=12.5, inner_diameter=6.2, thickness=.7, height=1), s("14 × 7.2 × 0.8", diameter=14, inner_diameter=7.2, thickness=.8, height=1.1),
               s("16 × 8.2 × 0.9", diameter=16, inner_diameter=8.2, thickness=.9, height=1.25), s("18 × 9.2 × 1", diameter=18, inner_diameter=9.2, thickness=1, height=1.4),
               s("20 × 10.2 × 1.1", diameter=20, inner_diameter=10.2, thickness=1.1, height=1.55), s("25 × 12.2 × 1.5", diameter=25, inner_diameter=12.2, thickness=1.5, height=2.05),
               s("31.5 × 16.3 × 1.75", diameter=31.5, inner_diameter=16.3, thickness=1.75, height=2.45), s("40 × 20.4 × 2.25", diameter=40, inner_diameter=20.4, thickness=2.25, height=3.15),
               s("50 × 25.4 × 3", diameter=50, inner_diameter=25.4, thickness=3, height=4.1), s("63 × 31 × 3.5", diameter=63, inner_diameter=31, thickness=3.5, height=4.9),
               s("80 × 41 × 5", diameter=80, inner_diameter=41, thickness=5, height=6.7), s("100 × 51 × 6", diameter=100, inner_diameter=51, thickness=6, height=8.2)],
        note="Stack in series (alternating) for more travel or in parallel (nested) for more force",
        mates="Inner diameter slides over a guide bolt or shaft about 0.2 mm smaller (20 × 10.2 on M10); outer fits a bore just larger"),
    "gas_spring": dict(title="Gas spring (gas strut)", category="Springs", color=BLACK, metallic=.3, density=5500, multi=True,
        summary="Gas strut with eye end fittings, rod up (15/6, 100 mm stroke, 265 mm extended by default)",
        params=[("diameter", "Body diameter", 15, 8, 40, "mm"), ("rod_diameter", "Rod diameter", 6, 3, 20, "mm"), ("height", "Extended length (eye to eye)", 265, 60, 1200, "mm"),
                ("stroke", "Stroke", 100, 10, 600, "mm")],
        build=f"""D=p['diameter']; rd=p['rod_diameter']; L=p['height']; S=p['stroke']; e=D*.8; m=S*.05+5
Lb=L-2*e-S-m
def eye(z0):
    return box(D*.7,D*.45,e,0,0,z0)-ycyl(D*.35,D,0,0,z0+e*.5)
body=cyl(D,Lb,e)
rod=cyl(rd,S+m,e+Lb)
return Compound(children=[paint(eye(0),{ZINC},'end fitting'),paint(body,{BLACK},'cylinder'),paint(rod,{SILVER},'rod'),paint(eye(e+Lb+S+m),{ZINC},'end fitting')])""",
        sizes=[s("15/6, 50 stroke, 165 long", diameter=15, rod_diameter=6, height=165, stroke=50), s("15/6, 100 stroke, 265 long", diameter=15, rod_diameter=6, height=265, stroke=100),
               s("18/8, 150 stroke, 400 long", diameter=18, rod_diameter=8, height=400, stroke=150), s("22/10, 200 stroke, 500 long", diameter=22, rod_diameter=10, height=500, stroke=200),
               s("28/14, 300 stroke, 720 long", diameter=28, rod_diameter=14, height=720, stroke=300)],
        note="Slider-mate the rod in the body; force is set by the gas charge (typically 50–1200 N), nearly constant over the stroke",
        mates="Eye fittings take a pin or ball stud (M6 for 15/6, M8 for 18/8 and 22/10, M10 for 28/14) through the cross hole"),
    # ================================================================ mechanisms
    "eccentric_cam": dict(title="Eccentric cam", category="Mechanisms", color=STEEL, metallic=.35, density=7850,
        summary="Offset disc cam with a hub, shaft axis at the origin (Ø40 disc, 5 mm throw, 8 mm shaft by default)",
        params=[("cam_diameter", "Cam diameter", 40, 10, 200, "mm"), ("eccentricity", "Eccentricity (throw)", 5, .5, 60, "mm"), ("height", "Cam width", 8, 2, 50, "mm"),
                ("shaft_hole", "Shaft hole", 8, 2, 40, "mm"), ("hub_diameter", "Hub diameter", 16, 0, 80, "mm"), ("hub_height", "Hub height", 6, 0, 40, "mm")],
        build="""h=p['height']; hh=p['hub_height']; hd=p['hub_diameter']
cam=Pos(p['eccentricity'],0,0)*cyl(p['cam_diameter'],h)
if hh>0 and hd>0:
    cam=cam+cyl(hd,hh,h)-xcyl(min(3,hh*.6),hd,-hd/4,0,h+hh/2)
return cam-cyl(p['shaft_hole'],h+hh)""",
        sizes=[s("Ø30, 3 throw, 6 shaft (typical)", cam_diameter=30, eccentricity=3, height=6, shaft_hole=6, hub_diameter=12, hub_height=5),
               s("Ø40, 5 throw, 8 shaft (typical)", cam_diameter=40, eccentricity=5, height=8, shaft_hole=8, hub_diameter=16, hub_height=6),
               s("Ø50, 8 throw, 10 shaft (typical)", cam_diameter=50, eccentricity=8, height=10, shaft_hole=10, hub_diameter=20, hub_height=8),
               s("Ø60, 10 throw, 12 shaft (typical)", cam_diameter=60, eccentricity=10, height=12, shaft_hole=12, hub_diameter=24, hub_height=10),
               s("Ø80, 15 throw, 15 shaft (typical)", cam_diameter=80, eccentricity=15, height=15, shaft_hole=15, hub_diameter=30, hub_height=12)],
        note="Follower lift = 2 × eccentricity, simple-harmonic motion; Revolute-mate the shaft hole on the shaft",
        mates="Shaft hole fits the camshaft of that diameter (set screw in the hub); a roller follower rides on the disc rim"),
    "cam_follower": dict(title="Cam follower (stud track roller)", category="Mechanisms", color=STEEL, metallic=.35, density=7850, multi=True,
        summary="Needle-bearing track roller on a threaded stud, roller on top (CF8: Ø19 × 11 roller, M8 stud by default)",
        params=[("roller_diameter", "Roller diameter", 19, 8, 90, "mm"), ("roller_width", "Roller width", 11, 5, 40, "mm"), ("thread_diameter", "Stud thread (M)", 8, 3, 30, "mm"),
                ("height", "Overall length", 32, 12, 140, "mm")],
        build=f"""D=p['roller_diameter']; C=p['roller_width']; d=p['thread_diameter']; B=p['height']; z=B-C
stud=cyl(d,z-.8)+cyl(d*1.4,.8,z-.8)+cyl(d*1.4,C,z)-hexagon(max(1.5,d*.5),C*.5,B-C*.5)
roller=tube(D,d*1.4+.4,C-.4,z+.2)
seals=tube(D-1.2,d*1.4+.4,.3,z)+tube(D-1.2,d*1.4+.4,.3,B-.3)
return Compound(children=[paint(stud,(.55,.56,.58),'stud'),paint(roller,{STEEL},'outer ring'),paint(seals,{BLACK},'seals')])""",
        sizes=[s("CF3", roller_diameter=10, roller_width=7, thread_diameter=3, height=17), s("CF4", roller_diameter=12, roller_width=8, thread_diameter=4, height=20),
               s("CF5", roller_diameter=13, roller_width=9, thread_diameter=5, height=23), s("CF6", roller_diameter=16, roller_width=11, thread_diameter=6, height=28),
               s("CF8", roller_diameter=19, roller_width=11, thread_diameter=8, height=32), s("CF10", roller_diameter=22, roller_width=12, thread_diameter=10, height=36),
               s("CF10-1", roller_diameter=26, roller_width=12, thread_diameter=10, height=36), s("CF12", roller_diameter=30, roller_width=14, thread_diameter=12, height=40),
               s("CF16", roller_diameter=35, roller_width=18, thread_diameter=16, height=52), s("CF18", roller_diameter=40, roller_width=20, thread_diameter=18, height=58),
               s("CF20", roller_diameter=52, roller_width=24, thread_diameter=20, height=66), s("CF24", roller_diameter=62, roller_width=29, thread_diameter=24, height=80),
               s("CF30", roller_diameter=80, roller_width=35, thread_diameter=30, height=100)],
        mates="Stud fits a hole of its thread size (CF8 → M8 × 1.25 nut); the roller runs on a cam or track up to its width"),
    "geneva_wheel": dict(title="Geneva wheel (driven)", category="Mechanisms", color=STEEL, metallic=.35, density=7850,
        summary="Intermittent-motion star wheel with radial slots and locking arcs (4 slots, 40 mm centre distance, 5 mm pin by default)",
        params=[("slots", "Slots", 4, 3, 12, "count"), ("centre_distance", "Centre distance", 40, 10, 300, "mm"), ("pin_diameter", "Drive pin diameter", 5, 1.5, 30, "mm"),
                ("height", "Thickness", 6, 1, 40, "mm"), ("bore_diameter", "Bore", 6, 1, 60, "mm")],
        build="""n=int(round(p['slots'])); C=p['centre_distance']; pd=p['pin_diameter']
a=C*sin(pi/n); b=C*cos(pi/n); rl=a-pd*.75; sw=pd+.3; r0=C-a-pd/2-.3
tools=[Circle(p['bore_diameter']/2)]
for i in range(n):
    ang=360*i/n
    tools+=[Rot(0,0,ang)*Pos((r0+b+1)/2,0)*Rectangle(b+1-r0,sw),Rot(0,0,ang)*Pos(r0,0)*Circle(sw/2),Rot(0,0,ang+180/n)*Pos(C,0)*Circle(rl+.3)]
return extrude(Circle(b)-tools,p['height'])""",
        sizes=[s("3 slots, C 60, pin 5", slots=3, centre_distance=60, pin_diameter=5, height=6, bore_diameter=4),
               s("4 slots, C 40, pin 5", slots=4, centre_distance=40, pin_diameter=5, height=6, bore_diameter=6),
               s("4 slots, C 60, pin 6", slots=4, centre_distance=60, pin_diameter=6, height=8, bore_diameter=8),
               s("6 slots, C 50, pin 5", slots=6, centre_distance=50, pin_diameter=5, height=6, bore_diameter=8),
               s("6 slots, C 80, pin 8", slots=6, centre_distance=80, pin_diameter=8, height=10, bore_diameter=10),
               s("8 slots, C 80, pin 6", slots=8, centre_distance=80, pin_diameter=6, height=8, bore_diameter=6)],
        note="Turns 360°/slots per driver revolution and dwells in between; place it at the centre distance from the driver",
        mates="Pairs with the Geneva driver of the same slot count, centre distance and pin diameter; bore fits its shaft"),
    "geneva_driver": dict(title="Geneva driver (crank and lock disc)", category="Mechanisms", color=STEEL, metallic=.35, density=7850,
        summary="Crank plate with drive pin and crescent locking disc for a Geneva wheel (4 slots, 40 mm centre distance by default)",
        params=[("slots", "Wheel slots", 4, 3, 12, "count"), ("centre_distance", "Centre distance", 40, 10, 300, "mm"), ("pin_diameter", "Drive pin diameter", 5, 1.5, 30, "mm"),
                ("height", "Plate thickness", 6, 1, 40, "mm"), ("bore_diameter", "Bore", 6, 1, 60, "mm")],
        build="""n=int(round(p['slots'])); C=p['centre_distance']; pd=p['pin_diameter']; t=p['height']
a=C*sin(pi/n); b=C*cos(pi/n); rl=a-pd*.75
crank=cyl(2*(a+pd),t)
lock=Pos(0,0,t)*extrude(Circle(rl)-Pos(C,0)*Circle(b+.5),t)
pin=Pos(a,0,0)*cyl(pd,2*t)
return crank+lock+pin-cyl(p['bore_diameter'],2*t)""",
        sizes=[s("3 slots, C 60, pin 5", slots=3, centre_distance=60, pin_diameter=5, height=6, bore_diameter=4),
               s("4 slots, C 40, pin 5", slots=4, centre_distance=40, pin_diameter=5, height=6, bore_diameter=6),
               s("4 slots, C 60, pin 6", slots=4, centre_distance=60, pin_diameter=6, height=8, bore_diameter=8),
               s("6 slots, C 50, pin 5", slots=6, centre_distance=50, pin_diameter=5, height=6, bore_diameter=8),
               s("6 slots, C 80, pin 8", slots=6, centre_distance=80, pin_diameter=8, height=10, bore_diameter=10),
               s("8 slots, C 80, pin 6", slots=8, centre_distance=80, pin_diameter=6, height=8, bore_diameter=6)],
        note="Drive it with a constant-speed motor; the wheel sits on the +X side at the centre distance, level with the lock disc",
        mates="Pairs with the Geneva wheel of the same slot count, centre distance and pin diameter; bore fits the drive shaft"),
    "ratchet_wheel": dict(title="Ratchet wheel", category="Mechanisms", color=STEEL, metallic=.35, density=7850,
        summary="Saw-tooth wheel that a pawl lets turn one way only (24 teeth, Ø40, 3 mm tooth depth by default)",
        params=[("teeth", "Teeth", 24, 6, 120, "count"), ("tip_diameter", "Tip diameter", 40, 10, 300, "mm"), ("tooth_depth", "Tooth depth", 3, .5, 20, "mm"),
                ("height", "Thickness", 6, 1, 50, "mm"), ("bore_diameter", "Bore", 8, 1, 80, "mm")],
        build="""n=int(round(p['teeth'])); R=p['tip_diameter']/2; r=R-p['tooth_depth']
pts=[]
for i in range(n):
    a=2*pi*i/n; b=2*pi*(i+1)/n
    pts+=[(r*cos(a),r*sin(a)),(R*cos(b),R*sin(b))]
return extrude(Polygon(*pts,align=None)-Circle(p['bore_diameter']/2),p['height'])""",
        sizes=[s("12 T, Ø30 (typical)", teeth=12, tip_diameter=30, tooth_depth=3, height=5, bore_diameter=6),
               s("18 T, Ø40 (typical)", teeth=18, tip_diameter=40, tooth_depth=3.5, height=6, bore_diameter=8),
               s("24 T, Ø40 (typical)", teeth=24, tip_diameter=40, tooth_depth=3, height=6, bore_diameter=8),
               s("36 T, Ø60 (typical)", teeth=36, tip_diameter=60, tooth_depth=4, height=8, bore_diameter=10),
               s("48 T, Ø80 (typical)", teeth=48, tip_diameter=80, tooth_depth=4, height=8, bore_diameter=12),
               s("60 T, Ø100 (typical)", teeth=60, tip_diameter=100, tooth_depth=5, height=10, bore_diameter=15)],
        mates="Pairs with a pawl whose tip fits the tooth depth; bore fits the shaft"),
    "ratchet_pawl": dict(title="Ratchet pawl", category="Mechanisms", color=STEEL, metallic=.35, density=7850,
        summary="Pivoting pawl with a hooked tip along +Y, pivot eye at −Y (25 mm long, 4 mm pivot by default)",
        params=[("length", "Length (pivot to tip)", 25, 8, 150, "mm"), ("width", "Arm width", 8, 3, 40, "mm"), ("height", "Thickness", 5, 1, 30, "mm"),
                ("pivot_hole", "Pivot hole", 4, 1, 20, "mm")],
        build="""L=p['length']; w=p['width']
arm=Polygon((-w/2,-L/2),(w/2,-L/2),(w*.2,L/2-w*.1),(-w*.05,L/2),(-w*.35,L/2-w*.6),align=None)
prof=arm+Pos(0,-L/2)*Circle(w*.75)-Pos(0,-L/2)*Circle(p['pivot_hole']/2)
return extrude(prof,p['height'])""",
        sizes=[s("25 mm, 4 mm pivot (for 24 T Ø40)", length=25, width=8, height=5, pivot_hole=4), s("20 mm, 3 mm pivot (for 12 T Ø30)", length=20, width=6, height=4, pivot_hole=3),
               s("35 mm, 5 mm pivot (for 36 T Ø60)", length=35, width=10, height=6, pivot_hole=5), s("50 mm, 6 mm pivot (for 48 T Ø80)", length=50, width=12, height=8, pivot_hole=6)],
        note="Revolute-mate the pivot hole on a pin; a light spring keeps the tip on the ratchet teeth",
        mates="Pivot hole goes on a pin or shoulder screw of that diameter; the tip engages a ratchet of similar tooth depth"),
    "link_bar": dict(title="Link bar (rocker)", category="Mechanisms", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Flat linkage bar with round ends and holes along Y (60 mm centres, 2 × Ø5 holes by default)",
        params=[("length", "End hole centres", 60, 10, 500, "mm"), ("width", "Bar width", 12, 4, 60, "mm"), ("height", "Thickness", 4, 1, 30, "mm"),
                ("hole_diameter", "Hole", 5, 1, 30, "mm"), ("holes", "Holes", 2, 2, 40, "count")],
        build="""L=p['length']; w=p['width']; n=int(round(p['holes']))
bar=extrude(SlotOverall(L+w,w,rotation=90),p['height'])
return bar-holes([(0,-L/2+L*i/(n-1)) for i in range(n)],p['hole_diameter'],p['height'])""",
        sizes=[s("40 mm link, Ø4 (typical)", length=40, width=10, height=3, hole_diameter=4, holes=2), s("60 mm link, Ø5 (typical)", length=60, width=12, height=4, hole_diameter=5, holes=2),
               s("100 mm link, Ø6 (typical)", length=100, width=15, height=5, hole_diameter=6, holes=2), s("150 mm link, Ø8 (typical)", length=150, width=20, height=6, hole_diameter=8, holes=2),
               s("½\" pitch 5-hole strip", length=50.8, width=12.7, height=1.2, hole_diameter=4.1, holes=5),
               s("8 mm pitch 7-hole beam (Ø4.8)", length=48, width=7.2, height=7.2, hole_diameter=4.8, holes=7)],
        note="Four-bar linkages: Revolute-mate each hole on a pin; crank, coupler and rocker lengths set the motion",
        mates="Holes take pins or shoulder screws of the hole diameter at the stated centres"),
    "toggle_clamp": dict(title="Toggle clamp (vertical hold-down)", category="Mechanisms", color=ZINC, metallic=.3, density=7000, multi=True,
        summary="Over-centre hold-down clamp with base, arm, spindle with rubber tip and red handle (medium, 90 kg class by default)",
        params=[("length", "Overall length", 95, 40, 250, "mm"), ("width", "Base width", 27, 15, 60, "mm"), ("height", "Height (closed)", 60, 25, 150, "mm"),
                ("spindle_thread", "Spindle thread (M)", 5, 3, 12, "mm")],
        build=f"""L=p['length']; W=p['width']; H=p['height']; sd=p['spindle_thread']; t=max(2,W*.1)
yb=-L/2+L*.225
base=box(W,L*.45,t,0,yb,0)-holes([(x,y) for x in (-W*.3,W*.3) for y in (yb-L*.12,yb+L*.12)],max(3,W*.17),t)
py=-L/2+L*.3; pz=H*.45
sides=box(t,L*.25,pz,-W*.3,py,t)+box(t,L*.25,pz,W*.3,py,t)
arm=box(W*.45,L*.7,t*1.5,0,py+L*.35,pz)
ys=L/2-L*.07
spindle=Pos(0,ys,0)*(cyl(sd,pz+t*1.5+sd*.8-sd*1.5,sd*1.5)+hexagon(sd*1.6,sd*.8,pz-sd*1.2)+hexagon(sd*1.6,sd*.8,pz+t*1.5))
handle=rod((0,py,pz+t),(0,-L/2+L*.08,H*.82),t*2)
grip=rod((0,-L/2+L*.12,H*.68),(0,-L/2+L*.06,H-W*.14),W*.28)
metal=base+sides+arm+handle
return Compound(children=[paint(metal,{ZINC},'body'),paint(spindle,{STEEL},'spindle'),paint(Pos(0,ys,0)*cyl(sd*2.6,sd*1.5),{BLACK},'rubber tip'),paint(grip,{RED},'handle grip')])""",
        sizes=[s("Small (27 kg class, typical)", length=70, width=22, height=45, spindle_thread=4), s("Medium (90 kg class, typical)", length=95, width=27, height=60, spindle_thread=5),
               s("Large (227 kg class, typical)", length=140, width=40, height=95, spindle_thread=8), s("Heavy (340 kg class, typical)", length=190, width=50, height=120, spindle_thread=10)],
        note="Drawn closed; the arm swings up about 100° when the handle is pulled back",
        mates="Base screws down with four screws through its holes; the spindle thread sets the clamping height"),
    # ================================================================ extrusions & profiles
    "tslot_extrusion": dict(title="T-slot profile (multi-slot)", category="Extrusions & profiles", color=ALUMINIUM, metallic=.2, density=2700,
        summary="B-type aluminium T-slot profile in 20/30/40/45 series, one or more modules wide (2040 × 300 mm by default)",
        params=[("unit", "Profile module (20, 30, 40, 45)", 20, 15, 50, "mm"), ("width", "Width", 20, 15, 200, "mm"), ("depth", "Depth", 40, 15, 200, "mm"),
                ("slot_width", "Slot opening", 6, 3, 14, "mm"), ("core_bore", "Core bore (each module)", 4.2, 0, 14, "mm"), ("height", "Length", 300, 10, 3000, "mm")],
        build="""u=p['unit']
return extrude(tslot(u,int(round(p['width']/u)),int(round(p['depth']/u)),p['slot_width'],p['core_bore']),amount=p['height'])""",
        sizes=[s("2020 × 300", unit=20, width=20, depth=20, slot_width=6, core_bore=4.2, height=300), s("2040 × 300", unit=20, width=20, depth=40, slot_width=6, core_bore=4.2, height=300),
               s("2060 × 500", unit=20, width=20, depth=60, slot_width=6, core_bore=4.2, height=500), s("2080 × 500", unit=20, width=20, depth=80, slot_width=6, core_bore=4.2, height=500),
               s("4040 (2 × 2 of 20) × 500", unit=20, width=40, depth=40, slot_width=6, core_bore=4.2, height=500),
               s("3030 × 500", unit=30, width=30, depth=30, slot_width=8, core_bore=6.8, height=500), s("3060 × 500", unit=30, width=30, depth=60, slot_width=8, core_bore=6.8, height=500),
               s("4040 × 500", unit=40, width=40, depth=40, slot_width=8, core_bore=6.8, height=500), s("4080 × 500", unit=40, width=40, depth=80, slot_width=8, core_bore=6.8, height=500),
               s("4545 × 500", unit=45, width=45, depth=45, slot_width=10, core_bore=8.5, height=500), s("4590 × 1000", unit=45, width=45, depth=90, slot_width=10, core_bore=8.5, height=1000)],
        mates="Series decides the hardware (20 series: 6 mm slot, M5 T-nuts; 30/40: 8 mm slot, M6/M8; 45: 10 mm slot); core bores take end-tapped screws"),
    "vslot_extrusion": dict(title="V-slot profile", category="Extrusions & profiles", color=BLACK_ANODISED, metallic=.2, density=2700,
        summary="20 mm V-slot profile with 45° bevels for V-wheels (20 × 20 × 500, black anodised by default)",
        params=[("width", "Width (multiple of 20)", 20, 20, 80, "mm"), ("depth", "Depth (multiple of 20)", 20, 20, 160, "mm"), ("height", "Length", 500, 10, 3000, "mm")],
        build="return extrude(tslot(20,int(round(p['width']/20)),int(round(p['depth']/20)),6.2,4.2,1),amount=p['height'])",
        sizes=[s("20 × 20 × 250", width=20, depth=20, height=250), s("20 × 20 × 500", width=20, depth=20, height=500), s("20 × 20 × 1000", width=20, depth=20, height=1000),
               s("20 × 40 × 500", width=20, depth=40, height=500), s("20 × 60 × 500", width=20, depth=60, height=500), s("20 × 80 × 500", width=20, depth=80, height=500),
               s("40 × 40 × 500", width=40, depth=40, height=500)],
        mates="V-wheels with a 45° V profile run on the slot bevels; M5 T-nuts and drop-in nuts fit the 6.2 mm slot"),
    "square_tube": dict(title="Square / rectangular tube", category="Extrusions & profiles", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Aluminium box section with rounded corners, length vertical (20 × 20 × 2 × 500 by default)",
        params=[("width", "Width", 20, 5, 300, "mm"), ("depth", "Depth", 20, 5, 300, "mm"), ("wall", "Wall", 2, .5, 20, "mm"), ("height", "Length", 500, 10, 3000, "mm")],
        build="""W=p['width']; D=p['depth']; t=p['wall']; ro=min(t*1.5,W/4,D/4); ri=ro-t
inner=RectangleRounded(W-2*t,D-2*t,ri) if ri>.05 else Rectangle(W-2*t,D-2*t)
return extrude(RectangleRounded(W,D,ro)-inner,p['height'])""",
        sizes=[s("10 × 10 × 1", width=10, depth=10, wall=1, height=500), s("15 × 15 × 1.5", width=15, depth=15, wall=1.5, height=500),
               s("20 × 20 × 1.5", width=20, depth=20, wall=1.5, height=500), s("20 × 20 × 2", width=20, depth=20, wall=2, height=500),
               s("25 × 25 × 2", width=25, depth=25, wall=2, height=1000), s("1\" × 1\" × 1/16\"", width=25.4, depth=25.4, wall=1.6, height=1000),
               s("30 × 30 × 2", width=30, depth=30, wall=2, height=1000), s("40 × 40 × 2", width=40, depth=40, wall=2, height=1000),
               s("50 × 50 × 3", width=50, depth=50, wall=3, height=1000), s("40 × 20 × 2", width=40, depth=20, wall=2, height=1000),
               s("50 × 25 × 2", width=50, depth=25, wall=2, height=1000), s("60 × 30 × 3", width=60, depth=30, wall=3, height=1000)],
        mates="Outside size decides tube connectors and end plugs; the inside (size − 2 × wall) takes inserts"),
    "round_tube": dict(title="Round tube", category="Extrusions & profiles", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Aluminium round tube, length vertical (Ø20 × Ø16 × 500 by default)",
        params=[("diameter", "Outer diameter", 20, 3, 300, "mm"), ("inner_diameter", "Inner diameter", 16, 1, 290, "mm"), ("height", "Length", 500, 10, 3000, "mm")],
        build="return tube(p['diameter'],p['inner_diameter'],p['height'])",
        sizes=[s("6 × 1", diameter=6, inner_diameter=4, height=500), s("8 × 1", diameter=8, inner_diameter=6, height=500), s("10 × 1", diameter=10, inner_diameter=8, height=500),
               s("12 × 1", diameter=12, inner_diameter=10, height=500), s("16 × 1", diameter=16, inner_diameter=14, height=500), s("20 × 2", diameter=20, inner_diameter=16, height=500),
               s("25 × 2", diameter=25, inner_diameter=21, height=1000), s("1\" × 0.065\"", diameter=25.4, inner_diameter=22.1, height=1000),
               s("30 × 2", diameter=30, inner_diameter=26, height=1000), s("40 × 3", diameter=40, inner_diameter=34, height=1000), s("50 × 3", diameter=50, inner_diameter=44, height=1000)],
        mates="Outer diameter fits clamps and bores of that size; the inside takes a rod or plug of the inner diameter"),
    "angle_profile": dict(title="Angle (L profile)", category="Extrusions & profiles", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Equal or unequal aluminium angle, length vertical (20 × 20 × 2 × 500 by default)",
        params=[("width", "Leg A", 20, 5, 200, "mm"), ("depth", "Leg B", 20, 5, 200, "mm"), ("thickness", "Thickness", 2, .5, 25, "mm"), ("height", "Length", 500, 10, 3000, "mm")],
        build="""W=p['width']; D=p['depth']; t=p['thickness']
prof=Polygon((-W/2,-D/2),(W/2,-D/2),(W/2,-D/2+t),(-W/2+t,-D/2+t),(-W/2+t,D/2),(-W/2,D/2),align=None)
return extrude(prof,p['height'])""",
        sizes=[s("10 × 10 × 1", width=10, depth=10, thickness=1, height=500), s("15 × 15 × 1.5", width=15, depth=15, thickness=1.5, height=500),
               s("20 × 20 × 2", width=20, depth=20, thickness=2, height=500), s("25 × 25 × 2", width=25, depth=25, thickness=2, height=1000),
               s("30 × 30 × 3", width=30, depth=30, thickness=3, height=1000), s("40 × 40 × 4", width=40, depth=40, thickness=4, height=1000),
               s("50 × 50 × 5", width=50, depth=50, thickness=5, height=1000), s("40 × 20 × 2", width=40, depth=20, thickness=2, height=1000),
               s("60 × 40 × 4", width=60, depth=40, thickness=4, height=1000), s("1\" × 1\" × ⅛\"", width=25.4, depth=25.4, thickness=3.18, height=1000)],
        mates="Leg sizes and thickness decide the screws and brackets it takes"),
    "channel_profile": dict(title="Channel (U profile)", category="Extrusions & profiles", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Aluminium U channel open towards +Y, length vertical (20 × 20 × 2 × 500 by default)",
        params=[("width", "Web width", 20, 5, 200, "mm"), ("depth", "Flange height", 20, 4, 200, "mm"), ("thickness", "Wall", 2, .5, 20, "mm"), ("height", "Length", 500, 10, 3000, "mm")],
        build="""W=p['width']; D=p['depth']; t=p['thickness']
return extrude(Rectangle(W,D)-Pos(0,t/2+.5)*Rectangle(W-2*t,D-t+1),p['height'])""",
        sizes=[s("10 × 10 × 1", width=10, depth=10, thickness=1, height=500), s("15 × 15 × 1.5", width=15, depth=15, thickness=1.5, height=500),
               s("20 × 20 × 2", width=20, depth=20, thickness=2, height=500), s("25 × 25 × 2", width=25, depth=25, thickness=2, height=1000),
               s("30 × 20 × 2", width=30, depth=20, thickness=2, height=1000), s("40 × 20 × 2", width=40, depth=20, thickness=2, height=1000),
               s("50 × 25 × 3", width=50, depth=25, thickness=3, height=1000), s("60 × 30 × 3", width=60, depth=30, thickness=3, height=1000)],
        mates="Inside width (web − 2 × wall) takes a bar or panel of that thickness"),
    "flat_bar": dict(title="Flat bar", category="Extrusions & profiles", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Aluminium flat bar stock, length vertical (20 × 3 × 500 by default)",
        params=[("width", "Width", 20, 3, 300, "mm"), ("depth", "Thickness", 3, .5, 50, "mm"), ("height", "Length", 500, 10, 3000, "mm")],
        build="return box(p['width'],p['depth'],p['height'])",
        sizes=[s("10 × 2", width=10, depth=2, height=500), s("15 × 3", width=15, depth=3, height=500), s("20 × 3", width=20, depth=3, height=500),
               s("20 × 5", width=20, depth=5, height=500), s("25 × 3", width=25, depth=3, height=1000), s("30 × 5", width=30, depth=5, height=1000),
               s("40 × 5", width=40, depth=5, height=1000), s("50 × 6", width=50, depth=6, height=1000), s("60 × 8", width=60, depth=8, height=1000),
               s("100 × 10", width=100, depth=10, height=1000)],
        mates="Cut and drill to suit; thickness decides the slot or channel it fits"),
    "t_bar": dict(title="T profile", category="Extrusions & profiles", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Aluminium T bar, flange at +Y, length vertical (20 × 20 × 2 × 500 by default)",
        params=[("width", "Flange width", 20, 5, 200, "mm"), ("depth", "Overall depth", 20, 5, 200, "mm"), ("thickness", "Thickness", 2, .5, 25, "mm"), ("height", "Length", 500, 10, 3000, "mm")],
        build="""W=p['width']; D=p['depth']; t=p['thickness']
return extrude(Pos(0,D/2-t/2)*Rectangle(W,t)+Pos(0,-t/2)*Rectangle(t,D-t+.01),p['height'])""",
        sizes=[s("15 × 15 × 2", width=15, depth=15, thickness=2, height=500), s("20 × 20 × 2", width=20, depth=20, thickness=2, height=500),
               s("25 × 25 × 3", width=25, depth=25, thickness=3, height=1000), s("30 × 30 × 3", width=30, depth=30, thickness=3, height=1000),
               s("40 × 40 × 4", width=40, depth=40, thickness=4, height=1000), s("50 × 50 × 5", width=50, depth=50, thickness=5, height=1000)],
        mates="Flange and stem thickness decide the slots it slides in"),
    # ================================================================ brackets & plates
    "t_joining_plate": dict(title="T joining plate", category="Brackets & plates", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Flat T plate joining T-slot profiles (2020, 5 holes, 60 × 60 by default)",
        params=[("unit", "Profile size", 20, 15, 45, "mm"), ("arm_holes", "Holes each side of centre", 1, 1, 4, "count"), ("thickness", "Thickness", 4, 2, 10, "mm"),
                ("hole_diameter", "Hole", 5.5, 3, 11, "mm")],
        build="""u=p['unit']; k=int(round(p['arm_holes'])); W=(2*k+1)*u
prof=Pos(0,(k+1)*u/2)*Rectangle(W,u)+Pos(0,-u/2)*Rectangle(u,(k+1)*u)
pts=[(i*u,(k+1)*u/2) for i in range(-k,k+1)]+[(0,(k+1)*u/2-j*u) for j in range(1,k+2)]
return extrude(prof-circles(pts,p['hole_diameter']),p['thickness'])""",
        sizes=[s("2020, 5 holes (60 × 60)", unit=20, arm_holes=1, thickness=4, hole_diameter=5.5), s("2020, 8 holes (100 × 80)", unit=20, arm_holes=2, thickness=4, hole_diameter=5.5),
               s("3030, 5 holes (90 × 90)", unit=30, arm_holes=1, thickness=5, hole_diameter=6.6), s("4040, 5 holes (120 × 120)", unit=40, arm_holes=1, thickness=6, hole_diameter=8.5),
               s("4545, 5 holes (135 × 135)", unit=45, arm_holes=1, thickness=8, hole_diameter=10.5)],
        mates="Profile size and hole decide it (2020: 20 mm pitch, M5 screws into T-nuts)"),
    "flat_joining_plate": dict(title="Straight joining plate", category="Brackets & plates", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Flat strip plate for splicing T-slot profiles (2020, 4 holes, 80 × 20 by default)",
        params=[("unit", "Profile size", 20, 15, 45, "mm"), ("holes", "Holes", 4, 2, 12, "count"), ("thickness", "Thickness", 4, 2, 10, "mm"), ("hole_diameter", "Hole", 5.5, 3, 11, "mm")],
        build="""u=p['unit']; n=int(round(p['holes']))
pts=[(-n*u/2+u*(i+.5),0) for i in range(n)]
return extrude(Rectangle(n*u,u)-circles(pts,p['hole_diameter']),p['thickness'])""",
        sizes=[s("2020, 2 holes (40 × 20)", unit=20, holes=2, thickness=4, hole_diameter=5.5), s("2020, 4 holes (80 × 20)", unit=20, holes=4, thickness=4, hole_diameter=5.5),
               s("2020, 6 holes (120 × 20)", unit=20, holes=6, thickness=4, hole_diameter=5.5), s("3030, 4 holes", unit=30, holes=4, thickness=5, hole_diameter=6.6),
               s("4040, 4 holes", unit=40, holes=4, thickness=6, hole_diameter=8.5), s("4545, 4 holes", unit=45, holes=4, thickness=8, hole_diameter=10.5)],
        mates="Profile size and hole decide it (2020: 20 mm pitch, M5 screws into T-nuts)"),
    "gusset_plate": dict(title="Gusset plate", category="Brackets & plates", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Corner gusset with holes along both legs and a chamfered diagonal (2020, 5 holes, 60 × 60 by default)",
        params=[("unit", "Profile size", 20, 15, 45, "mm"), ("arm_holes", "Holes per leg (besides the corner)", 2, 1, 6, "count"), ("thickness", "Thickness", 4, 2, 10, "mm"),
                ("hole_diameter", "Hole", 5.5, 3, 11, "mm")],
        build="""u=p['unit']; k=int(round(p['arm_holes'])); L=(k+1)*u
prof=Pos(-L/2,-L/2)*Polygon((0,0),(L,0),(L,u),(u,L),(0,L),align=None)
pts=[(-L/2+u/2+i*u,-L/2+u/2) for i in range(k+1)]+[(-L/2+u/2,-L/2+u/2+j*u) for j in range(1,k+1)]
return extrude(prof-circles(pts,p['hole_diameter']),p['thickness'])""",
        sizes=[s("2020, 3 holes (40 × 40)", unit=20, arm_holes=1, thickness=4, hole_diameter=5.5), s("2020, 5 holes (60 × 60)", unit=20, arm_holes=2, thickness=4, hole_diameter=5.5),
               s("2020, 7 holes (80 × 80)", unit=20, arm_holes=3, thickness=4, hole_diameter=5.5), s("3030, 5 holes (90 × 90)", unit=30, arm_holes=2, thickness=5, hole_diameter=6.6),
               s("4040, 5 holes (120 × 120)", unit=40, arm_holes=2, thickness=6, hole_diameter=8.5)],
        mates="Profile size and hole decide it (2020: 20 mm pitch, M5 screws into T-nuts)"),
    "nema_l_mount": dict(title="Stepper motor L-mount", category="Brackets & plates", color=BLACK, metallic=.2, density=7850,
        summary="Steel L bracket with pilot hole and screw pattern for a NEMA motor, base slots for mounting (NEMA 17 by default)",
        params=[("width", "Plate width (motor size)", 42.3, 28, 90, "mm"), ("length", "Base length", 40, 20, 120, "mm"), ("thickness", "Thickness", 3, 2, 10, "mm"),
                ("pilot_diameter", "Pilot hole", 22.5, 10, 75, "mm"), ("mount_spacing", "Motor hole spacing", 31, 16, 72, "mm"), ("mount_hole_diameter", "Motor screw hole", 3.4, 2, 7, "mm"),
                ("slot_hole", "Base slot width", 5.5, 3, 9, "mm")],
        build="""W=p['width']; Lb=p['length']; t=p['thickness']; q=p['mount_spacing']/2; y0=-Lb/2+t/2; zc=t+W/2
body=box(W,Lb,t)+box(W,t,W+t,0,y0,0)
body=body-ycyl(p['pilot_diameter'],t+2,0,y0,zc)
for x in (-q,q):
    for z in (zc-q,zc+q):
        body=body-ycyl(p['mount_hole_diameter'],t+2,x,y0,z)
slots=Pos(-W*.3,Lb*.1)*SlotOverall(Lb*.45,p['slot_hole'],rotation=90)+Pos(W*.3,Lb*.1)*SlotOverall(Lb*.45,p['slot_hole'],rotation=90)
return body-extrude(slots,t)""",
        sizes=[s("NEMA 11 (28 mm)", width=28.2, length=30, thickness=2.5, pilot_diameter=22.5, mount_spacing=23, mount_hole_diameter=2.7, slot_hole=3.5),
               s("NEMA 14 (35 mm)", width=35.2, length=35, thickness=3, pilot_diameter=22.5, mount_spacing=26, mount_hole_diameter=3.4, slot_hole=4.5),
               s("NEMA 17 (42 mm)", width=42.3, length=40, thickness=3, pilot_diameter=22.5, mount_spacing=31, mount_hole_diameter=3.4, slot_hole=5.5),
               s("NEMA 23 (57 mm)", width=56.4, length=50, thickness=4, pilot_diameter=38.5, mount_spacing=47.14, mount_hole_diameter=5.2, slot_hole=6.5),
               s("NEMA 34 (86 mm)", width=86, length=70, thickness=6, pilot_diameter=73.5, mount_spacing=69.6, mount_hole_diameter=6.6, slot_hole=8.5)],
        mates="Pilot and hole pattern fit the NEMA frame size (NEMA 17: Ø22 pilot, M3 on 31 mm); base slots take M5 screws"),
    "inside_corner_bracket": dict(title="Inside corner bracket (hidden)", category="Brackets & plates", color=ZINC, metallic=.3, density=6600,
        summary="Small die-cast L block that slides inside T-slots and locks with grub screws (20 series by default)",
        params=[("length", "Leg length", 18, 8, 50, "mm"), ("width", "Width (fits slot)", 10, 3, 20, "mm"), ("thickness", "Leg thickness", 5, 2, 12, "mm"),
                ("hole_diameter", "Screw hole", 4.2, 2, 9, "mm")],
        build="""a=p['length']; b=p['thickness']; hd=p['hole_diameter']
prof=Polygon((-a/2,0),(a/2,0),(a/2,b),(-a/2+b,b),(-a/2+b,a),(-a/2,a),align=None)
body=xz(prof,p['width'])-holes([(b/2,0)],hd,b)
return body-xcyl(hd,b+1,-a/2+b/2,0,(a+b)/2)""",
        sizes=[s("20 series (typical)", length=18, width=10, thickness=5, hole_diameter=4.2), s("30 series (typical)", length=28, width=15, thickness=7, hole_diameter=5),
               s("40 series (typical)", length=35, width=18, thickness=8, hole_diameter=6.8), s("45 series (typical)", length=38, width=20, thickness=9, hole_diameter=6.8)],
        mates="Slides into the T-slot of its series; grub screws (M5 / M6 / M8) press it against the slot"),
    "extrusion_end_cap": dict(title="Profile end cap", category="Brackets & plates", color=BLACK, metallic=0, density=1100,
        summary="Plastic cap for a T-slot profile end with a centre plug and slot tabs, plug side up (2020 by default)",
        params=[("width", "Profile size", 20, 15, 50, "mm"), ("thickness", "Cap thickness", 2, 1, 5, "mm"), ("diameter", "Centre plug", 4.2, 2, 12, "mm"),
                ("plug_length", "Plug length", 6, 2, 20, "mm"), ("slot_width", "Slot opening", 6, 3, 12, "mm")],
        build="""sz=p['width']; t=p['thickness']; pl=p['plug_length']; lip=sz*.09
cap=extrude(RectangleRounded(sz,sz,min(1.5,sz*.08)),t)+cyl(p['diameter'],pl,t)
tab=box(p['slot_width']*.8,lip*.8,pl*.7,0,sz/2-lip*.5,t)
for a in (0,90,180,270):
    cap=cap+Rot(0,0,a)*tab
return cap""",
        sizes=[s("2020", width=20, thickness=2, diameter=4.2, plug_length=6, slot_width=6), s("3030", width=30, thickness=2.5, diameter=6.8, plug_length=8, slot_width=8),
               s("4040", width=40, thickness=3, diameter=6.8, plug_length=10, slot_width=8), s("4545", width=45, thickness=3, diameter=8.5, plug_length=10, slot_width=10)],
        mates="Profile size decides it; the plug presses into the profile's core bore of the plug diameter"),
    # ================================================================ hinges & hardware
    "butt_hinge": dict(title="Butt hinge", category="Hinges & hardware", color=STAINLESS, metallic=.35, density=7900, multi=True,
        summary="Two-leaf hinge lying open flat, pin along Y (50 × 38 mm, 5 knuckles by default)",
        params=[("length", "Hinge length", 50, 15, 200, "mm"), ("width", "Open width", 38, 15, 150, "mm"), ("thickness", "Leaf thickness", 1.5, .5, 5, "mm"),
                ("knuckle_diameter", "Knuckle diameter", 5, 2, 15, "mm"), ("knuckles", "Knuckles", 5, 3, 9, "count"), ("hole_diameter", "Screw hole", 4, 2, 8, "mm")],
        build=f"""L=p['length']; W=p['width']; t=p['thickness']; kd=p['knuckle_diameter']; n=int(round(p['knuckles'])); rk=kd/2; seg=L/n
def knuckle(i,grow):
    return Pos(0,-L/2+seg*(i+.5),rk)*Rot(90,0,0)*Cylinder(rk+grow,seg-.3+2*grow)
nh=2 if L<60 else 3
xs=rk+(W/2-rk)/2
leaves=[]
for side in (-1,1):
    leaf=box(W/2,L,t,side*W/4,0,0)
    for i in range(n):
        leaf=leaf+knuckle(i,0) if (i%2==0)==(side<0) else leaf-knuckle(i,.3)
    leaf=leaf-ycyl(kd*.5,L+1,0,0,rk)-holes([(side*xs,-L/2+L*(j+.5)/nh) for j in range(nh)],p['hole_diameter'],t)
    leaves.append(paint(leaf,{STAINLESS},'leaf'))
pin=paint(ycyl(kd*.5,L+.6,0,0,rk),{STEEL},'pin')
return Compound(children=leaves+[pin])""",
        sizes=[s("25 × 25 (typical)", length=25, width=25, thickness=1, knuckle_diameter=4, knuckles=3, hole_diameter=3),
               s("40 × 30 (typical)", length=40, width=30, thickness=1.2, knuckle_diameter=4.5, knuckles=5, hole_diameter=3.5),
               s("50 × 38 (2\", typical)", length=50, width=38, thickness=1.5, knuckle_diameter=5, knuckles=5, hole_diameter=4),
               s("63 × 45 (2½\", typical)", length=63, width=45, thickness=1.8, knuckle_diameter=6, knuckles=5, hole_diameter=4.5),
               s("75 × 50 (3\", typical)", length=75, width=50, thickness=2, knuckle_diameter=7, knuckles=5, hole_diameter=4.5),
               s("100 × 75 (4\", typical)", length=100, width=75, thickness=2.5, knuckle_diameter=9, knuckles=5, hole_diameter=5)],
        note="Revolute-mate one leaf to the other about the pin axis (Y)",
        mates="Countersunk screw holes take screws of the hole diameter; the knuckle needs a gap of about its diameter at the joint"),
    "piano_hinge": dict(title="Piano hinge (continuous)", category="Hinges & hardware", color=STAINLESS, metallic=.35, density=7900, multi=True,
        summary="Continuous hinge strip lying open flat, pin along Y (32 mm open, 1 mm leaves, 300 mm by default)",
        params=[("length", "Length", 300, 30, 1500, "mm"), ("width", "Open width", 32, 10, 100, "mm"), ("thickness", "Leaf thickness", 1, .4, 3, "mm"),
                ("knuckle_length", "Knuckle length", 12.7, 3, 50, "mm"), ("hole_diameter", "Screw hole (0 = none)", 3.5, 0, 6, "mm")],
        build=f"""L=p['length']; W=p['width']; t=p['thickness']; kd=t*2.4+1.2; rk=kd/2; n=max(2,min(120,int(L/p['knuckle_length']))); seg=L/n
def comb(parity,grow):
    r=[Pos(0,-L/2+seg*(i+.5))*Rectangle(kd+2,seg-.3+2*grow) for i in range(n) if i%2==parity]
    return extrude(r[0]+r[1:] if len(r)>1 else r[0],kd+2)
barrel=ycyl(kd,L,0,0,rk)
nh=max(2,int(L/50)); hd=p['hole_diameter']
leaves=[]
for side,parity in ((-1,0),(1,1)):
    leaf=box(W/2-rk*.5,L,t,side*(W/4+rk*.25),0,0)-(ycyl(kd+.6,L,0,0,rk)&Pos(0,0,-1)*comb(1-parity,.3))
    leaf=leaf+(barrel&Pos(0,0,-1)*comb(parity,0))-ycyl(kd*.45,L+1,0,0,rk)
    if hd>0:
        leaf=leaf-holes([(side*(W/4+rk*.5),-L/2+L*(j+.5)/nh) for j in range(nh)],hd,t)
    leaves.append(paint(leaf,{STAINLESS},'leaf'))
return Compound(children=leaves+[paint(ycyl(kd*.45,L,0,0,rk),{STEEL},'pin')])""",
        sizes=[s("25 mm open, 0.8 mm, 300 long (typical)", length=300, width=25, thickness=.8, knuckle_length=10, hole_diameter=3),
               s("32 mm open, 1 mm, 300 long (typical)", length=300, width=32, thickness=1, knuckle_length=12.7, hole_diameter=3.5),
               s("40 mm open, 1.2 mm, 600 long (typical)", length=600, width=40, thickness=1.2, knuckle_length=25.4, hole_diameter=4),
               s("50 mm open, 1.5 mm, 1000 long (typical)", length=1000, width=50, thickness=1.5, knuckle_length=25.4, hole_diameter=4),
               s("64 mm open, 2 mm, 1200 long (typical)", length=1200, width=64, thickness=2, knuckle_length=38, hole_diameter=5)],
        note="Revolute-mate one leaf to the other about the pin axis (Y)",
        mates="Screw holes take countersunk screws of the hole diameter; leaves screw to panels at least as thick as the knuckle radius"),
    "draw_latch": dict(title="Draw latch (toggle latch)", category="Hinges & hardware", color=STAINLESS, metallic=.35, density=7900, multi=True,
        summary="Over-centre toggle latch with wire bail and separate keeper, shown closed along Y (70 × 25 mm by default)",
        params=[("length", "Overall length (closed)", 70, 30, 200, "mm"), ("width", "Width", 25, 10, 80, "mm"), ("height", "Height", 12, 5, 40, "mm"),
                ("hole_diameter", "Screw hole", 4, 2, 8, "mm")],
        build=f"""L=p['length']; W=p['width']; H=p['height']; hd=p['hole_diameter']; t=max(1,H*.1)
yb=-L/2+L*.225
base=box(W,L*.45,t,0,yb,0)-holes([(-W*.3,-L/2+L*.1),(W*.3,-L/2+L*.1)],hd,t)
lever=box(W*.75,L*.5,H-t,0,-L/2+L*.3,t)
lever=fillet(lever.edges().filter_by(Axis.Y).sort_by(Axis.Z)[-2:],min((H-t)*.45,W*.3))
yk=L/2-L*.11
keeper=box(W*.8,L*.22,t,0,yk,0)+box(W*.8,t*1.5,H*.6,0,L/2-L*.2,0)-holes([(-W*.25,L/2-L*.06),(W*.25,L/2-L*.06)],hd*.9,t)
wd=max(1,H*.12); y0=-L/2+L*.5; y1=L/2-L*.14; z=H*.45
bail=rod((-W*.3,y0,z),(-W*.3,y1,z),wd)+rod((W*.3,y0,z),(W*.3,y1,z),wd)+rod((-W*.3,y1,z),(W*.3,y1,z),wd)+Pos(-W*.3,y1,z)*Sphere(wd/2)+Pos(W*.3,y1,z)*Sphere(wd/2)
return Compound(children=[paint(base+lever,{STAINLESS},'latch body'),paint(bail,{STEEL},'wire bail'),paint(keeper,{STAINLESS},'keeper')])""",
        sizes=[s("Small 40 × 15 (typical)", length=40, width=15, height=8, hole_diameter=3), s("Medium 70 × 25 (typical)", length=70, width=25, height=12, hole_diameter=4),
               s("Large 100 × 35 (typical)", length=100, width=35, height=18, hole_diameter=5), s("Heavy 150 × 45 (typical)", length=150, width=45, height=25, hole_diameter=6)],
        mates="Latch and keeper screw to the two parts on either side of the joint, the keeper's lip in line with the bail"),
    "pull_handle": dict(title="Bar pull handle", category="Hinges & hardware", color=STAINLESS, metallic=.4, density=7900,
        summary="U handle with two tapped posts, hole centres along X (96 mm centres, Ø10 bar, M4 by default)",
        params=[("hole_spacing", "Hole centres", 96, 20, 400, "mm"), ("bar_diameter", "Bar diameter", 10, 4, 30, "mm"), ("height", "Projection", 30, 10, 120, "mm"),
                ("screw_size", "Screw size (M)", 4, 3, 8, "mm")],
        build="""C=p['hole_spacing']; d=p['bar_diameter']; H=p['height']; r=d/2; m=p['screw_size']
handle=xcyl(d,C,0,0,H-r)
for x in (-C/2,C/2):
    handle=handle+Pos(x,0,0)*cyl(d,H-r)+Pos(x,0,H-r)*Sphere(r)
return handle-holes([(-C/2,0),(C/2,0)],m*.85,min(H*.5,m*3))""",
        sizes=[s("64 mm centres", hole_spacing=64, bar_diameter=10, height=30, screw_size=4), s("96 mm centres", hole_spacing=96, bar_diameter=10, height=30, screw_size=4),
               s("128 mm centres", hole_spacing=128, bar_diameter=12, height=35, screw_size=4), s("160 mm centres", hole_spacing=160, bar_diameter=12, height=35, screw_size=4),
               s("192 mm centres", hole_spacing=192, bar_diameter=12, height=35, screw_size=4), s("224 mm centres", hole_spacing=224, bar_diameter=12, height=38, screw_size=4),
               s("256 mm centres", hole_spacing=256, bar_diameter=12, height=38, screw_size=4), s("320 mm centres", hole_spacing=320, bar_diameter=14, height=40, screw_size=5)],
        mates="Hole centres (32 mm system) and screw size decide it: two M4 screws from behind the panel"),
    "knurled_knob": dict(title="Knurled thumb nut / knob", category="Hinges & hardware", color=STAINLESS, metallic=.4, density=7900,
        summary="DIN 466 knurled thumb nut with a collar, tapped through (M5: Ø20 × 11.5 by default; DIN 467 thin nuts without collar)",
        params=[("bore_diameter", "Thread size (M)", 5, 2, 12, "mm"), ("knob_diameter", "Knurl diameter", 20, 6, 60, "mm"), ("height", "Overall height", 11.5, 2, 40, "mm"),
                ("collar_diameter", "Collar diameter (0 = none)", 10, 0, 40, "mm"), ("collar_height", "Collar height", 4, 0, 15, "mm")],
        build="""D=p['knob_diameter']; h=p['height']; ch=p['collar_height'] if p['collar_diameter']>0 else 0
n=int(min(60,max(12,pi*D/1.2)))
knurl=Circle(D/2)-circles(polar(n,D/2),pi*D/n*.5)
body=Pos(0,0,ch)*extrude(knurl,h-ch)
if ch>0:
    body=body+cyl(p['collar_diameter'],ch)
return body-cyl(p['bore_diameter'],h)""",
        sizes=[s("DIN 466 M3", bore_diameter=3, knob_diameter=12, height=7.5, collar_diameter=6, collar_height=2.5),
               s("DIN 466 M4", bore_diameter=4, knob_diameter=16, height=9.5, collar_diameter=8, collar_height=3.5),
               s("DIN 466 M5", bore_diameter=5, knob_diameter=20, height=11.5, collar_diameter=10, collar_height=4),
               s("DIN 466 M6", bore_diameter=6, knob_diameter=24, height=15, collar_diameter=12, collar_height=5),
               s("DIN 466 M8", bore_diameter=8, knob_diameter=30, height=18, collar_diameter=16, collar_height=6),
               s("DIN 466 M10", bore_diameter=10, knob_diameter=36, height=23, collar_diameter=20, collar_height=8),
               s("DIN 467 M3 (thin)", bore_diameter=3, knob_diameter=12, height=2.5, collar_diameter=0, collar_height=0),
               s("DIN 467 M5 (thin)", bore_diameter=5, knob_diameter=16, height=4, collar_diameter=0, collar_height=0),
               s("DIN 467 M6 (thin)", bore_diameter=6, knob_diameter=24, height=5, collar_diameter=0, collar_height=0)],
        mates="Threads onto a screw or stud of the same M size; tighten by hand"),
    "star_knob": dict(title="Star knob (clamping knob)", category="Hinges & hardware", color=BLACK, metallic=0, density=1800, multi=True,
        summary="DIN 6336 five-lobe plastic knob with a threaded steel insert through (Ø32, M6 by default)",
        params=[("knob_diameter", "Knob diameter", 32, 15, 100, "mm"), ("height", "Overall height", 21, 8, 70, "mm"), ("bore_diameter", "Thread size (M)", 6, 3, 20, "mm"),
                ("lobes", "Lobes", 5, 3, 8, "count")],
        build=f"""D=p['knob_diameter']; h=p['height']; d=p['bore_diameter']; n=int(round(p['lobes'])); rl=D*.17
star=Circle(D*.3)+circles(polar(n,D/2-rl,90),2*rl)-circles(polar(n,D*.52,90+180/n),D*.34)
hb=h*.35; ins=d*1.7
knob=cyl(max(D*.45,ins+3),hb)+Pos(0,0,hb)*extrude(star,h-hb)-cyl(ins,h)
insert=tube(ins,d,h)
return Compound(children=[paint(knob,{BLACK},'knob'),paint(insert,{ZINC},'insert')])""",
        sizes=[s("Ø25, M5", knob_diameter=25, height=17, bore_diameter=5, lobes=5), s("Ø32, M6", knob_diameter=32, height=21, bore_diameter=6, lobes=5),
               s("Ø40, M8", knob_diameter=40, height=26, bore_diameter=8, lobes=5), s("Ø50, M10", knob_diameter=50, height=34, bore_diameter=10, lobes=5),
               s("Ø63, M12", knob_diameter=63, height=40, bore_diameter=12, lobes=5), s("Ø80, M16", knob_diameter=80, height=48, bore_diameter=16, lobes=5)],
        mates="Threads onto a screw or stud of the same M size"),
    "rubber_foot": dict(title="Rubber foot (screw-on bumper)", category="Hinges & hardware", color=RUBBER, metallic=0, density=1300, multi=True,
        summary="Tapered rubber foot with a moulded-in washer and counterbored screw hole, floor face down (Ø20 × 10, M4 by default)",
        params=[("mount_diameter", "Top (mounting) diameter", 20, 6, 80, "mm"), ("floor_diameter", "Floor diameter", 16, 4, 80, "mm"), ("height", "Height", 10, 3, 50, "mm"),
                ("bore_diameter", "Screw hole (0 = none)", 4.5, 0, 12, "mm")],
        build=f"""D=p['mount_diameter']; f=p['floor_diameter']; h=p['height']; b=p['bore_diameter']
foot=Cone(f/2,D/2,h,{MIN})
if b<=0:
    return foot
cb=h*.55
foot=foot-cyl(b,h)-cyl(b*2.2,cb)
washer=tube(b*2.15,b,min(1,cb*.3),cb-min(1,cb*.3))
return Compound(children=[paint(foot,{RUBBER},'rubber'),paint(washer,{ZINC},'washer')])""",
        sizes=[s("Ø12 × 6, M3", mount_diameter=12, floor_diameter=10, height=6, bore_diameter=3.4), s("Ø15 × 8, M3", mount_diameter=15, floor_diameter=12, height=8, bore_diameter=3.4),
               s("Ø20 × 10, M4", mount_diameter=20, floor_diameter=16, height=10, bore_diameter=4.5), s("Ø25 × 12, M5", mount_diameter=25, floor_diameter=20, height=12, bore_diameter=5.5),
               s("Ø30 × 15, M6", mount_diameter=30, floor_diameter=24, height=15, bore_diameter=6.5), s("Ø40 × 20, M8", mount_diameter=40, floor_diameter=32, height=20, bore_diameter=8.5)],
        mates="Screw hole passes the M-size screw into the chassis; the top face sits flat against it"),
    "cable_chain_link": dict(title="Cable drag-chain link", category="Hinges & hardware", color=BLACK, metallic=0, density=1150,
        summary="One link of a plastic energy chain, running along Y (15 × 10 mm inside by default)",
        params=[("inner_width", "Inner width", 15, 5, 100, "mm"), ("inner_height", "Inner height", 10, 5, 60, "mm"), ("length", "Link pitch", 20, 8, 80, "mm"),
                ("wall", "Side wall", 2.5, 1, 8, "mm")],
        build="""iw=p['inner_width']; ih=p['inner_height']; P=p['length']; sw=p['wall']; H=ih+2*sw; x=iw/2+sw/2
plate=Plane.YZ*Pos(0,H/2)*SlotOverall(P*1.25,H)
side=Pos(-sw/2,0,0)*extrude(plate,sw)
link=box(iw+2*sw,P*.5,sw)+box(iw+2*sw,P*.35,sw,0,0,H-sw)
for sx in (-1,1):
    link=link+Pos(sx*x,0,0)*side+xcyl(H*.4,sw*.6,sx*(x+sw*.8),P/2,H/2)
    link=link-xcyl(H*.4+.2,sw+.2,sx*x,-P/2,H/2)
return link""",
        sizes=[s("7 × 7 (typical)", inner_width=7, inner_height=7, length=12, wall=1.8), s("10 × 10 (typical)", inner_width=10, inner_height=10, length=18, wall=2.2),
               s("10 × 15 (typical)", inner_width=15, inner_height=10, length=18, wall=2.2), s("10 × 20 (typical)", inner_width=20, inner_height=10, length=18, wall=2.2),
               s("15 × 20 (typical)", inner_width=20, inner_height=15, length=26, wall=2.5), s("15 × 30 (typical)", inner_width=30, inner_height=15, length=26, wall=2.5),
               s("18 × 25 (typical)", inner_width=25, inner_height=18, length=37, wall=3), s("25 × 38 (typical)", inner_width=38, inner_height=25, length=46, wall=3.5)],
        note="Chain links Revolute-mate pin to hole; the bend radius depends on the link stop angle",
        mates="Inner width × height must clear the cable bundle; links of the same size snap together pin to hole"),
    "disc_magnet": dict(title="Neodymium magnet (disc / ring)", category="Hinges & hardware", color=NICKEL, metallic=.5, density=7500,
        summary="N35–N52 NdFeB disc, ring or countersunk magnet, nickel plated, axially magnetised (Ø10 × 3 by default)",
        params=[("diameter", "Diameter", 10, 1, 80, "mm"), ("height", "Thickness", 3, .5, 40, "mm"), ("bore_diameter", "Centre hole (0 = none)", 0, 0, 40, "mm"),
                ("countersink_diameter", "Countersink diameter (0 = none)", 0, 0, 60, "mm")],
        build=f"""D=p['diameter']; h=p['height']; b=p['bore_diameter']; c=p['countersink_diameter']
m=cyl(D,h)
if b>0:
    m=m-cyl(b,h)
    if c>b:
        k=min((c-b)/2,h*.8)
        m=m-Pos(0,0,h-k)*Cone(b/2,c/2,k,{MIN})
return m""",
        sizes=[s("3 × 1", diameter=3, height=1, bore_diameter=0, countersink_diameter=0), s("5 × 2", diameter=5, height=2, bore_diameter=0, countersink_diameter=0),
               s("6 × 3", diameter=6, height=3, bore_diameter=0, countersink_diameter=0), s("8 × 3", diameter=8, height=3, bore_diameter=0, countersink_diameter=0),
               s("10 × 2", diameter=10, height=2, bore_diameter=0, countersink_diameter=0), s("10 × 3", diameter=10, height=3, bore_diameter=0, countersink_diameter=0),
               s("10 × 5", diameter=10, height=5, bore_diameter=0, countersink_diameter=0), s("12 × 5", diameter=12, height=5, bore_diameter=0, countersink_diameter=0),
               s("15 × 3", diameter=15, height=3, bore_diameter=0, countersink_diameter=0), s("20 × 5", diameter=20, height=5, bore_diameter=0, countersink_diameter=0),
               s("25 × 10", diameter=25, height=10, bore_diameter=0, countersink_diameter=0), s("Ring 10 × 3, Ø3 hole", diameter=10, height=3, bore_diameter=3, countersink_diameter=0),
               s("Countersunk 12 × 4 (M3)", diameter=12, height=4, bore_diameter=3.5, countersink_diameter=7),
               s("Countersunk 20 × 4 (M4)", diameter=20, height=4, bore_diameter=4.5, countersink_diameter=9)],
        note="Pull force rises with diameter and thickness (a 10 × 3 N52 disc holds about 2 kg on thick steel); brittle, keep away from electronics",
        mates="Press or glue into a pocket of the same diameter; countersunk magnets take a countersunk screw of the hole size"),
    # ================================================================ pneumatics
    "air_cylinder": dict(title="Mini air cylinder (ISO 6432)", category="Pneumatics", color=STAINLESS, metallic=.35, density=3000, multi=True,
        summary="Round stainless double-acting cylinder with rear eye, nose nut and rod on top (Ø16 bore, 50 mm stroke by default)",
        params=[("piston_diameter", "Bore", 16, 6, 40, "mm"), ("shaft_diameter", "Rod diameter", 6, 2, 16, "mm"), ("stroke", "Stroke", 50, 5, 500, "mm"),
                ("shaft_length", "Rod extension (retracted)", 16, 4, 600, "mm")],
        build=f"""B=p['piston_diameter']; rd=p['shaft_diameter']; S=p['stroke']
Dt=B+2*max(1.2,B*.1); Dc=Dt+2; ch=B*.5+4; Lb=S+B*.8+10; e=rd*2.5
nd=12 if B<=10 else 16 if B<=16 else 22
eye=box(Dc*.6,rd*2,e)&cyl(Dc,e)
eye=eye-ycyl(rd,rd*3,0,0,e*.45)
z1=e+ch; z2=z1+Lb
caps=eye+cyl(Dc,ch,e)+cyl(Dc,ch,z2)+cyl(nd,nd*.9,z2+ch)
caps=caps-xcyl(min(5,ch*.6),Dc/2,Dc/4,0,e+ch/2)-xcyl(min(5,ch*.6),Dc/2,Dc/4,0,z2+ch/2)
nut=hexagon(nd*1.45,nd*.4,z2+ch+nd*.3)-cyl(nd,nd*.4,z2+ch+nd*.3)
rod_=cyl(rd,p['shaft_length'],z2+ch+nd*.9)
return Compound(children=[paint(caps,{ALUMINIUM},'end caps'),paint(cyl(Dt,Lb,z1),{STAINLESS},'barrel'),paint(nut,{ZINC},'nose nut'),paint(rod_,{SILVER},'piston rod')])""",
        sizes=[s("Ø8 × 25 (rod 4)", piston_diameter=8, shaft_diameter=4, stroke=25, shaft_length=12), s("Ø10 × 50 (rod 4)", piston_diameter=10, shaft_diameter=4, stroke=50, shaft_length=12),
               s("Ø12 × 50 (rod 6)", piston_diameter=12, shaft_diameter=6, stroke=50, shaft_length=16), s("Ø16 × 50 (rod 6)", piston_diameter=16, shaft_diameter=6, stroke=50, shaft_length=16),
               s("Ø16 × 100 (rod 6)", piston_diameter=16, shaft_diameter=6, stroke=100, shaft_length=16), s("Ø20 × 100 (rod 8)", piston_diameter=20, shaft_diameter=8, stroke=100, shaft_length=20),
               s("Ø25 × 100 (rod 10)", piston_diameter=25, shaft_diameter=10, stroke=100, shaft_length=22), s("Ø25 × 200 (rod 10)", piston_diameter=25, shaft_diameter=10, stroke=200, shaft_length=22)],
        note="Force ≈ pressure × piston area (Ø16 at 6 bar ≈ 120 N push); Slider-mate the rod and give it an Air cylinder drive",
        mates="Rod thread (M4 / M6 / M8 / M10×1.25) takes rod clevises; nose thread and nut fit a panel hole; M5 or G⅛ ports take push-in fittings"),
    "push_in_fitting": dict(title="Push-in fitting (straight)", category="Pneumatics", color=NICKEL, metallic=.4, density=3000, multi=True,
        summary="One-touch male connector: threaded port below, tube socket on top (6 mm tube to G⅛ by default)",
        params=[("inner_diameter", "Tube OD", 6, 3, 16, "mm"), ("thread_diameter", "Port thread", 9.73, 4, 21, "mm"), ("thread_length", "Thread length", 7, 3, 15, "mm"),
                ("across_flats", "Hex", 12, 7, 27, "mm"), ("body_diameter", "Body diameter", 12, 6, 28, "mm"), ("height", "Overall height", 22, 10, 50, "mm")],
        build=f"""tb=p['inner_diameter']; td=p['thread_diameter']; tl=p['thread_length']; af=p['across_flats']; bd=p['body_diameter']; H=p['height']
hx=af*.35; cl=min(4,H*.15); zb=tl+hx
metal=cyl(td,tl)+hexagon(af,hx,tl)-cyl(td*.5,zb)
body=cyl(bd,H-zb-cl,zb)-cyl(tb,H-zb-cl,zb+2)-cyl(td*.5,2,zb)
collar=tube(bd*.88,tb,cl,H-cl)
return Compound(children=[paint(metal,{NICKEL},'threaded body'),paint(body,{BLACK},'body'),paint(collar,{NYLON_BLUE},'release collar')])""",
        sizes=[s("PC4-M5 (4 mm tube)", inner_diameter=4, thread_diameter=5, thread_length=4, across_flats=8, body_diameter=9.5, height=18),
               s("PC4-01 (4 mm, G⅛)", inner_diameter=4, thread_diameter=9.73, thread_length=7, across_flats=12, body_diameter=10, height=21),
               s("PC6-M5 (6 mm tube)", inner_diameter=6, thread_diameter=5, thread_length=4, across_flats=10, body_diameter=12, height=20),
               s("PC6-01 (6 mm, G⅛)", inner_diameter=6, thread_diameter=9.73, thread_length=7, across_flats=12, body_diameter=12, height=22),
               s("PC6-02 (6 mm, G¼)", inner_diameter=6, thread_diameter=13.16, thread_length=9, across_flats=14, body_diameter=12, height=24),
               s("PC8-01 (8 mm, G⅛)", inner_diameter=8, thread_diameter=9.73, thread_length=7, across_flats=14, body_diameter=14.5, height=25),
               s("PC8-02 (8 mm, G¼)", inner_diameter=8, thread_diameter=13.16, thread_length=9, across_flats=17, body_diameter=14.5, height=26),
               s("PC10-02 (10 mm, G¼)", inner_diameter=10, thread_diameter=13.16, thread_length=9, across_flats=17, body_diameter=17, height=28),
               s("PC10-03 (10 mm, G⅜)", inner_diameter=10, thread_diameter=16.66, thread_length=10, across_flats=21, body_diameter=17, height=30),
               s("PC12-03 (12 mm, G⅜)", inner_diameter=12, thread_diameter=16.66, thread_length=10, across_flats=21, body_diameter=20, height=32),
               s("PC12-04 (12 mm, G½)", inner_diameter=12, thread_diameter=20.96, thread_length=12, across_flats=24, body_diameter=20, height=35)],
        mates="Socket takes tube of the stated OD; the thread (M5, G⅛, G¼ ...) screws into a port of that size"),
    "push_in_elbow": dict(title="Push-in elbow (male)", category="Pneumatics", color=NICKEL, metallic=.4, density=3000, multi=True,
        summary="Swivel elbow: threaded port at the origin, tube socket facing +X (6 mm tube to G⅛ by default)",
        params=[("tube_od", "Tube OD", 6, 3, 16, "mm"), ("port_thread", "Port thread", 9.73, 4, 21, "mm"), ("thread_length", "Thread length", 7, 3, 15, "mm"),
                ("across_flats", "Hex", 12, 7, 27, "mm"), ("body_diameter", "Body diameter", 12, 6, 28, "mm"), ("arm_length", "Arm length (axis to tube end)", 20, 8, 50, "mm")],
        build=f"""tb=p['tube_od']; td=p['port_thread']; tl=p['thread_length']; af=p['across_flats']; bd=p['body_diameter']; A=p['arm_length']
hx=af*.35; zb=tl+hx; zc=zb+bd*.55; cl=min(4,A*.2)
metal=cyl(td,tl)+hexagon(af,hx,tl)-cyl(td*.5,zb)
body=cyl(bd,zc-zb,zb)+Pos(0,0,zc)*Sphere(bd/2)+xcyl(bd,A-cl,(A-cl)/2,0,zc)-xcyl(tb,A*.6,A-A*.3,0,zc)
collar=xcyl(bd*.88,cl,A-cl/2,0,zc)-xcyl(tb,cl+1,A-cl/2,0,zc)
return Compound(children=[paint(metal,{NICKEL},'threaded body'),paint(body,{BLACK},'elbow'),paint(collar,{NYLON_BLUE},'release collar')])""",
        sizes=[s("PL4-M5 (4 mm tube)", tube_od=4, port_thread=5, thread_length=4, across_flats=8, body_diameter=9.5, arm_length=15),
               s("PL4-01 (4 mm, G⅛)", tube_od=4, port_thread=9.73, thread_length=7, across_flats=12, body_diameter=10, arm_length=17),
               s("PL6-M5 (6 mm tube)", tube_od=6, port_thread=5, thread_length=4, across_flats=10, body_diameter=12, arm_length=18),
               s("PL6-01 (6 mm, G⅛)", tube_od=6, port_thread=9.73, thread_length=7, across_flats=12, body_diameter=12, arm_length=20),
               s("PL6-02 (6 mm, G¼)", tube_od=6, port_thread=13.16, thread_length=9, across_flats=14, body_diameter=12, arm_length=20),
               s("PL8-01 (8 mm, G⅛)", tube_od=8, port_thread=9.73, thread_length=7, across_flats=14, body_diameter=14.5, arm_length=23),
               s("PL8-02 (8 mm, G¼)", tube_od=8, port_thread=13.16, thread_length=9, across_flats=17, body_diameter=14.5, arm_length=23),
               s("PL10-02 (10 mm, G¼)", tube_od=10, port_thread=13.16, thread_length=9, across_flats=17, body_diameter=17, arm_length=27),
               s("PL10-03 (10 mm, G⅜)", tube_od=10, port_thread=16.66, thread_length=10, across_flats=21, body_diameter=17, arm_length=27),
               s("PL12-03 (12 mm, G⅜)", tube_od=12, port_thread=16.66, thread_length=10, across_flats=21, body_diameter=20, arm_length=31),
               s("PL12-04 (12 mm, G½)", tube_od=12, port_thread=20.96, thread_length=12, across_flats=24, body_diameter=20, arm_length=31)],
        mates="Socket takes tube of the stated OD; the thread (M5, G⅛, G¼ ...) screws into a port of that size; the elbow swivels on it"),
    "solenoid_valve": dict(title="Solenoid valve (5/2 way)", category="Pneumatics", color=ALUMINIUM, metallic=.2, density=4500, multi=True,
        summary="Spool valve body with solenoid coil and plug, ports 2 and 4 on top (4V210-08 style, G¼ ports, single solenoid by default)",
        params=[("width", "Body length", 58, 30, 140, "mm"), ("depth", "Body width", 22, 12, 50, "mm"), ("height", "Body height", 22, 12, 50, "mm"),
                ("port_diameter", "Port thread", 13.16, 4, 21, "mm"), ("coils", "Solenoids (1 single, 2 double)", 1, 1, 2, "count")],
        build=f"""W=p['width']; D=p['depth']; H=p['height']; pd=p['port_diameter']; n=int(round(p['coils'])); lc=H*1.35
body=box(W,D,H)-holes([(-W*.18,0),(W*.18,0)],pd*.85,H*.4,H*.6)-holes([(-W*.28,0),(0,0),(W*.28,0)],pd*.85,H*.4)
body=body-holes([(-W/2+3,0),(W/2-3,0)],min(4.5,D*.2),H)
coil_=box(lc,D,H*1.1,W/2+lc/2,0,0)
plug=box(lc*.85,D*.9,H*.5,W/2+lc/2,0,H*1.1)
ends=[]
if n>1:
    coil_=coil_+Pos(-W-lc,0,0)*box(lc,D,H*1.1,W/2+lc/2,0,0)
    plug=plug+Pos(-W-lc,0,0)*box(lc*.85,D*.9,H*.5,W/2+lc/2,0,H*1.1)
else:
    ends.append(paint(box(H*.4,D*.95,H*.95,-W/2-H*.2,0,0),{ALUMINIUM},'end cap'))
return Compound(children=[paint(body,{ALUMINIUM},'valve body'),paint(coil_,{BLACK},'solenoid'),paint(plug,(.25,.26,.28),'DIN plug')]+ends)""",
        sizes=[s("4V110-06 (G⅛, typical)", width=48, depth=18, height=18, port_diameter=9.73, coils=1), s("4V210-08 (G¼, typical)", width=58, depth=22, height=22, port_diameter=13.16, coils=1),
               s("4V220-08 double (G¼, typical)", width=58, depth=22, height=22, port_diameter=13.16, coils=2), s("4V310-10 (G⅜, typical)", width=72, depth=30, height=30, port_diameter=16.66, coils=1),
               s("4V410-15 (G½, typical)", width=96, depth=40, height=40, port_diameter=20.96, coils=1)],
        note="Ports: 1 = supply (underneath), 2 and 4 = to the cylinder (top), 3 and 5 = exhaust (underneath); fit silencers on 3 and 5",
        mates="Port thread decides the fittings (G¼ ports take PC6-02 / PC8-02 push-in fittings); two through holes take M4 screws"),
    "air_tube": dict(title="Pneumatic tube (PU)", category="Pneumatics", color=PU_BLUE, metallic=0, density=1200,
        summary="Polyurethane air hose, length vertical (6 × 4 mm, 100 mm by default)",
        params=[("diameter", "Outer diameter", 6, 2, 25, "mm"), ("inner_diameter", "Inner diameter", 4, 1, 20, "mm"), ("height", "Length", 100, 5, 2000, "mm")],
        build="return tube(p['diameter'],p['inner_diameter'],p['height'])",
        sizes=[s("4 × 2.5", diameter=4, inner_diameter=2.5, height=100), s("6 × 4", diameter=6, inner_diameter=4, height=100), s("8 × 5", diameter=8, inner_diameter=5, height=100),
               s("10 × 6.5", diameter=10, inner_diameter=6.5, height=100), s("12 × 8", diameter=12, inner_diameter=8, height=100), s("16 × 12", diameter=16, inner_diameter=12, height=100),
               s("5/32\" (3.97 × 2.4)", diameter=3.97, inner_diameter=2.4, height=100), s("¼\" (6.35 × 4.3)", diameter=6.35, inner_diameter=4.3, height=100)],
        mates="Outer diameter decides the push-in fitting (6 mm tube into a 6 mm socket)"),
    "silencer": dict(title="Exhaust silencer (sintered bronze)", category="Pneumatics", color=BRONZE, metallic=.3, density=6000, multi=True,
        summary="Sintered bronze muffler on a brass threaded hex (G⅛ by default)",
        params=[("thread_diameter", "Port thread", 9.73, 4, 27, "mm"), ("thread_length", "Thread length", 6, 3, 15, "mm"), ("across_flats", "Hex", 14, 7, 32, "mm"),
                ("body_diameter", "Filter diameter", 10, 5, 40, "mm"), ("height", "Overall height", 22, 10, 80, "mm")],
        build=f"""td=p['thread_diameter']; tl=p['thread_length']; af=p['across_flats']; bd=p['body_diameter']; H=p['height']; hx=af*.3; zb=tl+hx; k=bd*.25
brass=cyl(td,tl)+hexagon(af,hx,tl)
filt=cyl(bd,H-zb-k,zb)+Pos(0,0,H-k)*Cone(bd/2,bd*.3,k,{MIN})
return Compound(children=[paint(brass,{BRASS},'brass fitting'),paint(filt,{BRONZE},'sintered filter')])""",
        sizes=[s("BSL-M5 (typical)", thread_diameter=5, thread_length=4, across_flats=8, body_diameter=6, height=14),
               s("BSL-01 G⅛ (typical)", thread_diameter=9.73, thread_length=6, across_flats=14, body_diameter=10, height=22),
               s("BSL-02 G¼ (typical)", thread_diameter=13.16, thread_length=8, across_flats=17, body_diameter=14, height=28),
               s("BSL-03 G⅜ (typical)", thread_diameter=16.66, thread_length=9, across_flats=21, body_diameter=18, height=33),
               s("BSL-04 G½ (typical)", thread_diameter=20.96, thread_length=11, across_flats=24, body_diameter=22, height=38)],
        mates="Screws into an exhaust port of the same thread (valve ports 3 and 5)"),
    "pressure_regulator": dict(title="Pressure regulator with gauge", category="Pneumatics", color=(.66, .68, .70), metallic=.2, density=2200, multi=True,
        summary="Diaphragm regulator: body with in/out ports along X, gauge facing −Y, adjusting knob on top (G¼ size by default)",
        params=[("width", "Body width", 40, 25, 90, "mm"), ("height", "Overall height", 95, 50, 200, "mm"), ("port_diameter", "Port thread", 13.16, 4, 27, "mm"),
                ("gauge_diameter", "Gauge diameter", 40, 20, 63, "mm")],
        build=f"""W=p['width']; H=p['height']; gd=p['gauge_diameter']; zb=W*.2; bh=W*1.05; zc=zb+bh/2; kh=W*.35
body=cyl(W*.5,zb)+box(W,W,bh,0,0,zb)-xcyl(p['port_diameter']*.85,W+1,0,0,zc)
bonnet=Pos(0,0,zb+bh)*Cone(W*.45,W*.32,H-kh-zb-bh,{MIN})
knob=cyl(W*.62,kh,H-kh)
gauge=ycyl(gd,gd*.3,0,-W/2-gd*.15,zc)
face=ycyl(gd*.86,.4,0,-W/2-gd*.3-.2,zc)
return Compound(children=[paint(body,(.66,.68,.70),'body'),paint(bonnet+knob,{BLACK},'bonnet and knob'),paint(gauge,{SILVER},'gauge'),paint(face,{WHITE},'gauge dial')])""",
        sizes=[s("M5 / G⅛ mini (typical)", width=28, height=65, port_diameter=9.73, gauge_diameter=26), s("G¼ (typical)", width=40, height=95, port_diameter=13.16, gauge_diameter=40),
               s("G⅜ (typical)", width=53, height=125, port_diameter=16.66, gauge_diameter=40), s("G½ (typical)", width=70, height=150, port_diameter=20.96, gauge_diameter=50)],
        note="Set the outlet pressure with the knob (typically 0.5–8.5 bar); flow direction is marked on the body",
        mates="Port thread decides the fittings (G¼ ports take PC6-02 / PC8-02); the gauge port is G⅛ or 1/8 NPT"),
    # ================================================================ wheels & casters
    "robot_wheel": dict(title="Robot wheel (tyre and spoked hub)", category="Wheels & casters", color=RUBBER, metallic=0, density=1100, multi=True,
        summary="Rubber tyre with tread on a spoked plastic hub, axis vertical (65 × 26 mm TT-motor wheel by default)",
        params=[("diameter", "Tyre diameter", 65, 20, 300, "mm"), ("height", "Tyre width", 26, 5, 120, "mm"), ("rim_diameter", "Rim diameter", 50, 12, 280, "mm"),
                ("bore_diameter", "Bore", 5.4, 2, 30, "mm"), ("hub_diameter", "Hub diameter", 14, 5, 60, "mm"), ("spokes", "Spokes (0 = solid web)", 5, 0, 12, "count")],
        build=f"""D=p['diameter']; w=p['height']; rd=p['rim_diameter']; hd=p['hub_diameter']; n=int(round(p['spokes'])); wall=max(1.5,rd*.06)
m=int(min(48,pi*D/4))
tyre=extrude(Circle(D/2)-Circle(rd/2)-circles(polar(m,D/2),max(1,D*.035)),w)
hub=extrude(Circle(rd/2)-Circle(rd/2-wall)+Circle(hd/2)-Circle(p['bore_diameter']/2),w)
rm=(hd/2+rd/2-wall)/2; ln=rd/2-wall-hd/2+1
if n>0:
    web=[Rot(0,0,360*i/n)*Pos(rm,0)*Rectangle(ln,max(2,rd*.08)) for i in range(n)]
    hub=hub+Pos(0,0,w*.3)*extrude(web[0]+web[1:] if n>1 else web[0],w*.4)
else:
    hub=hub+Pos(0,0,w*.35)*extrude(Circle(rd/2-wall+.1)-Circle(hd/2-.1),w*.3)
return Compound(children=[paint(tyre,{RUBBER},'tyre'),paint(hub,{YELLOW},'hub')])""",
        sizes=[s("TT motor wheel 65 × 26", diameter=65, height=26, rim_diameter=50, bore_diameter=5.4, hub_diameter=14, spokes=5),
               s("60 × 8 mm (3 mm shaft)", diameter=60, height=8, rim_diameter=52, bore_diameter=3, hub_diameter=10, spokes=6),
               s("80 × 10 mm (4 mm shaft)", diameter=80, height=10, rim_diameter=70, bore_diameter=4, hub_diameter=12, spokes=6),
               s("90 × 10 mm (3 mm shaft)", diameter=90, height=10, rim_diameter=80, bore_diameter=3, hub_diameter=12, spokes=6),
               s("100 × 40 mm (6 mm shaft)", diameter=100, height=40, rim_diameter=76, bore_diameter=6, hub_diameter=20, spokes=6),
               s("120 × 50 mm (8 mm shaft)", diameter=120, height=50, rim_diameter=90, bore_diameter=8, hub_diameter=24, spokes=8),
               s("150 × 60 mm (12 mm shaft)", diameter=150, height=60, rim_diameter=110, bore_diameter=12, hub_diameter=30, spokes=8)],
        note="Revolute-mate the bore on the motor shaft and give it a Wheel drive; rolling radius = tyre diameter / 2",
        mates="Bore fits the motor shaft of that diameter (TT motor: 5.4 mm D-shaft)"),
    "omni_wheel": dict(title="Omni wheel", category="Wheels & casters", color=ALUMINIUM, metallic=.2, density=1100, multi=True,
        summary="Double-row omni wheel with free rollers around the rim, axis vertical (Ø60 × 26, 2 × 9 rollers by default)",
        params=[("diameter", "Diameter", 60, 30, 250, "mm"), ("height", "Width", 26, 10, 80, "mm"), ("rollers", "Rollers per row", 9, 5, 20, "count"),
                ("bore_diameter", "Bore", 6, 2, 30, "mm")],
        build=f"""D=p['diameter']; w=p['height']; n=int(round(p['rollers'])); R=D/2; dr=min(D*.18,w*.4); lr=2*(R-dr/2)*sin(pi/n)*.92; t=w*.06
roller=barrel(dr,lr,R)
rs=[]
for row,z in ((0,w*.27),(1,w*.73)):
    for i in range(n):
        a=360*(i+row*.5)/n
        rs.append(Rot(0,0,a)*Pos(R-dr/2,0,z)*Rot(90,0,0)*roller)
hub=cyl(D-2.2*dr,w)+cyl(D-dr*.9,t)+cyl(D-dr*.9,t,w-t)+cyl(D-dr*.9,t,w/2-t/2)-cyl(p['bore_diameter'],w)
return Compound(children=[paint(hub,{ALUMINIUM},'hub'),paint(Compound(children=rs),{GREY_RUBBER},'rollers')])""",
        sizes=[s("Ø48, 2 × 7 rollers (typical)", diameter=48, height=22, rollers=7, bore_diameter=5), s("Ø60, 2 × 9 rollers (typical)", diameter=60, height=26, rollers=9, bore_diameter=6),
               s("Ø82, 2 × 10 rollers (typical)", diameter=82, height=28, rollers=10, bore_diameter=8), s("Ø100, 2 × 10 rollers (typical)", diameter=100, height=32, rollers=10, bore_diameter=8),
               s("4\" (Ø101.6), 2 × 12 rollers (typical)", diameter=101.6, height=30, rollers=12, bore_diameter=12.7),
               s("Ø127, 2 × 12 rollers (typical)", diameter=127, height=38, rollers=12, bore_diameter=12), s("Ø152, 2 × 14 rollers (typical)", diameter=152, height=45, rollers=14, bore_diameter=14)],
        note="Rollers turn freely so the wheel can also slide sideways; use three or four at 120°/90° for holonomic drive",
        mates="Bore fits the drive shaft of that diameter"),
    "mecanum_wheel": dict(title="Mecanum wheel", category="Wheels & casters", color=ALUMINIUM, metallic=.2, density=1400, multi=True,
        summary="Wheel with rollers at 45° to its axis between two side plates, axis vertical (Ø80 × 34, 9 rollers, left-hand by default)",
        params=[("diameter", "Diameter", 80, 40, 250, "mm"), ("height", "Width", 34, 15, 100, "mm"), ("rollers", "Rollers", 9, 6, 16, "count"),
                ("bore_diameter", "Bore", 6, 2, 30, "mm"), ("handedness", "Hand (0 left, 1 right)", 0, 0, 1, "count")],
        build=f"""D=p['diameter']; w=p['height']; n=int(round(p['rollers'])); R=D/2; dr=D*.2; t=w*.1; lr=min((w-2*t)*1.2,w*1.38-dr)
sg=-1 if p['handedness']>.5 else 1
roller=barrel(dr,lr,R)
rs=[]
for i in range(n):
    a=2*pi*i/n
    c=Vector((R-dr/2)*cos(a),(R-dr/2)*sin(a),w/2)
    ax=Vector(-sin(a)*.7071,cos(a)*.7071,sg*.7071)
    rs.append(Plane(origin=c,z_dir=ax)*roller)
hub=cyl(D-dr*.7,t)+cyl(D-dr*.7,t,w-t)+cyl(D*.45,w)-cyl(p['bore_diameter'],w)
return Compound(children=[paint(hub,{ALUMINIUM},'side plates and hub'),paint(Compound(children=rs),{GREY_RUBBER},'rollers')])""",
        sizes=[s("Ø60, 7 rollers (typical)", diameter=60, height=28, rollers=7, bore_diameter=4, handedness=0), s("Ø80, 9 rollers (typical)", diameter=80, height=34, rollers=9, bore_diameter=6, handedness=0),
               s("Ø96, 10 rollers (typical)", diameter=96, height=38, rollers=10, bore_diameter=8, handedness=0), s("Ø100, 9 rollers (typical)", diameter=100, height=45, rollers=9, bore_diameter=8, handedness=0),
               s("Ø127 (5\"), 10 rollers (typical)", diameter=127, height=50, rollers=10, bore_diameter=12, handedness=0),
               s("Ø152 (6\"), 12 rollers (typical)", diameter=152, height=60, rollers=12, bore_diameter=12, handedness=0),
               s("Ø203 (8\"), 12 rollers (typical)", diameter=203, height=75, rollers=12, bore_diameter=15, handedness=0)],
        note="Use two left-hand and two right-hand wheels in an X pattern; strafing comes from driving the pairs in opposite directions",
        mates="Bore fits the drive shaft of that diameter; pair with the opposite-hand wheel"),
    "swivel_caster": dict(title="Swivel plate caster", category="Wheels & casters", color=ZINC, metallic=.3, density=3000, multi=True,
        summary="Top-plate caster with swivel race and offset fork, wheel on the floor (50 mm wheel by default)",
        params=[("diameter", "Wheel diameter", 50, 20, 200, "mm"), ("wheel_width", "Wheel width", 18, 8, 60, "mm"), ("height", "Overall height", 72, 30, 250, "mm"),
                ("plate_size", "Plate size", 52, 25, 140, "mm"), ("hole_spacing", "Hole spacing (square)", 38, 15, 120, "mm")],
        build="return caster(p,True)",
        sizes=[s("25 mm (typical)", diameter=25, wheel_width=10, height=38, plate_size=30, hole_spacing=20), s("40 mm (typical)", diameter=40, wheel_width=15, height=58, plate_size=45, hole_spacing=32),
               s("50 mm (typical)", diameter=50, wheel_width=18, height=72, plate_size=52, hole_spacing=38), s("75 mm (typical)", diameter=75, wheel_width=24, height=100, plate_size=65, hole_spacing=48),
               s("100 mm (typical)", diameter=100, wheel_width=30, height=128, plate_size=85, hole_spacing=65), s("125 mm (typical)", diameter=125, wheel_width=35, height=155, plate_size=100, hole_spacing=75)],
        note="Rolls freely and swivels about the plate centre; use rigid casters or driven wheels to steer",
        mates="Four plate holes take screws of about M5–M8 on the hole spacing square"),
    "rigid_caster": dict(title="Rigid plate caster", category="Wheels & casters", color=ZINC, metallic=.3, density=3000, multi=True,
        summary="Top-plate caster with a fixed fork, wheel on the floor (50 mm wheel by default)",
        params=[("diameter", "Wheel diameter", 50, 20, 200, "mm"), ("wheel_width", "Wheel width", 18, 8, 60, "mm"), ("height", "Overall height", 72, 30, 250, "mm"),
                ("plate_size", "Plate size", 52, 25, 140, "mm"), ("hole_spacing", "Hole spacing (square)", 38, 15, 120, "mm")],
        build="return caster(p,False)",
        sizes=[s("25 mm (typical)", diameter=25, wheel_width=10, height=38, plate_size=30, hole_spacing=20), s("40 mm (typical)", diameter=40, wheel_width=15, height=58, plate_size=45, hole_spacing=32),
               s("50 mm (typical)", diameter=50, wheel_width=18, height=72, plate_size=52, hole_spacing=38), s("75 mm (typical)", diameter=75, wheel_width=24, height=100, plate_size=65, hole_spacing=48),
               s("100 mm (typical)", diameter=100, wheel_width=30, height=128, plate_size=85, hole_spacing=65), s("125 mm (typical)", diameter=125, wheel_width=35, height=155, plate_size=100, hole_spacing=75)],
        mates="Four plate holes take screws of about M5–M8 on the hole spacing square; pair with swivel casters of the same height"),
    "track_sprocket": dict(title="Track drive sprocket / idler", category="Wheels & casters", color=ALUMINIUM, metallic=.2, density=2700,
        summary="Double-rim sprocket for link tracks with a gap for the guide horns; idler = smooth rims (12 teeth, 15 mm track pitch by default)",
        params=[("teeth", "Teeth", 12, 6, 40, "count"), ("pitch", "Track pitch", 15, 5, 60, "mm"), ("height", "Width", 20, 6, 100, "mm"),
                ("bore_diameter", "Bore", 6, 2, 40, "mm"), ("hub_diameter", "Hub diameter", 16, 6, 80, "mm"), ("idler", "Idler (0 sprocket, 1 smooth)", 0, 0, 1, "count")],
        build="""n=int(round(p['teeth'])); P=p['pitch']; w=p['height']; pd=P/sin(pi/n); od=pd+P*.3; rw=w*.3
rim=Circle(od/2) if p['idler']>.5 else Circle(od/2)-circles(polar(n,pd/2),P*.5)
body=extrude(rim-Circle(pd*.3),rw)+Pos(0,0,w-rw)*extrude(rim-Circle(pd*.3),rw)
body=body+cyl(pd*.62,w)+cyl(p['hub_diameter'],w)
return body-cyl(p['bore_diameter'],w)""",
        sizes=[s("12 T, 15 mm pitch", teeth=12, pitch=15, height=20, bore_diameter=6, hub_diameter=16, idler=0), s("12 T idler, 15 mm pitch", teeth=12, pitch=15, height=20, bore_diameter=6, hub_diameter=16, idler=1),
               s("9 T, 20 mm pitch", teeth=9, pitch=20, height=30, bore_diameter=8, hub_diameter=20, idler=0), s("10 T, 25 mm pitch", teeth=10, pitch=25, height=40, bore_diameter=10, hub_diameter=24, idler=0),
               s("16 T, 10 mm pitch", teeth=16, pitch=10, height=15, bore_diameter=5, hub_diameter=14, idler=0)],
        note="Pitch diameter = pitch / sin(180° / teeth); give the sprocket a Wheel drive and wrap the track round it and the idlers",
        mates="Track pitch decides the track it drives; bore fits the drive shaft"),
}


def validate(kind, v):
    def need(ok, message):
        if not ok:
            raise ValueError(message)

    def whole(*names):
        for name in names:
            need(abs(v[name] - round(v[name])) < 1e-6, f"{name.replace('_', ' ').capitalize()} must be a whole number")

    if kind == "nylon_hex_standoff":
        need(v["across_flats"] >= v["bore_diameter"] + 1.2, "Standoff wall must be at least 0.6 mm")
    elif kind == "mm_hex_standoff":
        need(v["across_flats"] >= v["thread_diameter"] + 1.2, "Hex body must be wider than the studs")
    elif kind in ("round_spacer", "air_tube", "round_tube"):
        need(v["inner_diameter"] <= v["diameter"] - .6, "Inner diameter must leave a wall of at least 0.3 mm")
    elif kind == "pcb_snap_spacer":
        pass
    elif kind == "shoulder_spacer":
        need(v["inner_diameter"] <= v["diameter"] - .8 and v["diameter"] <= v["flange_diameter"] - 1, "Need hole < shoulder < flange with walls of at least 0.4 mm")
        need(v["flange_thickness"] < v["height"], "Flange must be thinner than the overall height")
    elif kind == "clevis_pin":
        need(v["height"] >= v["diameter"] * 1.2 + 4, "Pin is too short for its split-pin hole")
    elif kind == "cotter_pin":
        need(v["height"] >= v["diameter"] * 3, "Split pin legs must be at least three times its size")
    elif kind == "e_clip":
        need(v["outer_diameter"] >= v["inner_diameter"] * 1.5 + .5, "Outer diameter must be at least 1.5 × the groove diameter")
    elif kind in ("external_circlip", "internal_circlip"):
        need(v["radial_width"] < v["lug_width"], "Lugs must stand out further than the ring width")
        need(v["hole_diameter"] <= v["lug_width"] * .9 - .4, "Plier hole must fit in the lugs")
        if kind == "internal_circlip":
            need(v["diameter"] / 2 - v["lug_width"] > 1.5, "Lugs leave no opening in the middle")
    elif kind == "mgn_rail":
        need(v["hole_diameter"] < v["counterbore_diameter"] < v["width"] - .9, "Counterbore must be larger than the hole and fit in the rail width")
        need(v["counterbore_depth"] < v["height"] - .8, "Counterbore must be shallower than the rail")
        need(v["length"] >= v["hole_pitch"] * .5, "Rail must be at least half a hole pitch long")
    elif kind == "mgn_carriage":
        need(v["rail_width"] + 3 < v["width"], "Block must be wider than the rail")
        need(v["channel_depth"] < v["height"] - 1, "Rail channel must be shallower than the block")
        need(v["body_length"] < v["length"], "Steel body must be shorter than the block with its seals")
        need(v["hole_spacing"] / 2 - v["hole_diameter"] / 2 > v["rail_width"] / 2 and v["hole_spacing"] + v["hole_diameter"] < v["width"],
             "Mounting holes must sit between the rail channel and the block edges")
        need(v["hole_pitch"] + v["hole_diameter"] < v["body_length"], "Mounting holes must fit on the steel body")
    elif kind == "sk_shaft_support":
        need(v["shaft_bore"] + 4 <= v["tower_width"], "Tower must leave 2 mm of wall around the shaft")
        need(v["center_height"] + v["shaft_bore"] / 2 + 2 <= v["height"] and v["center_height"] - v["shaft_bore"] / 2 >= 1, "Shaft must sit inside the tower")
        need(v["tower_width"] < v["width"] and v["base_thickness"] < v["center_height"], "Tower must be narrower than the base, base below the shaft")
        need(v["bolt_spacing"] / 2 - v["bolt_hole"] / 2 >= v["tower_width"] / 2 and v["bolt_spacing"] / 2 + v["bolt_hole"] / 2 <= v["width"] / 2,
             "Bolt holes must sit on the base beside the tower")
    elif kind == "sc_linear_block":
        need(v["rod_bore"] <= v["bearing_diameter"] - 2, "Bearing OD must be larger than the shaft")
        need(v["center_height"] - v["bearing_diameter"] / 2 >= 1 and v["center_height"] + v["bearing_diameter"] / 2 <= v["height"] - 1, "Bearing must sit inside the block")
        need(v["bearing_diameter"] + 2 <= v["width"], "Block must be wider than the bearing")
        need(v["hole_spacing"] + v["hole_diameter"] < v["width"] and v["hole_pitch"] + v["hole_diameter"] < v["length"], "Mounting holes must fit on the top")
    elif kind in ("flanged_linear_bearing", "lead_screw_nut"):
        need(v["inner_diameter"] <= v["diameter"] - 2, "Body must leave a 1 mm wall around the bore")
        need(v["bolt_circle"] / 2 - v["bolt_hole"] / 2 >= v["diameter"] / 2 + .3 and v["bolt_circle"] / 2 + v["bolt_hole"] / 2 <= v["flange_diameter"] / 2 - .5,
             "Flange holes must sit between the body and the flange edge")
        need(v["flange_thickness"] < v["height"] - 1, "Flange must be thinner than the overall length")
    elif kind == "lead_screw":
        starts = v["lead"] / v["pitch"]
        need(abs(starts - round(starts)) < 1e-6, "Lead must be a whole number of pitches (the number of thread starts)")
        need(v["pitch"] <= v["diameter"] / 2, "Pitch is too coarse for the diameter")
    elif kind == "ball_screw_nut":
        need(v["inner_diameter"] <= v["diameter"] - 4, "Body must leave a 2 mm wall around the screw")
        need(v["diameter"] < v["flat_width"] < v["flange_diameter"], "Flange flats must lie between the body and the flange edge")
        need(v["bolt_circle"] / 2 - v["bolt_hole"] / 2 >= v["diameter"] / 2 + .3 and v["bolt_circle"] / 2 + v["bolt_hole"] / 2 <= v["flange_diameter"] / 2 - .5,
             "Flange holes must sit between the body and the flange edge")
        need(v["bolt_circle"] / 2 * .7072 + v["bolt_hole"] / 2 <= v["flat_width"] / 2 - .3, "Flange holes must clear the flats")
        need(v["flange_thickness"] < v["height"] - 2, "Flange must be thinner than the nut")
    elif kind == "screw_end_support":
        bo = v["shaft_bore"] * 1.6 + 10
        need(v["center_height"] - bo / 2 >= 1.5 and v["center_height"] + bo / 2 <= v["height"] - 1.5, "Bearing must sit inside the block")
        need(bo + 3 <= v["block_width"] < v["width"], "Block must be wider than the bearing and narrower than the base")
        need(v["shoulder_height"] < v["height"] and v["shoulder_height"] > v["bolt_hole"], "Shoulders must be lower than the block and taller than the bolt hole")
        need(v["bolt_spacing"] / 2 + v["bolt_hole"] * .83 <= v["width"] / 2 and v["bolt_spacing"] / 2 - v["bolt_hole"] / 2 >= v["block_width"] / 2,
             "Bolt holes must sit on the shoulders")
    elif kind == "d_shaft":
        need(v["flat_depth"] <= v["diameter"] * .3, "Flat must be no deeper than 30 % of the diameter")
    elif kind == "keyed_shaft":
        need(v["key_width"] <= v["diameter"] * .5 and v["key_depth"] <= v["diameter"] * .25, "Keyway is too large for the shaft (DIN 6885 sizes)")
        need(v["keyway_length"] <= v["height"], "Keyway must be shorter than the shaft")
    elif kind == "hex_shaft":
        need(v["corner_diameter"] == 0 or v["across_flats"] < v["corner_diameter"] < v["across_flats"] * 1.1547, "Turned corners must lie between the flats and the sharp corners")
        need(v["bore_diameter"] <= v["across_flats"] - 2, "Bore must leave a 1 mm wall")
    elif kind == "jaw_coupler":
        whole("jaws")
        need(max(v["bore_diameter"], v["inner_diameter"]) <= v["diameter"] * .6, "Bores must leave wall in the hubs (at most 60 % of the outer diameter)")
        need(v["height"] >= v["diameter"] * .6, "Coupling is too short for its diameter")
    elif kind == "oldham_coupler":
        need(max(v["bore_diameter"], v["inner_diameter"]) <= v["diameter"] * .6 - 2, "Bores must leave wall around the tenons")
    elif kind == "universal_joint":
        need(max(v["bore_diameter"], v["inner_diameter"]) <= v["diameter"] * .6, "Bores must leave wall in the yokes")
        need(v["height"] >= v["diameter"] * 1.6, "Joint must be at least 1.6 × its diameter long")
    elif kind == "pillow_block_bearing":
        R = v["height"] - v["center_height"]
        need(v["shaft_bore"] + 3 <= v["bearing_diameter"] <= 2 * R - 2, "Bearing must fit round the shaft and inside the housing")
        need(v["center_height"] >= R and v["center_height"] > v["base_thickness"], "Housing must sit on the base (centre height at least half the overall height)")
        need(v["bolt_spacing"] / 2 - v["bolt_hole"] * .7 >= R * 1.1 and v["bolt_spacing"] / 2 + v["bolt_hole"] * .7 <= v["width"] / 2,
             "Bolt slots must sit on the base beside the housing")
    elif kind == "flange_bearing":
        need(v["bolt_hole"] <= v["width"] - v["bolt_spacing"] - 2, "Bolt holes must fit in the flange ends")
        need(v["inner_diameter"] + 3 <= v["bearing_diameter"] <= v["depth"] - 2, "Bearing must fit round the shaft and inside the flange")
        need(v["bolt_spacing"] / 2 - v["bolt_hole"] / 2 >= v["bearing_diameter"] / 2 + 1, "Bolt holes must clear the bearing housing")
        need(v["flange_thickness"] < v["height"], "Flange must be thinner than the overall height")
    elif kind == "htd_pulley":
        whole("teeth")
        need(v["pitch"] in (3, 5, 8, 14), "HTD pitch must be 3, 5, 8 or 14 mm")
        od = v["teeth"] * v["pitch"] / 3.14159 - 2 * .6
        need(v["bore_diameter"] <= od - .84 * v["pitch"] - 3, "Bore must leave 1.5 mm of wall under the teeth")
        need(v["hub_height"] == 0 or v["bore_diameter"] + 3 <= v["hub_diameter"], "Hub must leave 1.5 mm of wall around the bore")
    elif kind == "v_belt_pulley":
        whole("grooves")
        need(v["bore_diameter"] <= v["pitch_diameter"] - 2.05 * v["groove_width"] - 6, "Bore must leave 3 mm of metal under the grooves")
    elif kind == "gt2_idler":
        whole("teeth")
        need(v["inner_diameter"] + 1 <= v["teeth"] * 2 / 3.14159 - .508 - 3, "Bore is too large for this tooth count")
    elif kind == "smooth_idler":
        need(v["running_diameter"] < v["flange_diameter"], "Flanges must be larger than the running diameter")
        need(v["inner_diameter"] <= v["running_diameter"] - 3, "Bore must leave a 1.5 mm wall")
    elif kind == "timing_belt_loop":
        whole("teeth", "pulley_teeth")
        d = v["pulley_teeth"] * v["pitch"] / 3.14159
        need((v["teeth"] * v["pitch"] - 3.14159 * d) / 2 >= d * .6 + v["thickness"], "Belt is too short to wrap two pulleys of that size")
        need(v["thickness"] < d * .5, "Belt is too thick for the pulley")
    elif kind == "belt_tensioner":
        w = max(v["pivot_hole"] * 2.2, max(3, v["idler_diameter"] * .25) * 2.4)
        need(v["length"] >= (v["idler_diameter"] + 3) / 2 + w / 2 + 1, "Arm is too short: the idler would hit the pivot")
    elif kind in ("compression_spring", "conical_spring"):
        whole("coils")
        need(v["height"] / v["coils"] >= v["wire_diameter"] * 1.15, "Coils would touch: lengthen the spring or use fewer coils")
        small = v["small_diameter"] if kind == "conical_spring" else v["diameter"]
        need(small >= v["wire_diameter"] * 3, "Spring diameter must be at least 3 × the wire diameter")
        if kind == "conical_spring":
            need(v["small_diameter"] < v["diameter"], "Small end must be smaller than the large end")
    elif kind in ("extension_spring", "torsion_spring"):
        whole("coils")
        need(v["diameter"] >= v["wire_diameter"] * 3, "Spring diameter must be at least 3 × the wire diameter")
        if kind == "torsion_spring":
            need(v["leg_length"] >= v["wire_diameter"] * 2, "Legs must be at least two wire diameters long")
    elif kind == "disc_spring":
        need(v["inner_diameter"] <= v["diameter"] * .75, "Inner diameter must be at most 75 % of the outer")
        need(v["thickness"] * 1.05 <= v["height"] <= v["thickness"] * 2.5, "Free height must be between 1.05 and 2.5 × the thickness")
        need((v["diameter"] - v["inner_diameter"]) / 2 > v["thickness"] * 2, "Disc is too thick for its width")
    elif kind == "gas_spring":
        need(v["rod_diameter"] <= v["diameter"] - 4, "Rod must be thinner than the body")
        need(v["height"] >= 2 * v["stroke"] + 1.6 * v["diameter"] + v["stroke"] * .05 + 15,
             "Extended length must be at least about twice the stroke plus the end fittings")
    elif kind == "eccentric_cam":
        need(v["eccentricity"] + v["shaft_hole"] / 2 + 1.5 <= v["cam_diameter"] / 2, "Shaft hole must sit inside the cam disc")
        need(v["hub_height"] == 0 or v["hub_diameter"] == 0 or v["hub_diameter"] >= v["shaft_hole"] + 3, "Hub must leave 1.5 mm of wall around the shaft")
    elif kind == "cam_follower":
        need(v["roller_diameter"] >= v["thread_diameter"] * 1.4 + 2.5, "Roller must be larger than the stud")
        need(v["height"] >= v["roller_width"] + v["thread_diameter"], "Stud is too short")
    elif kind in ("geneva_wheel", "geneva_driver"):
        whole("slots")
        n, C, pd = round(v["slots"]), v["centre_distance"], v["pin_diameter"]
        a, b = C * sin(pi / n), C * cos(pi / n)
        need(a - pd * .75 >= pd, "Pin is too large for this centre distance")
        if kind == "geneva_wheel":
            need(C - a - pd / 2 - .3 >= v["bore_diameter"] / 2 + 1.5, "Bore must clear the slot ends")
        else:
            need(v["bore_diameter"] / 2 + 1.5 <= C - b - .5, "Bore must fit inside the locking crescent")
    elif kind == "ratchet_wheel":
        whole("teeth")
        r = v["tip_diameter"] / 2 - v["tooth_depth"]
        need(v["tooth_depth"] <= v["tip_diameter"] * .2, "Teeth are too deep for the wheel")
        need(v["bore_diameter"] / 2 + 1.5 <= r, "Bore must leave wall under the teeth")
    elif kind == "ratchet_pawl":
        need(v["pivot_hole"] <= v["width"] * 1.5 - 2, "Pivot hole must leave a 1 mm wall in the eye")
        need(v["length"] >= v["width"] * 1.5, "Pawl is too short for its width")
    elif kind == "link_bar":
        whole("holes")
        need(v["hole_diameter"] <= v["width"] - 2, "Holes must leave a 1 mm wall")
        need(v["length"] / (v["holes"] - 1) >= v["hole_diameter"] + 1, "Holes are too close together")
    elif kind == "toggle_clamp":
        need(v["spindle_thread"] * 2.6 <= v["width"] * 1.2 and v["length"] >= v["width"] * 1.8, "Clamp proportions are out of range")
        need(v["height"] >= v["spindle_thread"] * 4, "Clamp is too low for its spindle")
    elif kind == "tslot_extrusion":
        for name in ("width", "depth"):
            cells = v[name] / v["unit"]
            need(abs(cells - round(cells)) < 1e-6 and 1 <= round(cells) <= 4, "Width and depth must be 1–4 profile modules")
        need(v["slot_width"] <= v["unit"] * .5, "Slot must be at most half the module")
        need(v["core_bore"] <= v["unit"] * .35, "Core bore is too large for the module")
    elif kind == "vslot_extrusion":
        for name in ("width", "depth"):
            need(abs(v[name] / 20 - round(v[name] / 20)) < 1e-6, "V-slot width and depth must be multiples of 20 mm")
    elif kind == "square_tube":
        need(v["wall"] * 2 <= min(v["width"], v["depth"]) - 1, "Walls leave no hollow")
    elif kind in ("angle_profile", "t_bar"):
        need(v["thickness"] <= min(v["width"], v["depth"]) - 1, "Thickness must be less than the legs")
    elif kind == "channel_profile":
        need(v["thickness"] * 2 <= v["width"] - 1 and v["thickness"] <= v["depth"] - 1, "Walls leave no channel")
    elif kind in ("t_joining_plate", "gusset_plate"):
        whole("arm_holes")
        need(v["hole_diameter"] <= v["unit"] * .6, "Holes must fit the plate width")
    elif kind == "flat_joining_plate":
        whole("holes")
        need(v["hole_diameter"] <= v["unit"] * .6, "Holes must fit the plate width")
    elif kind == "nema_l_mount":
        need(v["pilot_diameter"] <= v["width"] - 4, "Pilot hole must fit on the plate")
        need(v["mount_spacing"] * .7071 - v["mount_hole_diameter"] / 2 >= v["pilot_diameter"] / 2 + .5, "Screw holes must clear the pilot hole")
        need(v["mount_spacing"] / 2 + v["mount_hole_diameter"] / 2 <= v["width"] / 2 - .5, "Screw holes must fit on the plate")
        need(v["slot_hole"] <= v["width"] * .3 and v["length"] >= v["thickness"] * 4, "Base is too small for its slots")
    elif kind == "inside_corner_bracket":
        need(v["thickness"] * 1.6 <= v["length"] and v["hole_diameter"] <= min(v["width"], v["length"] - v["thickness"]) - 1.5, "Holes must fit in the legs")
    elif kind == "extrusion_end_cap":
        need(v["diameter"] <= v["width"] * .45 and v["slot_width"] <= v["width"] * .55, "Plug and tabs must fit the profile")
    elif kind == "butt_hinge":
        whole("knuckles")
        need(v["thickness"] <= v["knuckle_diameter"] / 2 + .2, "Leaves must be thinner than the knuckle radius")
        need(v["width"] / 2 >= v["knuckle_diameter"] + v["hole_diameter"] + 1.5, "Leaves are too narrow for the screw holes")
        need(v["length"] / v["knuckles"] >= 2, "Knuckles are too short")
    elif kind == "piano_hinge":
        kd = v["thickness"] * 2.4 + 1.2
        need(v["width"] / 2 >= kd + v["hole_diameter"] + 1, "Leaves are too narrow for the knuckle and screw holes")
        need(v["knuckle_length"] >= kd * .5 and v["length"] >= 2 * v["knuckle_length"], "Need at least two knuckles of reasonable length")
    elif kind == "draw_latch":
        need(v["length"] >= v["width"] * 1.2 and v["hole_diameter"] <= v["width"] * .3, "Latch proportions are out of range")
    elif kind == "pull_handle":
        need(v["hole_spacing"] >= v["bar_diameter"] * 2 and v["height"] >= v["bar_diameter"] * 1.5, "Handle too small for its bar")
        need(v["screw_size"] * .85 <= v["bar_diameter"] - 2, "Tapped hole must fit in the posts")
    elif kind == "knurled_knob":
        need(v["knob_diameter"] >= v["bore_diameter"] + 4, "Knob must be at least 4 mm larger than its thread")
        need(v["collar_diameter"] == 0 or (v["bore_diameter"] + 2 <= v["collar_diameter"] <= v["knob_diameter"] and v["collar_height"] < v["height"] - 1),
             "Collar must lie between the thread and the knurl and be lower than the knob")
    elif kind == "star_knob":
        whole("lobes")
        need(v["knob_diameter"] >= v["bore_diameter"] * 3, "Knob must be at least 3 × its thread size")
    elif kind == "rubber_foot":
        need(v["bore_diameter"] == 0 or v["bore_diameter"] * 2.3 <= min(v["mount_diameter"], v["floor_diameter"]), "Screw hole and washer must fit in the foot")
    elif kind == "cable_chain_link":
        need(v["length"] >= v["inner_height"] * .9 + 2 * v["wall"], "Link pitch is too short for its height")
    elif kind == "disc_magnet":
        need(v["bore_diameter"] <= v["diameter"] - 2, "Hole must leave a 1 mm ring")
        need(v["countersink_diameter"] == 0 or v["bore_diameter"] < v["countersink_diameter"] <= v["diameter"] - 1, "Countersink must lie between the hole and the rim")
    elif kind == "air_cylinder":
        need(v["shaft_diameter"] <= v["piston_diameter"] - 2, "Rod must be thinner than the bore")
    elif kind == "push_in_fitting":
        need(v["inner_diameter"] <= v["body_diameter"] - 2 and v["thread_diameter"] < v["across_flats"], "Tube socket must fit the body and the thread fit the hex")
        need(v["thread_length"] + v["across_flats"] * .35 + 4 <= v["height"] - 3, "Fitting is too short for its thread and hex")
    elif kind == "push_in_elbow":
        need(v["tube_od"] <= v["body_diameter"] - 2 and v["port_thread"] < v["across_flats"], "Tube socket must fit the body and the thread fit the hex")
        need(v["arm_length"] >= v["body_diameter"] * .9, "Arm is too short for the body")
    elif kind == "solenoid_valve":
        whole("coils")
        need(v["port_diameter"] * .85 <= min(v["depth"] - 3, v["width"] * .25), "Ports are too large for the valve body")
    elif kind == "silencer":
        need(v["thread_diameter"] < v["across_flats"] and v["thread_length"] + v["across_flats"] * .3 + v["body_diameter"] * .25 + 2 <= v["height"], "Silencer is too short for its thread and hex")
    elif kind == "pressure_regulator":
        need(v["height"] >= v["width"] * 1.9 and v["port_diameter"] <= v["width"] * .5 and v["gauge_diameter"] <= v["width"] * 1.4, "Regulator proportions are out of range")
    elif kind == "robot_wheel":
        whole("spokes")
        need(v["rim_diameter"] <= v["diameter"] - 4, "Tyre must be at least 2 mm thick")
        need(v["bore_diameter"] + 2 <= v["hub_diameter"] <= v["rim_diameter"] - 6, "Need bore < hub < rim")
    elif kind == "omni_wheel":
        whole("rollers")
        need(v["bore_diameter"] <= v["diameter"] * .3, "Bore is too large for the hub")
    elif kind == "mecanum_wheel":
        whole("rollers", "handedness")
        need(v["bore_diameter"] <= v["diameter"] * .35 and v["diameter"] * .25 <= v["height"] <= v["diameter"] * .7, "Bore or width out of proportion to the diameter")
    elif kind in ("swivel_caster", "rigid_caster"):
        t = max(2, v["diameter"] * .04)
        race = t * 1.6 if kind == "swivel_caster" else 0
        need(v["height"] - 2 * t - race >= v["diameter"] + 2, "Overall height must clear the wheel under the fork")
        need(v["hole_spacing"] + max(3.5, t * 1.4) + 2 <= v["plate_size"], "Plate holes must fit on the plate")
        need(v["wheel_width"] <= v["diameter"] * .8, "Wheel is too wide for its diameter")
    elif kind == "track_sprocket":
        whole("teeth", "idler")
        pd = v["pitch"] / sin(pi / v["teeth"])
        need(v["bore_diameter"] + 2 <= v["hub_diameter"] <= pd * .62, "Need bore < hub < sprocket core")
