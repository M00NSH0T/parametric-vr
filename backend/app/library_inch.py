"""Inch (US) hardware and inch size presets (owner, 2026-12-20: "I live in the U.S. Most of the parts in the library are
metric. I'd like to see a wider assortment of non-metric parts").

New families drawn from published inch dimension tables (ASME B18.2.2 nuts, SAE / USS flat washers, ASME B18.21.1 split
lock washers, ASME B18.3 button and 82° flat head socket screws, ASME B18.2.1 hex cap screws, UNC threaded rod, hex
hex-bore bearings as used in US robotics), plus ``PRESETS``: inch sizes added to existing families whose
parameters already describe them (linear bearings, D and keyed shafts, spacers, standoffs, 80/20-style extrusion, tube,
angle, bar, lead screws, pulleys, wheels, pins, mounted bearings, socket head cap screw lengths). Dimensions are nominal
catalogue values in mm (1 in = 25.4 mm); threads are drawn as plain cylinders at the major diameter.
"""
from .library_parts import ZINC, STEEL, BLACK_OXIDE, STAINLESS, ALUMINIUM, BLACK, NYLON_BLUE

IN = 25.4


def inch(text):
    """'1-1/4' -> 1.25, '3/8' -> 0.375, '2' -> 2.0 (inches)."""
    total = 0.0
    for part in text.replace("-", " ").split():
        if "/" in part:
            a, b = part.split("/")
            total += float(a) / float(b)
        else:
            total += float(part)
    return total


def mm(text):
    return round(inch(text) * IN, 3)


HELPERS = '''
def cyl(d, h, z=0):
    return Pos(0, 0, z) * Cylinder(d / 2, h, align=(Align.CENTER, Align.CENTER, Align.MIN))
def tube(od, bore, h, z=0):
    return cyl(od, h, z) - cyl(bore, h + 2, z - 1)
def hexagon(af, h, z=0):
    return Pos(0, 0, z) * extrude(RegularPolygon(af / 2, 6, major_radius=False), amount=h)
def paint(shape, rgb, label=''):
    shape.color = Color(*rgb)
    shape.label = label
    return shape
'''

# Thread major diameters (in).
THREAD = {"#2-56": .086, "#4-40": .112, "#6-32": .138, "#8-32": .164, "#10-24": .190, "#10-32": .190, "1/4-20": .250, "5/16-18": .3125,
          "3/8-16": .375, "7/16-14": .4375, "1/2-13": .500, "5/8-11": .625, "3/4-10": .750}
# Hex nuts: machine-screw nuts (#2-#10) and ASME B18.2.2 finished hex nuts: across flats, thickness (in).
NUTS = {"#2-56": (3 / 16, 1 / 16), "#4-40": (1 / 4, 3 / 32), "#6-32": (5 / 16, 7 / 64), "#8-32": (11 / 32, 1 / 8), "#10-24": (3 / 8, 1 / 8), "#10-32": (3 / 8, 1 / 8),
        "1/4-20": (7 / 16, 7 / 32), "5/16-18": (1 / 2, 17 / 64), "3/8-16": (9 / 16, 21 / 64), "7/16-14": (11 / 16, 3 / 8), "1/2-13": (3 / 4, 7 / 16),
        "5/8-11": (15 / 16, 35 / 64), "3/4-10": (1 + 1 / 8, 41 / 64)}
# Nylon-insert lock nuts: across flats, overall height (in).
NYLOCS = {"#4-40": (1 / 4, .141), "#6-32": (5 / 16, .172), "#8-32": (11 / 32, .204), "#10-24": (3 / 8, .237), "#10-32": (3 / 8, .237), "1/4-20": (7 / 16, .312),
          "5/16-18": (1 / 2, .359), "3/8-16": (9 / 16, .422), "1/2-13": (3 / 4, .594)}
# Flat washers: (name, ID, OD, thickness in).
WASHERS = [("SAE #4", .125, .3125, .032), ("SAE #6", .156, .375, .049), ("SAE #8", .188, .4375, .049), ("SAE #10", .219, .500, .049),
           ("SAE 1/4", .281, .625, .065), ("SAE 5/16", .344, .6875, .065), ("SAE 3/8", .406, .8125, .065), ("SAE 1/2", .531, 1.0625, .095),
           ("USS 1/4", .3125, .734, .065), ("USS 5/16", .375, .875, .083), ("USS 3/8", .4375, 1.0, .083), ("USS 1/2", .5625, 1.375, .109),
           ("Fender 1/4 × 1", .281, 1.0, .063), ("Fender 3/8 × 1-1/2", .406, 1.5, .063)]
