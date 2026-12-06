"""Gears of every common type and prebuilt gearboxes, as exact parametric CAD (mm, Z up).

Each gear carries the specs that decide what it meshes with as parameters: ``module``
(pitch diameter per tooth, mm; 25.4 / DP for inch diametral-pitch gears), ``teeth``,
``pressure_angle`` and, for helical teeth, a signed ``helix_angle`` (+ right hand). Worms
add ``starts`` and their pitch diameter; worm wheels and bevels record the mate they are
cut for. ``gearing.py`` holds the mesh rules and the ratio maths; every part's notes state
its specs and ratio. Teeth are true involutes (any tooth count); bevel, spiral-bevel and
worm-wheel teeth are close approximations (straight-sided cone loft, untrimmed throat).
Gear axes are vertical, faces on z = 0; ``height`` is the face width, ``bore_diameter`` the
shaft bore (the mate contract), gearbox output shafts stick up (``shaft_*``).
"""
from math import pi, sqrt

from .library_parts import BLACK, BRASS, STEEL, ALUMINIUM, WHITE

MIN = "align=(Align.CENTER, Align.CENTER, Align.MIN)"

HELPERS = '''
def cyl(d, h, z=0):
    return Pos(0, 0, z) * Cylinder(d / 2, h, align=(Align.CENTER, Align.CENTER, Align.MIN))
def paint(shape, rgb, label=''):
    shape.color = Color(*rgb)
    shape.label = label
    return shape
def involute_face(m, z, pa, add=1.0, ded=1.25, phase=0.0, steps=5):
    """Involute gear outline, a tooth centred on +X at phase 0 (degrees). add / ded are
    in modules. Works for any tooth count (flanks start at the base or the root circle)."""
    z = int(round(z)); r = m * z / 2; phi = radians(pa); rb = r * cos(phi)
    ra = r + add * m; rf = max(r - ded * m, m * .3); start = max(rf, rb)
    def half(rho):
        a = acos(min(1.0, rb / rho))
        return pi / (2 * z) + tan(phi) - phi - (tan(a) - a)
    if half(ra) < .002:
        raise ValueError("Teeth come to a point: use more teeth or a smaller addendum")
    pts = []
    def put(rho, ang):
        v = (rho * cos(ang), rho * sin(ang))
        if not pts or (v[0] - pts[-1][0]) ** 2 + (v[1] - pts[-1][1]) ** 2 > 1e-10:
            pts.append(v)
    for k in range(z):
        c = radians(phase) + 2 * pi * k / z
        put(rf, c - pi / z)
        if rf < rb:
            put(rf, c - half(rb))
        for s in range(steps + 1):
            rho = start + (ra - start) * s / steps
            put(rho, c - half(rho))
        for s in range(steps, -1, -1):
            rho = start + (ra - start) * s / steps
            put(rho, c + half(rho))
        if rf < rb:
            put(rf, c + half(rb))
    return make_face(Polyline(*pts, close=True)).faces()[0]
def helical_face(m, z, pa, helix, add=1.0, ded=1.25, phase=0.0):
    """Transverse section of a helical gear with normal module m and normal pressure angle pa."""
    b = radians(helix); mt = m / cos(b); pat = degrees(atan(tan(radians(pa)) / cos(b)))
    return involute_face(mt, z, pat, add * cos(b), ded * cos(b), phase), mt
def twist_of(m, z, helix, h):
    """Rotation of the tooth over face width h (degrees, + = right hand)."""
    mt = m / cos(radians(helix))
    return degrees(h * tan(radians(helix)) / (mt * z / 2))
def gear_body(m, z, pa, h, helix=0.0, z0=0.0, phase=0.0, add=1.0, ded=1.25):
    if abs(helix) < .05:
        return Pos(0, 0, z0) * extrude(involute_face(m, z, pa, add, ded, phase), amount=h)
    face, mt = helical_face(m, z, pa, helix, add, ded, phase)
    return Pos(0, 0, z0) * Solid.extrude_linear_with_rotation(face, Vector(0, 0, 0), Vector(0, 0, h), twist_of(m, z, helix, h))
def bored(shape, bore, h):
    return shape - cyl(bore, h + 2, -1) if bore > 0 else shape
def with_hub(shape, p, top):
    if p.get('hub_height', 0) > 0:
        shape = shape + cyl(p['hub_diameter'], p['hub_height'], top)
    return shape
'''

GEAR_STEEL = (.62, .64, .67)
DARK_STEEL = (.36, .37, .40)
BRONZE = (.72, .47, .22)
ACETAL = (.94, .93, .88)
NYLON = (.90, .88, .80)
ANODISED_BLACK = (.12, .12, .13)
ANODISED_BLUE = (.16, .32, .62)
ORANGE = (.95, .45, .10)


def gear_params(module=1.0, teeth=20, height=8.0, bore=5.0, hub=True, helix=None):
    params = [("module", "Module", module, .3, 10, "mm"), ("teeth", "Teeth", teeth, 6, 300, "count"),
              ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"), ("height", "Face width", height, 1, 150, "mm"),
              ("bore_diameter", "Bore", bore, .5, 200, "mm")]
    if helix is not None:
        params.append(("helix_angle", "Helix angle (+ right hand, − left)", helix, -45, 45, "deg"))
    if hub:
        params += [("hub_diameter", "Hub diameter", 12, 2, 250, "mm"), ("hub_height", "Hub length (0 = none)", 0, 0, 80, "mm")]
    return params


def spur_sizes(modules_teeth, prefix=""):
    """Standard catalogue gears: face width ~8 m (min 3 mm), bore to suit."""
    sizes = []
    for m, label_m, teeth in modules_teeth:
        for z in teeth:
            face = max(3.0, round(8 * m, 1))
            pitch = m * z
            bore = 2 if pitch < 10 else 3 if pitch < 16 else 4 if pitch < 22 else 5 if pitch < 30 else 6 if pitch < 45 else 8 if pitch < 70 else 10 if pitch < 100 else 12
            hub = round(min(max(bore * 2.2, pitch * .45), pitch - 2.5 * m - 1), 1)
            sizes.append((f"{prefix}{label_m} · {z}T (Ø{pitch:.1f} pitch)",
                          dict(module=m, teeth=z, height=face, bore_diameter=bore, hub_diameter=max(hub, bore + 2), hub_height=round(face * .8, 1))))
    return sizes


METRIC = [(.5, "m 0.5", [12, 20, 30, 40, 60]), (1, "m 1", [10, 12, 15, 20, 25, 30, 40, 50, 60, 80, 100]),
          (1.5, "m 1.5", [15, 20, 30, 40, 60]), (2, "m 2", [12, 15, 20, 30, 40, 50, 60]), (3, "m 3", [15, 20, 30, 40])]
