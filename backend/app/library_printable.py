"""Gears made to be 3D printed on a hobby FDM printer (a 0.4 mm nozzle, e.g. a Bambu Lab P1S).

Owner, 2026-12-20: "can you add a section for 3d printable gears? ... Can my P1S make gears that
could actually function? what's the minimum size?" Printed involute gears work well for light
and moderate loads when the teeth are big enough for the nozzle: a tooth at module m is about
1.57 m thick at the pitch line, so module 1 (about 24 DP) gives four 0.4 mm lines across a tooth
and is the practical minimum for strong teeth; module 0.8 (32 DP) prints but is fragile. Fewer
than about 12 teeth (20° pressure angle) undercut the roots and weaken them. These families
therefore keep module >= 1 and >= 12 teeth in their presets and build in what printing needs:

* backlash: every tooth is thinned by half the backlash on each flank (0.15 mm total by default),
  because printed teeth come out slightly fat and need running clearance;
* a printed bore: the hole is drawn ``clearance`` over the shaft (0.25 mm slip fit by default,
  about 0.1 mm for a press fit), round, D-flat (motor and 1/4 in D shafts) or hex (3/8 and 1/2 in
  hex shafts), so the gear goes onto the real shaft;
* an optional M3 set screw through the hub with a nut trap.

Print flat (axis vertical) so the teeth are built from perimeters, with 3-4 walls and 0.12-0.16
mm layers; PLA for light duty, PETG or nylon (PA, PA-CF with a hardened nozzle) for load and wear.
"""
from .library_gears import HELPERS as GEAR_HELPERS, gear_params

PLA_ORANGE = (.95, .48, .12)
PETG_BLUE = (.16, .42, .85)
PA_GREY = (.32, .33, .35)

HELPERS = GEAR_HELPERS + '''
def thin(face, backlash):
    """Each flank moved in by backlash / 2."""
    if backlash <= 0:
        return face
    out = offset(face, amount=-backlash / 2, kind=Kind.INTERSECTION)
    return out.faces()[0] if hasattr(out, "faces") else out
def printed_bore(shape, p, h):
    d = p['bore_diameter'] + p['clearance']; style = int(round(p['bore_shape']))
    if p['bore_diameter'] <= 0:
        return shape
    if style == 2:
        cut = Pos(0, 0, -1) * extrude(RegularPolygon(d / 2, 6, major_radius=False), amount=h + 2)
    else:
        cut = cyl(d, h + 2, -1)
        if style == 1:
            flat = d / 2 - p['flat_depth']
            cut = cut - Pos(flat + 50, 0, h / 2) * Box(100, 100, h + 6)
    return shape - cut
def set_screw(shape, p, h):
    hub = p['hub_height']; D = p['hub_diameter']; d = p['bore_diameter'] + p['clearance']
    if p.get('set_screw', 0) < .5 or hub < 5 or D < d + 8:
        return shape
    z = h + hub / 2; xm = (d / 2 + D / 2) / 2; top = h + hub + 1
    hole = Pos(d / 2 + (D / 2 - d / 2) / 2 - .5, 0, z) * Rot(0, 90, 0) * Cylinder(1.65, (D - d) / 2 + 1)
    trap = Pos(xm, 0, (z - 3.1 + top) / 2) * Box(2.9, 5.9, top - (z - 3.1))
    return shape - hole - trap
'''

PRINT_PARAMS = [("clearance", "Printed bore allowance", .25, 0, 1, "mm"),
                ("bore_shape", "Bore shape: 0 round · 1 D-flat · 2 hex (bore = across flats)", 1, 0, 2, "count"),
                ("flat_depth", "D-flat depth", .5, .1, 3, "mm"),
                ("backlash", "Backlash (total, at the pitch line)", .15, 0, .6, "mm"),
                ("set_screw", "M3 set screw and nut trap in the hub (1 = yes)", 1, 0, 1, "count"),
                ("nozzle", "Printer nozzle (0.4 standard, 0.2 fine: smaller teeth)", .4, .2, .8, "mm")]


def printable_params(module, teeth, height, bore, helix=None):
    params = gear_params(module=module, teeth=teeth, height=height, bore=bore, helix=helix)
    params = [("module", "Module (25.4 / DP)", module, .4, 6, "mm") if n == "module" else
              ("teeth", "Teeth", teeth, 8, 200, "count") if n == "teeth" else (n, label, d, lo, hi, u)
              for n, label, d, lo, hi, u in params]
    return params + PRINT_PARAMS