# Split lock washers (ASME B18.21.1 regular): name, ID, OD, thickness (in).
LOCKS = [("#4", .115, .209, .025), ("#6", .141, .250, .031), ("#8", .168, .293, .040), ("#10", .194, .334, .047), ("1/4", .255, .489, .062),
         ("5/16", .319, .586, .078), ("3/8", .382, .683, .094), ("1/2", .508, .873, .125)]
# Socket button head (ASME B18.3): head diameter, head height (in).
BUTTON = {"#4-40": (.213, .074), "#6-32": (.262, .093), "#8-32": (.312, .112), "#10-24": (.361, .132), "#10-32": (.361, .132),
          "1/4-20": (.437, .165), "5/16-18": (.547, .209), "3/8-16": (.656, .250)}
# 82° socket flat head (ASME B18.3): head diameter (in).
FLAT = {"#4-40": .255, "#6-32": .307, "#8-32": .359, "#10-24": .411, "#10-32": .411, "1/4-20": .531, "5/16-18": .656, "3/8-16": .781}
# Hex cap screws (ASME B18.2.1): across flats, head height (in).
HEXCAP = {"1/4-20": (7 / 16, 5 / 32), "5/16-18": (1 / 2, 13 / 64), "3/8-16": (9 / 16, 15 / 64), "7/16-14": (5 / 8, 9 / 32), "1/2-13": (3 / 4, 5 / 16),
          "5/8-11": (15 / 16, 25 / 64), "3/4-10": (1 + 1 / 8, 15 / 32)}

LENGTHS = {"#2-56": ["1/4", "3/8", "1/2"], "#4-40": ["1/4", "3/8", "1/2", "3/4"], "#6-32": ["1/4", "3/8", "1/2", "3/4", "1"],
           "#8-32": ["3/8", "1/2", "3/4", "1"], "#10-24": ["3/8", "1/2", "3/4", "1", "1-1/2"], "#10-32": ["3/8", "1/2", "3/4", "1"],
           "1/4-20": ["1/2", "3/4", "1", "1-1/4", "1-1/2", "2"], "5/16-18": ["3/4", "1", "1-1/2", "2"], "3/8-16": ["3/4", "1", "1-1/2", "2", "3"],
           "7/16-14": ["1", "2"], "1/2-13": ["1", "1-1/2", "2", "3"], "5/8-11": ["1-1/2", "2", "3"], "3/4-10": ["2", "3"]}


def _screws(table, head):
    sizes = []
    for size, dims in table.items():
        for length in LENGTHS[size]:
            values = dict(thread_diameter=round(THREAD[size] * IN, 3), height=mm(length))
            values.update(head(dims))
            sizes.append((f'{size} × {length}"', values))
    return sizes


SCREW_PARAMS = [("thread_diameter", "Thread diameter", 6.35, 1, 40, "mm"), ("height", "Length", 25.4, 2, 300, "mm")]