INCH = [(25.4 / 48, "48 DP", [20, 30, 40, 60]), (25.4 / 32, "32 DP", [16, 24, 32, 48]), (25.4 / 24, "24 DP", [12, 24, 36, 48])]

SPUR_BUILD = """m=p['module']; z=p['teeth']; h=p['height']
g=gear_body(m,z,p['pressure_angle'],h)
g=with_hub(g,p,h)
return bored(g,p['bore_diameter'],h+p['hub_height'])"""

HELICAL_BUILD = """m=p['module']; z=p['teeth']; h=p['height']
g=gear_body(m,z,p['pressure_angle'],h,p['helix_angle'])
g=with_hub(g,p,h)
return bored(g,p['bore_diameter'],h+p['hub_height'])"""

BEVEL_BUILD = """m=p['module']; z=p['teeth']; mate={mate}; b=p['height']; hub=p['hub_height']
delta=atan2(z,mate); r=m*z/2; R=r/sin(delta); k=(R-b)/R
face=involute_face(m,z,p['pressure_angle'])
dz=b*cos(delta)
twist={twist}
big=Pos(0,0,hub)*face
small=Pos(0,0,hub+dz)*Rot(0,0,twist)*scale(face,by=k)
if abs(twist)<.01:
    teeth=loft([big,small],ruled=True)
else:
    mid=Pos(0,0,hub+dz/2)*Rot(0,0,twist*.42)*scale(face,by=(1+k)/2)
    teeth=loft([big,mid,small])
g=teeth+cyl(p['hub_diameter'],hub) if hub>0 else teeth
return bored(g,p['bore_diameter'],hub+dz)"""