SPUR = """m=p['module']; z=p['teeth']; h=p['height']
g=extrude(thin(involute_face(m,z,p['pressure_angle']),p['backlash']),amount=h)
g=with_hub(g,p,h)
g=printed_bore(g,p,h+p['hub_height'])
return set_screw(g,p,h)"""

HERRINGBONE = """m=p['module']; z=p['teeth']; h=p['height']; b=p['helix_angle']
face,mt=helical_face(m,z,p['pressure_angle'],b)
face=thin(face,p['backlash'])
t=twist_of(m,z,b,h/2)
g=loft([face,Pos(0,0,h/2)*Rot(0,0,t)*face,Pos(0,0,h)*face],ruled=True)
g=with_hub(g,p,h)
g=printed_bore(g,p,h+p['hub_height'])
return set_screw(g,p,h)"""

# Shafts a printed gear goes on (label, bore, shape, flat depth).
SHAFTS = [("3 mm D (N20 motor)", 3, 1, .5), ("5 mm D (NEMA 17)", 5, 1, .5), ("1/4 in D", 6.35, 1, .5),
          ("8 mm round", 8, 0, .5), ("3/8 in hex", 9.525, 2, .5), ("1/2 in hex", 12.7, 2, .5),
          ("2 mm round", 2, 0, .3), ("1/8 in round", 3.175, 0, .3)]


def wall(nozzle):
    """Material left under the tooth roots around a printed bore: about three perimeters plus a margin (2.2 mm at 0.4 mm)."""
    return 5.5 * nozzle


def min_module(nozzle):
    """Smallest module a nozzle prints with usable teeth (a tooth is about 1.57 m thick at the pitch line): 2.5 x nozzle for
    presets (module 1 at 0.4 mm, 0.5 at 0.2 mm); the validator allows down to 2 x nozzle (borderline)."""
    return 2.5 * nozzle


def _fits(m, z, shaft, nozzle=.4, clearance=.25):
    """True when the shaft's printed bore leaves the walls under the tooth roots."""
    return shaft[1] + clearance + (3 * nozzle if shaft[2] == 2 else 0) <= m * z - 2.5 * m - 2 * wall(nozzle)


def _shaft_for(m, z, prefer, nozzle=.4, clearance=.25):
    """The first shaft in order of preference whose bore fits (1/4 in D first: the common US hobby shaft)."""
    return next((s for s in (SHAFTS[i] for i in prefer) if _fits(m, z, s, nozzle, clearance)), None)


def printable_sizes(rows, helix=None, prefer=(2, 1, 0), nozzle=.4):
    """Presets; a 0.2 mm nozzle row gets thinner gears, a 0.15 mm bore allowance (finer holes come out truer) and '0.2 nozzle' in its label."""
    fine = nozzle < .3; clearance = .15 if fine else .25
    sizes = []
    for m, name, teeth in rows:
        for z in teeth:
            shaft = _shaft_for(m, z, prefer, nozzle, clearance)
            if shaft is None:
                continue
            label, bore, style, flat = shaft
            pitch = m * z; root = pitch - 2.5 * m
            hub = round(min(root - 1, max(bore + 12, 16)), 1)
            hub_h = 7 if hub >= bore + 9 else 0
            values = dict(module=round(m, 4), teeth=z, height=float(max(4 if fine else 6, round(6 * m))), bore_diameter=bore, bore_shape=style, flat_depth=flat,
                          hub_diameter=hub, hub_height=hub_h, clearance=clearance, backlash=.1 if fine else .15, set_screw=1 if hub_h else 0, nozzle=nozzle)
            if helix is not None:
                values["helix_angle"] = helix; values["height"] = float(max(5 if fine else 8, round(8 * m)))
            sizes.append((f"{name} · {z}T · {label} (Ø{pitch:.1f} pitch)" + (" · 0.2 nozzle" if fine else ""), values))
    return sizes


SPUR_ROWS = [(1, "m 1", [12, 16, 20, 24, 30, 40, 48, 60]), (1.5, "m 1.5", [12, 16, 20, 30, 40, 60]), (2, "m 2", [12, 15, 20, 30, 40]),
             (25.4 / 24, "24 DP", [12, 24, 36, 48, 60]), (25.4 / 20, "20 DP", [12, 20, 30, 40, 60])]