CATALOG = {
    "inch_hex_nut": dict(title="Hex nut (inch)", category="Nuts", color=ZINC, metallic=.3, density=7850,
        summary="Machine-screw and finished hex nuts, ASME B18.2.2 inch sizes (1/4-20 by default)",
        params=[("bore_diameter", "Thread diameter", 6.35, 1, 40, "mm"), ("across_flats", "Across flats", 11.112, 3, 60, "mm"), ("height", "Thickness", 5.556, .8, 30, "mm")],
        build="""return hexagon(p['across_flats'],p['height'])-cyl(p['bore_diameter'],p['height']+2,-1)""",
        sizes=[(size, dict(bore_diameter=round(THREAD[size] * IN, 3), across_flats=round(af * IN, 3), height=round(t * IN, 3))) for size, (af, t) in NUTS.items()],
        mates="Takes a screw of the same inch thread (UNC/UNF)"),
    "inch_nyloc_nut": dict(title="Nylon-insert lock nut (inch)", category="Nuts", color=ZINC, metallic=.3, density=7000, multi=True,
        summary="Nyloc nut with a blue nylon ring, inch sizes (1/4-20 by default)",
        params=[("bore_diameter", "Thread diameter", 6.35, 1, 40, "mm"), ("across_flats", "Across flats", 11.112, 3, 60, "mm"), ("height", "Overall height", 7.925, 1, 30, "mm")],
        build=f"""af=p['across_flats']; h=p['height']; d=p['bore_diameter']
body=paint(hexagon(af,h*.72)-cyl(d,h,-1),{ZINC},'nut')
ring=paint(tube(af*.86,d,h*.28,h*.72),{NYLON_BLUE},'nylon insert')
return Compound(children=[body,ring])""",
        sizes=[(size, dict(bore_diameter=round(THREAD[size] * IN, 3), across_flats=round(af * IN, 3), height=round(t * IN, 3))) for size, (af, t) in NYLOCS.items()],
        mates="Takes a screw of the same inch thread; the nylon ring keeps it from backing off"),
    "inch_flat_washer": dict(title="Flat washer (inch: SAE, USS, fender)", category="Washers", color=ZINC, metallic=.3, density=7850,
        summary="SAE (narrow), USS (wide) and fender washers (SAE 1/4 by default)",
        params=[("inner_diameter", "Inside diameter", 7.144, 1, 60, "mm"), ("outer_diameter", "Outside diameter", 15.875, 3, 120, "mm"), ("height", "Thickness", 1.651, .3, 8, "mm")],
        build="return tube(p['outer_diameter'],p['inner_diameter'],p['height'])",
        sizes=[(name, dict(inner_diameter=round(i * IN, 3), outer_diameter=round(o * IN, 3), height=round(t * IN, 3))) for name, i, o, t in WASHERS],
        mates="Fits over a screw of its size, under the head or nut"),
    "inch_lock_washer": dict(title="Split lock washer (inch)", category="Washers", color=ZINC, metallic=.3, density=7850,
        summary="Helical spring lock washer, ASME B18.21.1 regular (1/4 by default)",
        params=[("inner_diameter", "Inside diameter", 6.477, 1, 40, "mm"), ("outer_diameter", "Outside diameter", 12.421, 3, 80, "mm"), ("height", "Thickness", 1.575, .3, 8, "mm")],
        build="""D=p['outer_diameter']; h=p['height']
return tube(D,p['inner_diameter'],h)-Pos(D/4+p['inner_diameter']/4,0,h/2)*Rot(0,0,15)*Box(D,max(.4,h*.5),h+2)""",
        sizes=[(name, dict(inner_diameter=round(i * IN, 3), outer_diameter=round(o * IN, 3), height=round(t * IN, 3))) for name, i, o, t in LOCKS],
        mates="Goes under a nut or screw head of its size"),
    "inch_button_head_screw": dict(title="Button head socket screw (inch)", category="Screws & bolts", color=BLACK_OXIDE, metallic=.3, density=7850,
        summary="ASME B18.3 button head cap screw, inch sizes (1/4-20 × 1/2\" by default)",
        params=SCREW_PARAMS + [("head_diameter", "Head diameter", 11.1, 2, 40, "mm"), ("head_height", "Head height", 4.19, .5, 15, "mm")],
        build="""d=p['thread_diameter']; L=p['height']; D=p['head_diameter']; H=p['head_height']
head=Pos(0,0,L)*Cylinder(D/2,H,align=(Align.CENTER,Align.CENTER,Align.MIN))
head=fillet(head.edges().sort_by(Axis.Z)[-1],min(H*.7,D*.3))
return cyl(d,L)+head-Pos(0,0,L+H*.45)*extrude(RegularPolygon(D*.18,6),amount=H)""",
        sizes=_screws(BUTTON, lambda dims: dict(head_diameter=round(dims[0] * IN, 3), head_height=round(dims[1] * IN, 3))),
        mates="Passes a clearance hole of its size; threads into a nut, insert or tapped hole of the same inch thread"),
    "inch_flat_head_screw": dict(title="Flat head socket screw, 82° (inch)", category="Screws & bolts", color=BLACK_OXIDE, metallic=.3, density=7850,
        summary="ASME B18.3 82° flat head cap screw; length is overall (1/4-20 × 3/4\" by default)",
        params=SCREW_PARAMS + [("head_diameter", "Head diameter", 13.49, 2, 40, "mm")],
        build="""d=p['thread_diameter']; L=p['height']; D=p['head_diameter']
hh=(D-d)/2/tan(radians(41))
head=Pos(0,0,L-hh)*Cone(d/2,D/2,hh,align=(Align.CENTER,Align.CENTER,Align.MIN))
return cyl(d,L-hh)+head-Pos(0,0,L-hh*.6)*extrude(RegularPolygon(D*.17,6),amount=hh)""",
        sizes=_screws(FLAT, lambda D: dict(head_diameter=round(D * IN, 3))),
        mates="Needs an 82° countersunk clearance hole (inch screws are 82°, metric 90°)"),
    "inch_hex_cap_screw": dict(title="Hex cap screw, grade 5 (inch)", category="Screws & bolts", color=ZINC, metallic=.35, density=7850,
        summary="ASME B18.2.1 hex head cap screw (1/4-20 × 1\" by default)",
        params=SCREW_PARAMS + [("across_flats", "Across flats", 11.112, 3, 60, "mm"), ("head_height", "Head height", 3.969, 1, 25, "mm")],
        build="""return cyl(p['thread_diameter'],p['height'])+hexagon(p['across_flats'],p['head_height'],p['height'])""",
        sizes=_screws(HEXCAP, lambda dims: dict(across_flats=round(dims[0] * IN, 3), head_height=round(dims[1] * IN, 3))),
        mates="Passes a clearance hole of its size; wrench-tightened into a nut of the same thread"),
    "inch_threaded_rod": dict(title="Threaded rod (inch)", category="Screws & bolts", color=ZINC, metallic=.35, density=7850,
        summary="UNC all-thread rod, drawn at the major diameter (1/4-20 × 12\" by default)",
        params=[("thread_diameter", "Thread diameter", 6.35, 1, 40, "mm"), ("height", "Length", 304.8, 10, 1000, "mm")],
        build="return cyl(p['thread_diameter'],p['height'])",
        sizes=[(f'{size} × {length}"', dict(thread_diameter=round(THREAD[size] * IN, 3), height=mm(length)))
               for size in ("#10-24", "1/4-20", "5/16-18", "3/8-16", "1/2-13") for length in ("6", "12", "36")],
        mates="Nuts of the same thread run along it; couplers join two lengths"),
    "hex_bore_bearing": dict(title="Hex-bore flanged bearing (inch)", category="Ball bearings", color=STEEL, metallic=.35, density=7850, multi=True,
        summary="Flanged ball bearing with a hex inner race (1/2 in hex, 1.125 in OD by default)",
        params=[("inner_diameter", "Hex across flats", 12.7, 3, 40, "mm"), ("diameter", "Outer diameter", 28.575, 8, 80, "mm"),
                ("height", "Width", 7.938, 2, 25, "mm"), ("flange_diameter", "Flange diameter", 31.75, 9, 90, "mm"), ("flange_thickness", "Flange thickness", 1.588, .5, 5, "mm")],
        build=f"""D=p['diameter']; h=p['height']; af=p['inner_diameter']; w=(D-af)*.22
outer=paint(cyl(D,h)+cyl(p['flange_diameter'],p['flange_thickness'],h-p['flange_thickness'])-cyl(D-2*w,h+2,-1),{STEEL},'outer ring')
inner=paint(cyl(af/cos(radians(30))+2*w,h)-Pos(0,0,-1)*extrude(RegularPolygon(af/2,6,major_radius=False),amount=h+2),{STEEL},'hex inner ring')
shield=paint(tube(D-2*w,af/cos(radians(30))+2*w,h-.6,.3),{BLACK},'shields')
return Compound(children=[outer,inner,shield])""",
        sizes=[("1/2 in hex · 1.125 OD (FRC standard)", dict(inner_diameter=12.7, diameter=28.575, height=7.938, flange_diameter=31.75, flange_thickness=1.588)),
               ("3/8 in hex · 0.875 OD", dict(inner_diameter=9.525, diameter=22.225, height=7.142, flange_diameter=25.4, flange_thickness=1.588)),
               ("1/4 in hex · 0.625 OD", dict(inner_diameter=6.35, diameter=15.875, height=4.978, flange_diameter=18.29, flange_thickness=1.067))],
        mates="Presses into a housing bore of its outer diameter (flange against the face); takes a hex shaft of its across-flats size"),
}