def bevel_params(teeth, mate, module=1.5, height=6.0, bore=6.0, spiral=False, miter=False):
    params = [("module", "Module (large end)", module, .3, 10, "mm"), ("teeth", "Teeth", teeth, 8, 200, "count"),
              ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg")]
    if not miter:
        params.append(("mate_teeth", "Teeth on the mating bevel", mate, 8, 200, "count"))
    params += [("height", "Face width", height, 1, 80, "mm"), ("bore_diameter", "Bore", bore, .5, 150, "mm"),
               ("hub_diameter", "Hub diameter", 14, 2, 200, "mm"), ("hub_height", "Hub length (0 = none)", 5, 0, 60, "mm")]
    if spiral:
        params.append(("spiral_angle", "Spiral angle", 35, 0, 45, "deg"))
    return params


CATALOG = {
    # ----------------------------------------------------------- spur & helical
    "gear_spur": dict(title="Spur gear", category="Spur & helical gears", color=GEAR_STEEL, metallic=.35, density=7850,
        summary="Straight-tooth involute gear (module 1, 20 T, 20° by default); metric module and inch DP sizes",
        params=gear_params(), build=SPUR_BUILD, sizes=spur_sizes(METRIC) + spur_sizes(INCH),
        mates="Meshes with any spur gear, pinion or rack of the same module and pressure angle (parallel shafts); centre distance = m·(z1+z2)/2"),
    "gear_pinion": dict(title="Motor pinion (brass)", category="Spur & helical gears", color=BRASS, metallic=.4, density=8500,
        summary="Small brass spur pinion with a set-screw hub for a motor shaft (module 0.5, 10 T, 2 mm bore by default)",
        params=[("module", "Module", .5, .3, 3, "mm"), ("teeth", "Teeth", 10, 6, 30, "count"), ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"),
                ("height", "Face width", 4, 1, 30, "mm"), ("bore_diameter", "Bore (motor shaft)", 2, .5, 12, "mm"),
                ("hub_diameter", "Hub diameter", 5, 2, 30, "mm"), ("hub_height", "Hub length (0 = none)", 3, 0, 20, "mm")],
        build="""m=p['module']; z=p['teeth']; h=p['height']
g=gear_body(m,z,p['pressure_angle'],h)
g=with_hub(g,p,h)
if p['hub_height']>1.5:
    g=g-Pos(0,0,h+p['hub_height']/2)*Rot(0,90,0)*Cylinder(min(p['hub_height'],p['hub_diameter'])*.28,p['hub_diameter'])
return bored(g,p['bore_diameter'],h+p['hub_height'])""",
        sizes=[(f"m {m:g} · {z}T on {b} mm shaft", dict(module=m, teeth=z, height=max(3, 6 * m), bore_diameter=b, hub_diameter=round(max(b * 2.4, b + 2.5), 1), hub_height=round(max(2.5, b * 1.4), 1)))
               for m, z, b in [(.3, 10, 1), (.4, 10, 1.5), (.5, 10, 2), (.5, 12, 3), (.5, 15, 3), (.8, 12, 3.17), (1, 10, 3.17), (1, 12, 5), (1, 14, 6), (1.5, 12, 8)]],
        mates="Press or set-screw onto a motor shaft of the bore size; drives any spur gear of its module"),
    "gear_helical": dict(title="Helical gear", category="Spur & helical gears", color=DARK_STEEL, metallic=.35, density=7850,
        summary="Involute helical gear, quieter than spur (normal module 1, 20 T, 20° right hand by default)",
        params=gear_params(helix=20), build=HELICAL_BUILD,
        sizes=[(f"m {m:g} · {z}T · {abs(b)}° {'RH' if b > 0 else 'LH'}", dict(module=m, teeth=z, helix_angle=b, height=max(4, 10 * m), bore_diameter=5 if m * z < 40 else 8,
                                                                              hub_diameter=12 if m * z < 40 else 18, hub_height=0))
               for m in (1, 1.5, 2) for z in (15, 20, 30, 40) for b in (20, -20)] + [("m 1 · 20T · 45° RH (crossed axes)", dict(module=1, teeth=20, helix_angle=45, height=10, bore_diameter=5, hub_height=0))],
        mates="Parallel shafts: same normal module and pressure angle, equal helix angle, opposite hand. Two 45° gears of the SAME hand mesh at 90° (crossed helical)"),
    "gear_herringbone": dict(title="Herringbone (double helical) gear", category="Spur & helical gears", color=BRONZE, metallic=.35, density=8800,
        summary="Two opposite helices with no axial thrust (module 1.5, 24 T, 30° by default); self-centring and good for 3D printing",
        params=gear_params(module=1.5, teeth=24, height=14, bore=8, helix=30),
        build="""m=p['module']; z=p['teeth']; h=p['height']; b=p['helix_angle']
face,mt=helical_face(m,z,p['pressure_angle'],b)
t=twist_of(m,z,b,h/2)
g=loft([face,Pos(0,0,h/2)*Rot(0,0,t)*face,Pos(0,0,h)*face],ruled=True)
g=with_hub(g,p,h)
return bored(g,p['bore_diameter'],h+p['hub_height'])""",
        sizes=[(f"m {m:g} · {z}T · {b}°", dict(module=m, teeth=z, helix_angle=b, height=round(12 * m, 1), bore_diameter=6 if m * z < 40 else 10, hub_height=0))
               for m, z, b in [(1, 20, 30), (1, 40, 30), (1.5, 16, 30), (1.5, 24, 30), (1.5, 48, 30), (2, 20, 25), (2, 40, 25), (3, 30, 25)]],
        mates="Meshes with a herringbone of the same module and helix angle (the chevrons point opposite ways when meshed); parallel shafts"),
    "gear_cluster": dict(title="Cluster (compound) gear", category="Spur & helical gears", color=NYLON, metallic=0, density=1140,
        summary="Large and small spur gears on one hub for compound reductions (module 1, 40 T + 12 T by default, nylon)",
        params=[("module", "Module", 1, .3, 6, "mm"), ("teeth", "Large gear teeth", 40, 12, 200, "count"), ("small_teeth", "Small gear teeth", 12, 6, 100, "count"),
                ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"), ("height", "Large face width", 5, 1, 60, "mm"),
                ("small_height", "Small face width", 8, 1, 60, "mm"), ("bore_diameter", "Bore", 3, .5, 60, "mm")],
        build="""m=p['module']; h=p['height']; hs=p['small_height']
g=gear_body(m,p['teeth'],p['pressure_angle'],h)+gear_body(m,p['small_teeth'],p['pressure_angle'],hs,0,h)
return bored(g,p['bore_diameter'],h+hs)""",
        sizes=[(f"m {m:g} · {a}T + {b}T ({a/b:.3g} : 1 per stage)", dict(module=m, teeth=a, small_teeth=b, height=max(3, 5 * m), small_height=max(4, 7 * m), bore_diameter=2 if m < 1 else 4))
               for m, a, b in [(.5, 40, 10), (.5, 60, 12), (1, 30, 10), (1, 40, 12), (1, 48, 16), (1, 60, 15), (1.5, 45, 15)]],
        mates="Each gear meshes with gears of the same module; the two gears turn together, so a train's ratio multiplies by large ÷ small at this shaft"),
    # ----------------------------------------------------------- bevel & worm
    "gear_bevel": dict(title="Straight bevel gear", category="Bevel & worm gears", color=BRASS, metallic=.4, density=8500,
        summary="Bevel gear for shafts at 90°, cut for its mate (module 1.5, 20 T for a 40 T mate by default)",
        params=bevel_params(20, 40), build=BEVEL_BUILD.format(mate="p['mate_teeth']", twist="0"),
        sizes=[(f"m {m:g} · {a}T for {b}T mate ({b/a:.3g} : 1)", dict(module=m, teeth=a, mate_teeth=b, height=round(min(8 * m, m * sqrt(a * a + b * b) / 2 / 3), 1),
                                                                    bore_diameter=4 if m * a < 25 else 6, hub_diameter=round(min(m * a * .7, 30), 1), hub_height=round(4 * m, 1)))
               for m, a, b in [(1, 15, 30), (1, 30, 15), (1, 20, 40), (1, 40, 20), (1.5, 16, 32), (1.5, 32, 16), (1.5, 20, 30), (1.5, 30, 20), (2, 15, 45), (2, 45, 15)]],
        mates="Pairs only with the bevel cut for it: same module and pressure angle, its teeth = this gear's 'mate teeth' and vice versa; shafts meet at 90°"),
    "gear_miter": dict(title="Miter gear (1:1 bevel)", category="Bevel & worm gears", color=BRASS, metallic=.4, density=8500,
        summary="Equal bevel pair for a 1:1 right-angle turn (module 1.5, 20 T by default)",
        params=bevel_params(20, 20, miter=True), build=BEVEL_BUILD.format(mate="p['teeth']", twist="0"),
        sizes=[(f"m {m:g} · {z}T", dict(module=m, teeth=z, height=round(min(7 * m, m * z * .7071 / 3), 1), bore_diameter=4 if m * z < 25 else 6,
                                       hub_diameter=round(min(m * z * .7, 30), 1), hub_height=round(4 * m, 1)))
               for m, z in [(1, 16), (1, 20), (1, 25), (1.5, 20), (1.5, 25), (2, 20), (2, 30), (3, 20)]],
        mates="Meshes with an identical miter gear at 90°, 1:1"),
    "gear_spiral_bevel": dict(title="Spiral bevel gear (approx.)", category="Bevel & worm gears", color=DARK_STEEL, metallic=.4, density=7850,
        summary="Curved-tooth bevel for smoother right-angle drives (module 2, 15 T for a 30 T mate, 35° spiral); tooth shape approximated",
        params=bevel_params(15, 30, module=2, height=8, spiral=True),
        build=BEVEL_BUILD.format(mate="p['mate_teeth']", twist="degrees(b*tan(radians(p['spiral_angle']))/(r*(1+k)/2))"),
        sizes=[(f"m {m:g} · {a}T for {b}T mate", dict(module=m, teeth=a, mate_teeth=b, height=round(min(7 * m, m * sqrt(a * a + b * b) / 2 / 3), 1), spiral_angle=35,
                                                     bore_diameter=5, hub_diameter=round(min(m * a * .7, 30), 1), hub_height=round(4 * m, 1)))
               for m, a, b in [(1.5, 15, 30), (1.5, 30, 15), (2, 15, 30), (2, 30, 15), (2, 20, 20)]],
        mates="Pairs with the spiral bevel cut for it (mate teeth, same module), opposite spiral hand; 90° shafts"),
    "gear_worm": dict(title="Worm", category="Bevel & worm gears", color=GEAR_STEEL, metallic=.45, density=7850,
        summary="Screw-like worm for high reductions at 90° (module 1, single start, Ø12 pitch by default)",
        imports="from bd_warehouse.thread import Thread\n",
        params=[("module", "Axial module", 1, .3, 6, "mm"), ("starts", "Starts", 1, 1, 6, "count"), ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"),
                ("pitch_diameter", "Pitch diameter", 12, 4, 120, "mm"), ("height", "Length", 24, 4, 200, "mm"), ("bore_diameter", "Bore", 4, .5, 60, "mm")],
        build="""m=p['module']; n=int(round(p['starts'])); d=p['pitch_diameter']; L=p['height']; px=pi*m; a=radians(p['pressure_angle'])
solids=[]
for k in range(n):
    th=Thread(apex_radius=d/2+m,apex_width=px/2-2*m*tan(a),root_radius=d/2-1.25*m,root_width=px/2+2.5*m*tan(a),pitch=px*n,length=L,end_finishes=('fade','fade'))
    solids=solids+[Rot(0,0,360*k/n)*s for s in th.solids()]
worm=cyl(d-2.5*m+.1,L).fuse(*solids)
return bored(worm,p['bore_diameter'],L)""",
        sizes=[(f"m {m:g} · {n}-start · Ø{d:g}", dict(module=m, starts=n, pitch_diameter=d, height=round(max(4 * pi * m, 2.5 * d), 1), bore_diameter=round(min(d * .35, d - 2.5 * m - 3), 1)))
               for m, n, d in [(.5, 1, 6), (.5, 1, 8), (1, 1, 10), (1, 1, 12), (1, 2, 12), (1.5, 1, 16), (1.5, 2, 18), (2, 1, 20), (2, 2, 24), (2, 4, 28)]],
        mates="Drives a worm wheel of the same (axial) module cut for the same starts and pitch diameter; shafts at 90°, ratio = wheel teeth ÷ starts; single starts below ~3° lead are self-locking"),
    "gear_worm_wheel": dict(title="Worm wheel", category="Bevel & worm gears", color=BRONZE, metallic=.35, density=8800,
        summary="Bronze wheel cut for a worm (module 1, 30 T for a single-start Ø12 worm by default); throat not modelled",
        params=[("module", "Module", 1, .3, 6, "mm"), ("teeth", "Teeth", 30, 10, 200, "count"), ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"),
                ("starts", "Worm starts", 1, 1, 6, "count"), ("worm_pitch_diameter", "Worm pitch diameter", 12, 4, 120, "mm"),
                ("height", "Face width", 8, 1, 80, "mm"), ("bore_diameter", "Bore", 6, .5, 150, "mm"),
                ("hub_diameter", "Hub diameter", 14, 2, 200, "mm"), ("hub_height", "Hub length (0 = none)", 4, 0, 60, "mm")],
        build="""m=p['module']; z=p['teeth']; h=p['height']
lead=degrees(atan(p['starts']*m/p['worm_pitch_diameter']))
g=gear_body(m*cos(radians(lead)),z,p['pressure_angle'],h,lead)
g=with_hub(g,p,h)
return bored(g,p['bore_diameter'],h+p['hub_height'])""",
        sizes=[(f"m {m:g} · {z}T for {n}-start Ø{d:g} worm ({z/n:.3g} : 1)", dict(module=m, teeth=z, starts=n, worm_pitch_diameter=d, height=round(min(d * .75, 10 * m), 1),
                                                                               bore_diameter=6 if m * z < 50 else 10, hub_diameter=14 if m * z < 50 else 22, hub_height=4))
               for m, z, n, d in [(.5, 30, 1, 6), (.5, 40, 1, 8), (1, 20, 1, 12), (1, 30, 1, 12), (1, 40, 1, 12), (1, 40, 2, 12), (1.5, 30, 1, 16), (1.5, 40, 2, 18), (2, 30, 1, 20), (2, 50, 2, 24)]],
        mates="Driven by the worm it is cut for: same module, same starts and worm pitch diameter (same lead angle); ratio = teeth ÷ starts"),
    # ----------------------------------------------------------- racks & special gears
    "gear_internal": dict(title="Internal (ring) gear", category="Racks & special gears", color=DARK_STEEL, metallic=.35, density=7850,
        summary="Ring gear with teeth inside, for planetary sets and compact drives (module 1, 60 T by default)",
        params=[("module", "Module", 1, .3, 8, "mm"), ("teeth", "Teeth", 60, 20, 300, "count"), ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"),
                ("height", "Face width", 8, 1, 120, "mm"), ("diameter", "Outside diameter", 74, 10, 1000, "mm")],
        build="""m=p['module']; z=p['teeth']; h=p['height']
ring=cyl(p['diameter'],h)-extrude(involute_face(m,z,p['pressure_angle'],1.25,1.0),amount=h)
return ring""",
        sizes=[(f"m {m:g} · {z}T", dict(module=m, teeth=z, height=max(4, 8 * m), diameter=round(m * (z + 2.5) + max(8, 6 * m) * 2)))
               for m, z in [(.5, 60), (.5, 80), (1, 36), (1, 48), (1, 60), (1, 72), (1, 96), (1.5, 48), (1.5, 72), (2, 60), (2, 84)]],
        mates="Meshes inside with spur pinions of the same module having at least 10 fewer teeth; centre distance = m·(ring − pinion)/2, same direction of turn"),
    "gear_rack": dict(title="Gear rack", category="Racks & special gears", color=GEAR_STEEL, metallic=.35, density=7850,
        summary="Straight rack (module 1, 100 mm by default) turning a pinion's rotation into travel; teeth face +X, runs along Y",
        params=[("module", "Module", 1, .3, 8, "mm"), ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"), ("length", "Length", 100, 10, 2000, "mm"),
                ("height", "Face width", 10, 1, 120, "mm"), ("width", "Pitch line to back", 9, 2, 100, "mm")],
        build="""m=p['module']; a=radians(p['pressure_angle']); L=p['length']; P=pi*m; w=p['width']
n=int(L//P); y0=-(n-1)*P/2
pts=[(-w,-L/2),(-1.25*m,-L/2)]
for i in range(n):
    c=y0+i*P
    pts=pts+[(-1.25*m,c-P/4-1.25*m*tan(a)),(m,c-P/4+m*tan(a)),(m,c+P/4-m*tan(a)),(-1.25*m,c+P/4+1.25*m*tan(a))]
pts=pts+[(-1.25*m,L/2),(-w,L/2)]
clean=[]
for q in pts:
    if not clean or abs(q[0]-clean[-1][0])+abs(q[1]-clean[-1][1])>1e-6:
        clean.append(q)
return extrude(make_face(Polyline(*clean,close=True)),amount=p['height'])""",
        sizes=[(f"m {m:g} × {L} mm", dict(module=m, length=L, height=max(5, round(10 * m)), width=round(max(6, 9 * m), 1)))
               for m, L in [(.5, 50), (.5, 100), (1, 100), (1, 200), (1, 500), (1.5, 200), (1.5, 500), (2, 300), (2, 1000), (3, 500)]],
        mates="Meshes with any spur pinion of the same module and pressure angle; pinion axis sits one pitch radius from the pitch line (x = 0); travel per pinion turn = π·m·teeth"),
    "gear_sector": dict(title="Sector gear", category="Racks & special gears", color=GEAR_STEEL, metallic=.35, density=7850,
        summary="Partial gear for limited swings (steering, grippers): module 1, 40 T pitch, 90° of teeth by default",
        params=[("module", "Module", 1, .3, 6, "mm"), ("teeth", "Teeth on the full circle", 40, 12, 200, "count"), ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"),
                ("sector_angle", "Toothed arc", 90, 20, 300, "deg"), ("height", "Face width", 6, 1, 60, "mm"), ("bore_diameter", "Pivot bore", 5, .5, 60, "mm"),
                ("hub_diameter", "Pivot boss diameter", 14, 3, 100, "mm")],
        build="""m=p['module']; z=p['teeth']; h=p['height']; s=radians(p['sector_angle']); R=m*(z+3)/2
arc=[(0,0)]+[(R*cos(-s/2+s*i/24),R*sin(-s/2+s*i/24)) for i in range(25)]
wedge=extrude(make_face(Polyline(*arc,close=True)),amount=h)
g=(gear_body(m,z,p['pressure_angle'],h)&wedge)+cyl(p['hub_diameter'],h)
return bored(g,p['bore_diameter'],h)""",
        sizes=[(f"m {m:g} · {z}T circle · {a}°", dict(module=m, teeth=z, sector_angle=a, height=max(4, 6 * m), bore_diameter=5, hub_diameter=14))
               for m, z, a in [(1, 30, 90), (1, 40, 60), (1, 40, 120), (1.5, 40, 90), (2, 36, 180)]],
        mates="Meshes like a spur gear of the same module over its toothed arc; swing = arc angle, or pinion turns = arc/360 × teeth ÷ pinion teeth"),
    "gear_cycloidal_disc": dict(title="Cycloidal disc", category="Racks & special gears", color=ANODISED_BLACK, metallic=.2, density=2700,
        summary="Cycloidal-drive disc: 11 lobes in a ring of 12 pins (11 : 1), with output-pin holes and an eccentric bearing bore",
        params=[("pins", "Ring pins", 12, 6, 60, "count"), ("pin_circle_diameter", "Pin circle diameter", 60, 20, 400, "mm"),
                ("pin_diameter", "Pin diameter", 5, 1, 30, "mm"), ("eccentricity", "Eccentricity", 1.2, .3, 10, "mm"),
                ("height", "Thickness", 6, 1, 40, "mm"), ("bore_diameter", "Eccentric bearing bore", 16, 2, 150, "mm"),
                ("output_holes", "Output pin holes", 6, 0, 12, "count"), ("output_hole_diameter", "Output hole diameter", 7, 1, 40, "mm"),
                ("output_circle_diameter", "Output hole circle", 34, 6, 300, "mm")],
        build="""N=int(round(p['pins'])); R=p['pin_circle_diameter']/2; rp=p['pin_diameter']/2; e=p['eccentricity']; h=p['height']
pts=[]
count=(N-1)*24
for i in range(count):
    t=2*pi*i/count
    psi=atan2(sin((1-N)*t),R/(e*N)-cos((1-N)*t))
    pts.append((R*cos(t)-rp*cos(t+psi)-e*cos(N*t),-R*sin(t)+rp*sin(t+psi)+e*sin(N*t)))
disc=extrude(make_face(Spline(*pts,periodic=True)),amount=h)
k=int(round(p['output_holes']))
for i in range(k):
    a=2*pi*i/max(k,1)
    disc=disc-Pos(p['output_circle_diameter']/2*cos(a),p['output_circle_diameter']/2*sin(a),0)*cyl(p['output_hole_diameter'],h+2,-1)
return bored(disc,p['bore_diameter'],h)""",
        sizes=[(f"{n} pins → {n-1} : 1, Ø{d} pin circle", dict(pins=n, pin_circle_diameter=d, pin_diameter=pd, eccentricity=e, height=t, bore_diameter=b,
                                                                output_holes=6 if n > 9 else 4, output_hole_diameter=round(pd + 2 * e + 1, 1), output_circle_diameter=round(d * .55)))
               for n, d, pd, e, t, b in [(10, 40, 4, 1, 5, 10), (12, 60, 5, 1.2, 6, 16), (16, 80, 6, 1.5, 8, 22), (22, 100, 6, 1.5, 8, 26), (30, 120, 6, 1.5, 10, 32)]],
        mates="Rolls inside a ring of the stated pin count and pin circle; its eccentric bore takes a bearing on the input crank; output pins pass through the holes (pin Ø = hole Ø − 2 × eccentricity)"),
    # ----------------------------------------------------------- assemblies and gearboxes
    "gear_planetary_set": dict(title="Planetary gear set", category="Gearboxes", color=GEAR_STEEL, metallic=.3, density=7000, multi=True,
        summary="Sun, planets, ring and carrier, meshed and phased (module 1, 12 T sun, 18 T planets, 48 T ring: 5 : 1)",
        params=[("module", "Module", 1, .3, 6, "mm"), ("sun_teeth", "Sun teeth", 12, 8, 120, "count"), ("planet_teeth", "Planet teeth", 18, 8, 120, "count"),
                ("planets", "Planets", 3, 2, 6, "count"), ("pressure_angle", "Pressure angle", 20, 14.5, 25, "deg"), ("height", "Face width", 8, 2, 80, "mm"),
                ("bore_diameter", "Sun bore (input)", 5, .5, 80, "mm"), ("diameter", "Ring outside diameter", 64, 10, 800, "mm"),
                ("shaft_diameter", "Carrier output shaft", 8, 1, 80, "mm"), ("shaft_length", "Output shaft length", 15, 0, 120, "mm")],
        build="""m=p['module']; zs=int(round(p['sun_teeth'])); zp=int(round(p['planet_teeth'])); zr=zs+2*zp; n=int(round(p['planets'])); h=p['height']; pa=p['pressure_angle']
a=m*(zs+zp)/2; pin=max(1,m*zp*.14)
sun=paint(bored(gear_body(m,zs,pa,h),p['bore_diameter'],h),{steel},'sun')
parts=[sun]
for k in range(n):
    th=2*pi*k/n
    phase=degrees(th*(1+zs/zp))+180+180/zp
    planet=gear_body(m,zp,pa,h,0,0,phase)-cyl(2*pin+.6,h+2,-1)
    parts.append(paint(Pos(a*cos(th),a*sin(th),0)*planet,{brass},'planet'))
ring=cyl(p['diameter'],h)-extrude(involute_face(m,zr,pa,1.25,1.0,0 if zp%2 else 180/zr),amount=h)
parts.append(paint(ring,{black},'ring'))
plate=Pos(0,0,h+.5)*Cylinder(a+pin*1.8,max(2,m*2),{MIN})
for k in range(n):
    th=2*pi*k/n
    plate=plate+Pos(a*cos(th),a*sin(th),h*.1)*Cylinder(pin,h*.9+.5,{MIN})
plate=plate+cyl(p['shaft_diameter'],p['shaft_length'],h+.5+max(2,m*2)) if p['shaft_length']>0 else plate
parts.append(paint(plate,{alu},'carrier'))
return Compound(children=parts)""".format(steel=GEAR_STEEL, brass=BRASS, black=ANODISED_BLACK, alu=ALUMINIUM, MIN=MIN),
        sizes=[(f"m {m:g} · {s}/{q}/{s+2*q} · {n} planets ({1+(s+2*q)/s:.3g} : 1)",
                dict(module=m, sun_teeth=s, planet_teeth=q, planets=n, height=max(5, 8 * m), bore_diameter=round(min(m * s * .4, 8), 1),
                     diameter=round(m * (s + 2 * q + 2.5) + max(8, 6 * m) * 2), shaft_diameter=round(min(8, m * 6), 1), shaft_length=15))
               for m, s, q, n in [(1, 12, 18, 3), (1, 15, 15, 3), (1, 14, 12, 4), (1, 12, 24, 3), (1, 10, 26, 3), (1.5, 15, 21, 3), (1, 21, 15, 3), (2, 12, 18, 3)]],
        mates="Input on the sun bore, output from the carrier shaft with the ring held: ratio 1 + ring/sun. Needs (sun + ring) divisible by the planet count to space the planets evenly"),
    "gearbox_planetary": dict(title="Planetary gearbox", category="Gearboxes", color=ALUMINIUM, metallic=.3, density=4200, multi=True,
        summary="Inline planetary reducer with input bore underneath and output shaft on top (36 mm, 2 × 5 : 1 = 25 : 1 by default)",
        params=[("diameter", "Housing diameter", 36, 12, 200, "mm"), ("height", "Housing length", 38, 10, 300, "mm"), ("stages", "Stages", 2, 1, 4, "count"),
                ("sun_teeth", "Sun teeth per stage", 12, 8, 60, "count"), ("planet_teeth", "Planet teeth per stage", 18, 8, 80, "count"),
                ("bore_diameter", "Input bore (motor shaft)", 5, 1, 40, "mm"), ("shaft_diameter", "Output shaft", 8, 2, 50, "mm"), ("shaft_length", "Output shaft length", 20, 4, 100, "mm")],
        build="""d=p['diameter']; h=p['height']; n=int(round(p['stages']))
body=cyl(d,h)
for k in range(n):
    body=body-Pos(0,0,h*(k+1)/(n+1))*(cyl(d+1,.6,-.3)-cyl(d-1.2,.6,-.3))
body=body-cyl(p['bore_diameter'],h*.4,-1)
flange=cyl(d*.55,2,h)
shaft=cyl(p['shaft_diameter'],p['shaft_length'],h+2)
return Compound(children=[paint(body,{alu},'housing'),paint(flange,{black},'output bearing'),paint(shaft,{steel},'output shaft')])""".format(alu=ALUMINIUM, black=ANODISED_BLACK, steel=STEEL),
        sizes=[(f"{d} mm · {' × '.join(['%.3g' % (2 + 2 * q / s)] * n)} = {(2 + 2 * q / s) ** n:.4g} : 1",
                dict(diameter=d, height=round(d * .55 + n * d * .25), stages=n, sun_teeth=s, planet_teeth=q, bore_diameter=b, shaft_diameter=o, shaft_length=round(o * 2.5)))
               for d, b, o in [(22, 3, 4), (36, 5, 8), (42, 5, 8), (56, 6.35, 12), (80, 8, 16)]
               for n, s, q in [(1, 14, 12), (1, 12, 18), (2, 12, 18), (3, 12, 18)]],
        mates="Input bore takes a motor shaft of that diameter (NEMA 17 → 5 mm); output shaft fits pulleys, couplers and wheels of the same bore"),
    "gearbox_worm": dict(title="Worm gearbox (right angle)", category="Gearboxes", color=ANODISED_BLUE, metallic=.25, density=3600, multi=True,
        summary="NMRV-style right-angle worm reducer: worm input across X, output shaft up (30 : 1 by default)",
        params=[("width", "Body width", 50, 20, 300, "mm"), ("depth", "Body depth", 45, 20, 300, "mm"), ("height", "Body height", 55, 20, 300, "mm"),
                ("wheel_teeth", "Wheel teeth", 30, 10, 120, "count"), ("starts", "Worm starts", 1, 1, 6, "count"), ("module", "Module", 1.25, .5, 6, "mm"),
                ("worm_pitch_diameter", "Worm pitch diameter", 16, 6, 80, "mm"), ("input_bore", "Input bore (motor shaft, across X)", 8, 2, 40, "mm"),
                ("shaft_diameter", "Output shaft", 12, 3, 60, "mm"), ("shaft_length", "Output shaft length", 25, 5, 120, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']
box=fillet(Box(w,d,h,{MIN}).edges().filter_by(Axis.Z),min(w,d)*.12)
box=box+Pos(0,0,h*.35)*Rot(0,90,0)*Cylinder(p['input_bore']*1.4+4,w+8)
box=box-Pos(0,0,h*.35)*Rot(0,90,0)*Cylinder(p['input_bore']/2,w+10)
boss=cyl(p['shaft_diameter']*2.2,3,h)
shaft=cyl(p['shaft_diameter'],p['shaft_length'],h+3)
return Compound(children=[paint(box,{blue},'housing'),paint(boss,{alu},'output cover'),paint(shaft,{steel},'output shaft')])""".format(MIN=MIN, blue=ANODISED_BLUE, alu=ALUMINIUM, steel=STEEL),
        sizes=[(f"size {s} · {r} : 1", dict(width=w, depth=dd, height=hh, wheel_teeth=r * st, starts=st, module=mod, worm_pitch_diameter=wp,
                                             input_bore=ib, shaft_diameter=ob, shaft_length=round(ob * 2.2)))
               for s, w, dd, hh, mod, wp, ib, ob in [(30, 54, 44, 60, 1, 14, 9, 14), (40, 70, 60, 80, 1.5, 18, 11, 18), (50, 80, 70, 100, 2, 22, 14, 25)]
               for r, st in [(10, 2), (20, 2), (30, 1), (50, 1)]],
        mates="Motor shaft into the input bore across X (Fixed mate the motor flange); output shaft up fits wheels, sprockets and couplers; single-start ratios above ~30 : 1 are self-locking"),
    "gearbox_spur": dict(title="Inline spur gearbox", category="Gearboxes", color=ANODISED_BLACK, metallic=.2, density=3200, multi=True,
        summary="Reverted compound spur reducer, input underneath and output on top on one axis (2 stages of 3 : 1 = 9 : 1 by default)",
        params=[("width", "Body width", 40, 15, 300, "mm"), ("depth", "Body depth", 40, 15, 300, "mm"), ("height", "Body height", 30, 10, 300, "mm"),
                ("stages", "Stages", 2, 1, 5, "count"), ("pinion_teeth", "Pinion teeth", 12, 8, 60, "count"), ("gear_teeth", "Gear teeth", 36, 12, 200, "count"),
                ("bore_diameter", "Input bore", 5, 1, 40, "mm"), ("shaft_diameter", "Output shaft", 6, 2, 50, "mm"), ("shaft_length", "Output shaft length", 16, 4, 100, "mm")],
        build="""w=p['width']; d=p['depth']; h=p['height']
box=fillet(Box(w,d,h,{MIN}).edges().filter_by(Axis.Z),min(w,d)*.1)-cyl(p['bore_diameter'],h*.3,-1)
lid=Pos(0,0,h)*Box(w*.92,d*.92,1.5,{MIN})
shaft=cyl(p['shaft_diameter'],p['shaft_length'],h+1.5)
return Compound(children=[paint(box,{black},'housing'),paint(lid,{alu},'cover'),paint(shaft,{steel},'output shaft')])""".format(MIN=MIN, black=ANODISED_BLACK, alu=ALUMINIUM, steel=STEEL),
        sizes=[(f"{w} mm · {n} × {g}:{q} = {(g / q) ** n:.4g} : 1", dict(width=w, depth=w, height=round(w * .5 + n * 6), stages=n, pinion_teeth=q, gear_teeth=g,
                                                                           bore_diameter=b, shaft_diameter=o, shaft_length=round(o * 2.5)))
               for w, b, o in [(25, 2, 4), (40, 5, 6), (60, 8, 10)] for n, q, g in [(1, 12, 36), (2, 12, 36), (3, 12, 36), (3, 10, 50)]],
        mates="Motor shaft into the bottom bore, output shaft on the same axis on top"),
    "gearbox_bevel": dict(title="Right-angle bevel gearbox", category="Gearboxes", color=ALUMINIUM, metallic=.3, density=3600, multi=True,
        summary="Cube bevel box turning the drive 90°: input shaft along X, output up (1 : 1 by default, 2 : 1 option)",
        params=[("width", "Cube size", 40, 15, 300, "mm"), ("pinion_teeth", "Input bevel teeth", 20, 8, 100, "count"), ("gear_teeth", "Output bevel teeth", 20, 8, 200, "count"),
                ("input_shaft_diameter", "Input shaft (along X)", 8, 2, 50, "mm"), ("shaft_diameter", "Output shaft", 8, 2, 50, "mm"), ("shaft_length", "Output shaft length", 20, 4, 100, "mm")],
        build="""w=p['width']
box=chamfer(Box(w,w,w,{MIN}).edges(),w*.06)
inp=Pos(w/2,0,w/2)*Rot(0,90,0)*Cylinder(p['input_shaft_diameter']/2,p['shaft_length'],align=(Align.CENTER,Align.CENTER,Align.MIN))
out=cyl(p['shaft_diameter'],p['shaft_length'],w)
return Compound(children=[paint(box,{alu},'housing'),paint(inp,{steel},'input shaft'),paint(out,{steel},'output shaft')])""".format(MIN=MIN, alu=ALUMINIUM, steel=STEEL),
        sizes=[(f"{w} mm · {g}:{q}", dict(width=w, pinion_teeth=q, gear_teeth=g, input_shaft_diameter=o, shaft_diameter=o, shaft_length=round(o * 2.5)))
               for w, o in [(30, 6), (40, 8), (60, 12), (90, 20)] for q, g in [(20, 20), (15, 30)]],
        mates="Input shaft along X takes a coupler to a motor; output shaft up; ratio = output ÷ input bevel teeth"),
    "gearbox_harmonic": dict(title="Harmonic (strain-wave) drive", category="Gearboxes", color=ANODISED_BLACK, metallic=.2, density=5200, multi=True,
        summary="Flat high-ratio, zero-backlash reducer for robot joints (size 17, 100 : 1 by default)",
        params=[("diameter", "Outside diameter", 60, 20, 300, "mm"), ("height", "Thickness", 30, 8, 150, "mm"), ("flexspline_teeth", "Flexspline teeth", 200, 60, 400, "count"),
                ("tooth_difference", "Tooth difference", 2, 2, 4, "count"), ("bore_diameter", "Wave-generator bore (input)", 8, 2, 60, "mm"),
                ("shaft_diameter", "Output flange", 30, 5, 200, "mm"), ("shaft_length", "Output flange thickness", 6, 1, 40, "mm")],
        build="""d=p['diameter']; h=p['height']
body=cyl(d,h)-cyl(p['bore_diameter'],h*.6,-1)
for k in range(8):
    a=2*pi*k/8
    body=body-Pos(d*.42*cos(a),d*.42*sin(a),h-4)*cyl(max(2,d*.05),5)
flange=cyl(p['shaft_diameter'],p['shaft_length'],h)
for k in range(6):
    a=2*pi*k/6+pi/6
    flange=flange-Pos(p['shaft_diameter']*.34*cos(a),p['shaft_diameter']*.34*sin(a),h)*cyl(max(1.5,p['shaft_diameter']*.08),p['shaft_length']+1)
return Compound(children=[paint(body,{black},'circular spline'),paint(flange,{alu},'output flange')])""".format(black=ANODISED_BLACK, alu=ALUMINIUM),
        sizes=[(f"size {s} · {r} : 1", dict(diameter=d, height=round(d * .45), flexspline_teeth=r * 2, tooth_difference=2, bore_diameter=b, shaft_diameter=round(d * .5), shaft_length=6))
               for s, d, b in [(14, 50, 6), (17, 60, 8), (20, 70, 10), (25, 85, 14), (32, 110, 19)] for r in (50, 100, 160)],
        mates="Input shaft into the wave-generator bore; bolt the output flange to the joint; ratio = flexspline teeth ÷ tooth difference"),
    "gearbox_cycloidal": dict(title="Cycloidal reducer", category="Gearboxes", color=ORANGE, metallic=.1, density=3000, multi=True,
        summary="Compact, shock-tolerant reducer for robot joints (11 : 1 by default); printable cycloidal drives use the same ratios",
        params=[("diameter", "Housing diameter", 80, 20, 400, "mm"), ("height", "Housing length", 35, 10, 200, "mm"), ("pins", "Ring pins", 12, 6, 90, "count"),
                ("bore_diameter", "Input bore", 8, 2, 60, "mm"), ("shaft_diameter", "Output flange", 40, 5, 300, "mm"), ("shaft_length", "Output flange thickness", 6, 1, 40, "mm")],
        build="""d=p['diameter']; h=p['height']
body=cyl(d,h)-cyl(p['bore_diameter'],h*.5,-1)
for k in range(int(round(p['pins']))):
    a=2*pi*k/int(round(p['pins']))
    body=body-Pos(d/2*cos(a),d/2*sin(a),h*.2)*cyl(min(4,d*.06),h*.6)
flange=cyl(p['shaft_diameter'],p['shaft_length'],h)
return Compound(children=[paint(body,{orange},'housing'),paint(flange,{black},'output flange')])""".format(orange=ORANGE, black=ANODISED_BLACK),
        sizes=[(f"Ø{d} · {n - 1} : 1", dict(diameter=d, height=round(d * .45), pins=n, bore_diameter=b, shaft_diameter=round(d * .5), shaft_length=6))
               for d, b in [(60, 5), (80, 8), (120, 12)] for n in (12, 16, 22, 30)],
        mates="Input shaft into the bore drives the eccentric; output flange turns at input ÷ (pins − 1)"),
}

# Gear and gearbox notes come from gearing.describe (specs, mesh rule, ratio).
for _kind, _spec in CATALOG.items():
    _spec["describe"] = True


def validate(kind, v):
    def whole(*names):
        for name in names:
            if name in v and v[name] != int(v[name]):
                raise ValueError(f"{name.replace('_', ' ').capitalize()} must be a whole number")
    whole("teeth", "small_teeth", "mate_teeth", "starts", "sun_teeth", "planet_teeth", "planets", "pins", "stages", "pinion_teeth", "gear_teeth",
          "wheel_teeth", "flexspline_teeth", "tooth_difference", "output_holes")
    m = v.get("module", 1)
    if kind in ("gear_spur", "gear_pinion", "gear_helical", "gear_herringbone", "gear_worm_wheel", "gear_bevel", "gear_miter", "gear_spiral_bevel", "gear_sector"):
        from math import cos, radians
        transverse = m / cos(radians(v.get("helix_angle", 0)))
        root = transverse * v["teeth"] - 2.5 * m
        if v["bore_diameter"] > root - 2 * max(.5, m):
            raise ValueError(f"Bore must leave a wall under the teeth: at most {root - 2 * max(.5, m):.1f} mm for this module and tooth count")
        if v.get("hub_height", 0) > 0 and v["hub_diameter"] < v["bore_diameter"] + 2:
            raise ValueError("Hub must be at least 2 mm larger than the bore")
    if kind == "gear_cluster":
        if v["small_teeth"] >= v["teeth"]:
            raise ValueError("The small gear needs fewer teeth than the large one")
        if v["bore_diameter"] > m * v["small_teeth"] - 2.5 * m - 2 * max(.5, m):
            raise ValueError("Bore must leave a wall under the small gear's teeth")
    if kind in ("gear_bevel", "gear_miter", "gear_spiral_bevel"):
        mate = v.get("mate_teeth", v["teeth"])
        cone = m * sqrt(v["teeth"] ** 2 + mate ** 2) / 2
        if v["height"] > cone / 2.5:
            raise ValueError(f"Face width must be at most {cone / 2.5:.1f} mm (40 % of the cone distance)")
    if kind == "gear_internal":
        if v["diameter"] < m * (v["teeth"] + 2.5) + 2 * max(1.5, m):
            raise ValueError(f"Outside diameter must be at least {m * (v['teeth'] + 2.5) + 2 * max(1.5, m):.1f} mm to leave a rim")
    if kind == "gear_rack":
        if v["width"] < 1.25 * m + 1:
            raise ValueError(f"Rack must reach at least {1.25 * m + 1:.1f} mm behind the pitch line")
        if v["length"] < 2 * pi * m:
            raise ValueError("Rack needs room for at least two teeth")
    if kind == "gear_worm":
        if v["bore_diameter"] > v["pitch_diameter"] - 2.5 * m - 2:
            raise ValueError("Bore must leave a 1 mm wall under the worm thread")
        if v["starts"] * m / v["pitch_diameter"] > .58:
            raise ValueError("Lead angle above 30°: use a larger pitch diameter or fewer starts")
    if kind == "gear_worm_wheel" and v["starts"] * m / v["worm_pitch_diameter"] > .58:
        raise ValueError("Lead angle above 30°: use a larger worm pitch diameter or fewer starts")
    if kind == "gear_sector" and v["hub_diameter"] < v["bore_diameter"] + 2:
        raise ValueError("Pivot boss must be at least 2 mm larger than the bore")
    if kind == "gear_cycloidal_disc":
        n, R, rp, e = v["pins"], v["pin_circle_diameter"] / 2, v["pin_diameter"] / 2, v["eccentricity"]
        if e * n >= R:
            raise ValueError(f"Eccentricity × pins must stay below the pin circle radius ({R:g} mm)")
        if rp >= R * pi / n:
            raise ValueError("Pins overlap: use fewer or thinner pins or a larger pin circle")
        if v["output_holes"] and v["output_circle_diameter"] / 2 + v["output_hole_diameter"] / 2 > R - rp - 2 * e - 1:
            raise ValueError("Output holes must sit inside the lobes")
        if v["bore_diameter"] / 2 > v["output_circle_diameter"] / 2 - v["output_hole_diameter"] / 2 - 1:
            raise ValueError("The bearing bore overlaps the output holes")
    if kind == "gear_planetary_set":
        zs, zp, n = v["sun_teeth"], v["planet_teeth"], v["planets"]
        zr = zs + 2 * zp
        if (zs + zr) % n:
            raise ValueError(f"(sun + ring) = {int(zs + zr)} must divide by the planet count ({int(n)}) to space the planets evenly")
        from math import sin
        if 2 * m * (zs + zp) / 2 * sin(pi / n) < m * (zp + 2) + .5:
            raise ValueError("Planets would collide: use fewer planets or a larger sun")
        if v["diameter"] < m * (zr + 2.5) + 2 * max(1.5, m):
            raise ValueError(f"Ring outside diameter must be at least {m * (zr + 2.5) + 2 * max(1.5, m):.1f} mm")
        if v["bore_diameter"] > m * zs - 2.5 * m - 2 * max(.5, m):
            raise ValueError("Sun bore must leave a wall under the sun's teeth")
    if kind in ("gearbox_planetary", "gearbox_cycloidal", "gearbox_harmonic") and v["bore_diameter"] > v["diameter"] * .6:
        raise ValueError("Input bore is too large for the housing")
    if kind == "gearbox_worm":
        if v["wheel_teeth"] / v["starts"] < 4:
            raise ValueError("A worm gearbox needs at least 4 : 1")
        if v["input_bore"] > min(v["depth"], v["height"]) * .45:
            raise ValueError("Input bore is too large for the housing")
    if kind in ("gearbox_spur", "gearbox_bevel") and v["gear_teeth"] < v["pinion_teeth"] and kind == "gearbox_spur":
        raise ValueError("Each stage's gear needs more teeth than its pinion")
    if kind == "gearbox_harmonic" and v["flexspline_teeth"] % v["tooth_difference"]:
        raise ValueError("Flexspline teeth must divide by the tooth difference")