HERRING_ROWS = [(1.5, "m 1.5", [12, 16, 24, 36, 48]), (2, "m 2", [12, 20, 30, 40]), (25.4 / 20, "20 DP", [16, 24, 40])]
# Fine pitch for a 0.2 mm nozzle (owner, 2026-12-20: "I believe I also have a 0.2mm nozzle for the gears if that helps").
FINE_SPUR_ROWS = [(.5, "m 0.5", [12, 16, 20, 24, 30, 40, 60]), (.6, "m 0.6", [12, 20, 30, 40]), (.8, "m 0.8", [12, 16, 20, 30, 40, 60]),
                  (25.4 / 48, "48 DP", [12, 24, 48, 72]), (25.4 / 32, "32 DP", [12, 16, 24, 32, 48, 64])]
FINE_HERRING_ROWS = [(.8, "m 0.8", [16, 24, 36, 48]), (1, "m 1", [16, 24, 36])]
FINE_PREFER = (1, 7, 0, 6)   # 5 mm D, 1/8 in round, 3 mm D, 2 mm round

NOTE = ("Presets for a 0.4 mm nozzle (e.g. Bambu P1S): module 1 (24 DP) or coarser and 12+ teeth; those marked 0.2 nozzle go down "
        "to module 0.5 (about 50 DP). Backlash and a printed bore allowance are built in. Print flat with 3-4 walls and fine layers "
        "(0.12-0.16 mm, 0.08-0.1 mm with a 0.2 nozzle); PETG or nylon for load")

CATEGORY = "3D-printable gears"

CATALOG = {
    "print_spur_gear": dict(title="Printable spur gear", category=CATEGORY, color=PLA_ORANGE, metallic=0, density=1240,
        summary="Spur gear made to be 3D printed (module 1.5, 20 T, 1/4 in D bore by default). " + NOTE,
        params=printable_params(1.5, 20, 9, 6.35), build=SPUR,
        sizes=printable_sizes(SPUR_ROWS) + printable_sizes([(25.4 / 20, "20 DP", [30, 40, 60]), (2, "m 2", [30, 40])], prefer=(5,)) +
              printable_sizes([(25.4 / 20, "20 DP", [20]), (1.5, "m 1.5", [20, 30])], prefer=(4,)) +
              printable_sizes(FINE_SPUR_ROWS, prefer=FINE_PREFER, nozzle=.2),
        mates="Meshes with any spur gear of the same module and pressure angle (printed or bought); centre distance m·(z1+z2)/2. "
              "Its bore takes the shaft named in its size; the set screw locks it"),
    "print_herringbone_gear": dict(title="Printable herringbone gear", category=CATEGORY, color=PETG_BLUE, metallic=0, density=1270,
        summary="Double-helical gear, the strongest and quietest to print: self-aligning, no thrust, prints without supports "
                "(module 1.5, 24 T, 30° by default). " + NOTE,
        params=printable_params(1.5, 24, 12, 6.35, helix=30), build=HERRINGBONE,
        sizes=printable_sizes(HERRING_ROWS, helix=30) + printable_sizes(FINE_HERRING_ROWS, helix=30, prefer=FINE_PREFER, nozzle=.2),
        mates="Meshes with a herringbone of the same module and helix angle (the chevrons point opposite ways when meshed); parallel shafts"),
}


def validate(kind, v):
    for name in ("teeth",):
        if v[name] != int(v[name]):
            raise ValueError("Teeth must be a whole number")
    from math import cos, radians
    m = v["module"]; transverse = m / cos(radians(v.get("helix_angle", 0))); nozzle = v.get("nozzle", .4)
    if m < 2 * nozzle - 1e-6:
        raise ValueError(f"Module {m:g} is too fine for a {nozzle:g} mm nozzle: the teeth would be under four lines thick. "
                         f"Use module {min_module(nozzle):g} or more{' or a 0.2 mm nozzle' if nozzle > .2 else ''}")
    root = transverse * v["teeth"] - 2.5 * m
    extra = 3 * nozzle if int(round(v["bore_shape"])) == 2 else 0
    room = root - 2 * wall(nozzle) - extra
    if v["bore_diameter"] + v["clearance"] > room:
        raise ValueError(f"Bore leaves less than three printed walls (about {wall(nozzle):.1f} mm) under the teeth: at most {room - v['clearance']:.1f} mm for this module and tooth count")
    if int(round(v["bore_shape"])) == 1 and v["flat_depth"] >= v["bore_diameter"] / 2:
        raise ValueError("The D-flat must be shallower than half the bore")
    if v.get("hub_height", 0) > 0 and v["hub_diameter"] < v["bore_diameter"] + 3:
        raise ValueError("Hub must be at least 3 mm larger than the bore")