def _copy(kind, base_label, label, **changes):
    """A preset copied from one of the family's metric presets with some values changed (filled in by components.py)."""
    return ("copy", kind, base_label, label, changes)


# Inch size presets for existing families (label, values) — values in mm.
PRESETS = {
    "hex_shaft": [(f'{af} in hex × {length}"', dict(across_flats=mm(af), height=mm(length), corner_diameter=0, bore_diameter=0))
                  for af in ("1/4", "3/8", "1/2") for length in ("6", "12", "36")] +
                 [('1/2 in rounded hex × 36" (0.547 in corners)', dict(across_flats=12.7, height=914.4, corner_diameter=13.894, bore_diameter=0)),
                  ('1/2 in hex, 0.2 in bore × 36"', dict(across_flats=12.7, height=914.4, corner_diameter=0, bore_diameter=5.08))],
    "linear_bearing": [(f"{name} · {i} in bore (inch ball bushing)", dict(inner_diameter=mm(i), diameter=mm(o), height=mm(l))) for name, i, o, l in
                       [("A4812", "1/4", "1/2", "3/4"), ("A61014", "3/8", "5/8", "7/8"), ("A81420", "1/2", "7/8", "1-1/4"),
                        ("A101824", "5/8", "1-1/8", "1-1/2"), ("A122026", "3/4", "1-1/4", "1-5/8")]],
    "d_shaft": [("1/8 in D-shaft × 6\"", dict(diameter=3.175, height=152.4, flat_depth=.3, flat_length=152.4)),
                ("3/8 in D-shaft × 12\"", dict(diameter=9.525, height=304.8, flat_depth=.76, flat_length=304.8)),
                ("1/2 in D-shaft × 12\"", dict(diameter=12.7, height=304.8, flat_depth=1.0, flat_length=304.8)),
                ("1/4 in D-shaft × 6\"", dict(diameter=6.35, height=152.4, flat_depth=.5, flat_length=152.4))],
    "keyed_shaft": [(f"{d} in shaft · {k} in key × {l}\"", dict(diameter=mm(d), height=mm(l), key_width=mm(k), key_depth=round(mm(k) / 2, 3), keyway_length=mm(d) * 2))
                    for d, k, l in [("1/2", "1/8", "6"), ("5/8", "3/16", "6"), ("3/4", "3/16", "8"), ("1", "1/4", "12")]],
    "precision_rod": [(f"{d} in × 12\"", dict(diameter=mm(d), height=304.8)) for d in ("1/4", "3/8", "1/2", "5/8", "3/4")],
    "shaft_collar": [(f"{d} in (typical {od} in OD)", dict(inner_diameter=mm(d), diameter=mm(od), height=mm(w)))
                     for d, od, w in [("5/16", "5/8", "5/16"), ("5/8", "1-1/8", "7/16"), ("3/4", "1-1/4", "7/16"), ("1", "1-1/2", "1/2")]],
    "shaft_coupler": [(f"{a} to {b} in (typical Ø{od} × {l} in)", dict(bore_diameter=mm(a), inner_diameter=mm(b), diameter=mm(od), height=mm(l)))
                      for a, b, od, l in [("1/4", "3/8", "3/4", "1"), ("3/8", "3/8", "7/8", "1-1/4"), ("1/2", "1/2", "1", "1-1/2")]],
    "dowel_pin": [(f"{d} × {l} in", dict(diameter=mm(d), height=mm(l))) for d, l in
                  [("1/16", "1/4"), ("1/8", "1/2"), ("1/8", "3/4"), ("3/16", "3/4"), ("1/4", "1"), ("1/4", "1-1/2"), ("3/8", "1")]],
    "shoulder_bolt": [(f"{d} × {l} in shoulder", dict(diameter=mm(d), height=mm(l))) for d, l in
                      [("1/4", "1/2"), ("1/4", "1"), ("5/16", "1"), ("3/8", "1"), ("3/8", "1-1/2"), ("1/2", "1-1/2")]],
    "round_spacer": [(f"{s} · {od} OD × {l} in", dict(diameter=mm(od), inner_diameter=round(i * IN, 3), height=mm(l))) for s, od, i, l in
                     [("#4", "1/4", .120, "1/4"), ("#4", "1/4", .120, "1/2"), ("#6", "1/4", .144, "1/4"), ("#6", "1/4", .144, "1/2"),
                      ("#8", "5/16", .170, "1/2"), ("#10", "3/8", .196, "1/2"), ("#10", "3/8", .196, "1"), ("1/4", "1/2", .257, "1/2"), ("1/4", "1/2", .257, "1")]],
    "hex_standoff": [(f"{s} · {af} in hex × {l} in", dict(bore_diameter=round(THREAD[s] * IN, 3), across_flats=mm(af), height=mm(l))) for s, af, l in
                     [("#4-40", "3/16", "1/4"), ("#4-40", "3/16", "1/2"), ("#4-40", "3/16", "1"), ("#6-32", "1/4", "1/2"), ("#6-32", "1/4", "3/4"),
                      ("#6-32", "1/4", "1"), ("#8-32", "1/4", "1/2"), ("#8-32", "1/4", "1")]],
    "nylon_hex_standoff": [(f"{s} · {af} in hex × {l} in", dict(bore_diameter=round(THREAD[s] * IN, 3), across_flats=mm(af), height=mm(l))) for s, af, l in
                           [("#4-40", "3/16", "1/4"), ("#4-40", "3/16", "1/2"), ("#6-32", "1/4", "1/2"), ("#6-32", "1/4", "1")]],
    "mm_hex_standoff": [(f"{s} · {af} in hex × {l} in + {st} in studs", dict(thread_diameter=round(THREAD[s] * IN, 3), across_flats=mm(af), height=mm(l), stud_length=mm(st)))
                        for s, af, l, st in [("#4-40", "3/16", "1/2", "1/4"), ("#6-32", "1/4", "1/2", "1/4"), ("#6-32", "1/4", "1", "1/4")]],
    "tslot_extrusion": [(f"{name} × {length}\" (1 in series)", dict(unit=25.4, width=w * 25.4, depth=d * 25.4, slot_width=6.58, core_bore=5.16, height=mm(length)))
                        for name, w, d in [("1010", 1, 1), ("1020", 1, 2), ("1030", 1, 3), ("2020 (1 in)", 2, 2)] for length in ("12", "24", "36")] +
                       [(f"1515 × {length}\" (1.5 in series)", dict(unit=38.1, width=38.1, depth=38.1, slot_width=8.0, core_bore=6.9, height=mm(length))) for length in ("12", "24", "36")],
    "square_tube": [(f'{w}" × {d}" × {t}" × {l}"', dict(width=mm(w), depth=mm(d), wall=mm(t), height=mm(l))) for w, d, t, l in
                    [("1/2", "1/2", "1/16", "24"), ("3/4", "3/4", "1/16", "24"), ("1", "1", "1/8", "24"), ("1", "1", "1/16", "48"), ("2", "1", "1/16", "48"),
                     ("2", "1", "1/8", "48"), ("1-1/2", "1-1/2", "1/8", "48")]],
    "round_tube": [(f'{od}" × {t:.3f}" wall × {l}"', dict(diameter=mm(od), inner_diameter=round(mm(od) - 2 * t * IN, 3), height=mm(l))) for od, t, l in
                   [("1/4", .035, "12"), ("3/8", .035, "12"), ("1/2", .035, "24"), ("1/2", .058, "24"), ("3/4", .065, "24"), ("1-1/4", .065, "48")]],
    "angle_profile": [(f'{w}" × {d}" × {t}" × {l}"', dict(width=mm(w), depth=mm(d), thickness=mm(t), height=mm(l))) for w, d, t, l in
                      [("1/2", "1/2", "1/16", "24"), ("3/4", "3/4", "1/8", "24"), ("1", "1", "1/8", "48"), ("1-1/2", "1-1/2", "1/8", "48"), ("2", "2", "1/8", "48"), ("2", "1", "1/8", "48")]],
    "flat_bar": [(f'{t}" × {w}" × {l}"', dict(width=mm(w), depth=mm(t), height=mm(l))) for t, w, l in
                 [("1/8", "1/2", "24"), ("1/8", "1", "24"), ("3/16", "3/4", "24"), ("1/4", "1", "24"), ("1/4", "2", "24"), ("1/2", "1", "12")]],
    "channel_profile": [(f'{w}" × {d}" × {t}" × {l}"', dict(width=mm(w), depth=mm(d), thickness=mm(t), height=mm(l))) for w, d, t, l in
                        [("1", "1/2", "1/8", "24"), ("1", "1", "1/8", "48"), ("2", "1", "1/8", "48")]],
    "lead_screw": [(f'{d}-{tpi} ACME × {l}"', dict(diameter=mm(d), height=mm(l), pitch=round(IN / tpi, 3), lead=round(IN / tpi, 3))) for d, tpi, l in
                   [("1/4", 16, "12"), ("3/8", 12, "12"), ("3/8", 12, "24"), ("1/2", 10, "24"), ("5/8", 8, "36")]],
    "gt2_pulley": [(f"GT2 {z}T · {b} in bore", dict(teeth=z, bore_diameter=mm(b), height=7, hub_diameter=16 if z < 30 else 20, hub_height=7)) for z, b in
                   [(20, "1/8"), (20, "1/4"), (36, "1/4"), (60, "1/4")]],
    "robot_wheel": [(f'{d} in × {w} in · {b} in bore', dict(diameter=mm(d), height=mm(w), rim_diameter=round(mm(d) * .78, 1), bore_diameter=mm(b), hub_diameter=round(mm(b) * 2.2, 1), spokes=5))
                    for d, w, b in [("2-5/8", "1/2", "1/4"), ("3", "1", "1/4"), ("4", "1", "1/2"), ("4", "1-1/2", "1/2"), ("6", "1-1/2", "1/2")]],
    "flange_bearing": [_copy("flange_bearing", "UCFL201", "UCFL201-8 (1/2 in)", inner_diameter=12.7),
                       _copy("flange_bearing", "UCFL204", "UCFL204-12 (3/4 in)", inner_diameter=19.05),
                       _copy("flange_bearing", "UCFL205", "UCFL205-16 (1 in)", inner_diameter=25.4)],
    "pillow_block_bearing": [_copy("pillow_block_bearing", "UCP201", "UCP201-8 (1/2 in)", shaft_bore=12.7),
                             _copy("pillow_block_bearing", "UCP201", "UCP202-10 (5/8 in)", shaft_bore=15.875),
                             _copy("pillow_block_bearing", "UCP204", "UCP204-12 (3/4 in)", shaft_bore=19.05),
                             _copy("pillow_block_bearing", "UCP205", "UCP205-16 (1 in)", shaft_bore=25.4)],
    "heat_set_insert": [(f"{s} (typical, {l} in long)", dict(bore_diameter=round(THREAD[s] * IN, 3), outer_diameter=round(od * IN, 3), height=mm(l))) for s, od, l in
                        [("#2-56", .125, "1/8"), ("#4-40", .177, "1/8"), ("#6-32", .213, "5/32"), ("#8-32", .234, "3/16"), ("#10-32", .281, "1/4"), ("1/4-20", .368, "5/16")]],
}


def socket_head_lengths(existing):
    """More inch lengths for the ASME socket head cap screw (the standard family lists one length per size)."""
    have = {label for label, _ in existing}; sizes = []
    for label, values in existing:
        if values.get("standard") != 1:
            continue
        size = label.split(" × ")[0]
        for length in LENGTHS.get(size, []):
            name = f'{size} × {length}"'
            if name not in have:
                have.add(name); sizes.append((name, dict(values, height=mm(length))))
    return sizes


def validate(kind, v):
    if kind in ("inch_hex_nut", "inch_nyloc_nut") and v["across_flats"] <= v["bore_diameter"] * 1.2:
        raise ValueError("Across flats must be well over the thread diameter")
    if kind in ("inch_flat_washer", "inch_lock_washer") and v["outer_diameter"] <= v["inner_diameter"] + .5:
        raise ValueError("Outside diameter must be larger than the inside diameter")
    if kind in ("inch_button_head_screw", "inch_flat_head_screw") and v["head_diameter"] <= v["thread_diameter"]:
        raise ValueError("Head must be larger than the thread")
    if kind == "hex_bore_bearing" and v["diameter"] <= v["inner_diameter"] * 1.25:
        raise ValueError("Outer diameter must leave room around the hex")
