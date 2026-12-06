"""Standard parts built to published dimension tables (mm, Z up), in realistic colours.

Fasteners, heat-set inserts, bearings and sprockets come from bd_warehouse's ISO / ASME /
DIN tables (sizes listed in ``library_standard_data``); roller chain, pipe and pipe fittings
are drawn here from ANSI / ASME B36.10 / ASTM B88 dimensions. A part's size parameters snap to
the nearest listed standard size when it is built (thread size, bearing bore × OD × width),
and the "standard" parameter picks among the standards a style is made to. Parameter names
keep the mate contract: ``thread_diameter`` = screw (pin), ``bore_diameter`` /
``inner_diameter`` = bore, ``diameter`` = outside pin, ``height`` = axial length.
"""
from .library_parts import BLACK_OXIDE, ZINC, STAINLESS, STEEL, BRASS, ALUMINIUM, BLACK, SILVER
from .library_standard_data import BEARINGS, FASTENERS, HEAT_SET

HELPERS = '''
def cyl(d, h, z=0):
    return Pos(0, 0, z) * Cylinder(d / 2, h, align=(Align.CENTER, Align.CENTER, Align.MIN))
def tube(od, bore, h, z=0):
    return cyl(od, h, z) - cyl(bore, h + 2, z - 1)
def paint(shape, rgb, label=''):
    shape.color = Color(*rgb)
    shape.label = label
    return shape
def on_floor(shape):
    return Pos(0, 0, -shape.bounding_box().min.Z) * shape
def nearest(table, d):
    return min(table, key=lambda row: abs(row[1] - d))[0]
'''

CHROME = (.86, .87, .89)
RUBBER = (.10, .10, .11)
BRONZE = (.72, .47, .22)
GALVANISED = (.66, .68, .70)
PVC_WHITE = (.94, .94, .92)
PVC_GREY = (.55, .57, .60)
COPPER = (.80, .45, .28)
FORGED = (.36, .37, .40)
VALVE_RED = (.85, .12, .10)
ANODISED_SILVER = (.80, .81, .83)
DELRIN_BLACK = (.09, .09, .10)

STANDARD_LENGTHS = [3, 4, 5, 6, 8, 10, 12, 16, 20, 25, 30, 35, 40, 45, 50, 60, 70, 80, 90, 100, 120, 150]
INCH_LENGTHS = [("1/4", 6.35), ("3/8", 9.525), ("1/2", 12.7), ("5/8", 15.875), ("3/4", 19.05), ("1", 25.4), ("1-1/4", 31.75), ("1-1/2", 38.1), ("2", 50.8)]

# kind, bd_warehouse class, title, category, [(type, label)], colour, metallic, density, role, summary
FASTENER_FAMILIES = [
    ("std_socket_head_cap_screw", "SocketHeadCapScrew", "Socket head cap screw", "Screws & bolts", [("iso4762", "ISO 4762"), ("asme_b18.3", "ASME B18.3 inch")], BLACK_OXIDE, .3, 7850, "screw",
     "Hex socket cap screw, the default machine screw for robots and printers"),
    ("std_button_head_screw", "ButtonHeadScrew", "Button head screw", "Screws & bolts", [("iso7380_1", "ISO 7380-1")], STAINLESS, .35, 7900, "screw",
     "Low domed hex-socket head, neat on panels and extrusion"),
    ("std_flanged_button_head_screw", "ButtonHeadWithCollarScrew", "Flanged button head screw", "Screws & bolts", [("iso7380_2", "ISO 7380-2")], STAINLESS, .35, 7900, "screw",
     "Button head with a built-in washer flange"),
    ("std_countersunk_screw", "CounterSunkScrew", "Countersunk (flat head) screw", "Screws & bolts",
     [("iso10642", "ISO 10642 hex socket"), ("iso2009", "ISO 2009 slotted"), ("iso7046", "ISO 7046 cross"), ("iso14581", "ISO 14581 Torx"), ("iso14582", "ISO 14582 Torx high")],
     BLACK_OXIDE, .3, 7850, "flush", "Sits flush in a 90° countersink; length is overall"),
    ("std_oval_countersunk_screw", "RaisedCounterSunkOvalHeadScrew", "Raised countersunk (oval) screw", "Screws & bolts",
     [("iso14584", "ISO 14584 Torx"), ("iso2010", "ISO 2010 slotted"), ("iso7047", "ISO 7047 cross")], ZINC, .35, 7850, "flush", "Countersunk with a domed top"),
    ("std_hex_bolt", "HexHeadScrew", "Hex head bolt", "Screws & bolts", [("iso4017", "ISO 4017 full thread"), ("iso4014", "ISO 4014 part thread"), ("din931", "DIN 931")],
     ZINC, .35, 7850, "screw", "Wrench-driven bolt for structures and frames"),
    ("std_flange_bolt", "HexHeadWithFlangeScrew", "Flange bolt", "Screws & bolts", [("din1665", "DIN 1665"), ("din1662", "DIN 1662")], ZINC, .35, 7850, "screw",
     "Hex bolt with an integral bearing flange"),
    ("std_pan_head_screw", "PanHeadScrew", "Pan head screw", "Screws & bolts", [("iso14583", "ISO 14583 Torx"), ("iso1580", "ISO 1580 slotted"), ("asme_b_18.6.3", "ASME B18.6.3 inch")],
     ZINC, .35, 7850, "screw", "Rounded flat head, common on electronics"),
    ("std_pan_head_collar_screw", "PanHeadWithCollarScrew", "Pan head screw with collar", "Screws & bolts", [("din967", "DIN 967 cross")], ZINC, .35, 7850, "screw",
     "Pan head with a washer collar"),
    ("std_cheese_head_screw", "CheeseHeadScrew", "Cheese head screw", "Screws & bolts", [("iso7048", "ISO 7048 cross"), ("iso1207", "ISO 1207 slotted"), ("iso14580", "ISO 14580 Torx")],
     ZINC, .35, 7850, "screw", "Tall cylindrical head"),
    ("std_raised_cheese_head_screw", "RaisedCheeseHeadScrew", "Raised cheese head screw", "Screws & bolts", [("iso7045", "ISO 7045 cross")], ZINC, .35, 7850, "screw",
     "Cheese head with a domed top"),
    ("std_low_profile_screw", "LowProfileScrew", "Low-profile screw", "Screws & bolts", [("OpenBuilds", "OpenBuilds")], BLACK_OXIDE, .3, 7850, "screw",
     "Very thin head for V-slot carriages"),
    ("std_set_screw", "SetScrew", "Set (grub) screw", "Screws & bolts", [("iso4026", "ISO 4026 flat point")], BLACK_OXIDE, .3, 7850, "set",
     "Headless hex-socket screw that locks hubs and collars to shafts"),
    ("std_hex_nut", "HexNut", "Hex nut", "Nuts", [("iso4032", "ISO 4032 regular"), ("iso4033", "ISO 4033 high"), ("iso4035", "ISO 4035 thin / jam")], ZINC, .35, 7850, "nut",
     "Regular, high or jam hex nut"),
    ("std_flange_nut", "HexNutWithFlange", "Flange nut", "Nuts", [("din1665", "DIN 1665")], ZINC, .35, 7850, "nut", "Hex nut with a serrated bearing flange"),
    ("std_cap_nut", "DomedCapNut", "Domed cap (acorn) nut", "Nuts", [("din1587", "DIN 1587")], CHROME, .5, 7900, "nut", "Covers the screw end"),
    ("std_square_nut", "SquareNut", "Square nut", "Nuts", [("din557", "DIN 557")], ZINC, .35, 7850, "nut", "Square nut for slots and printed nut traps"),
    ("std_thin_hex_nut", "UnchamferedHexagonNut", "Thin unchamfered hex nut", "Nuts", [("iso4036", "ISO 4036")], ZINC, .35, 7850, "nut", "Thin nut for tight spaces"),
    ("std_plain_washer", "PlainWasher", "Plain washer", "Washers", [("iso7089", "ISO 7089 normal"), ("iso7093", "ISO 7093 large"), ("iso7094", "ISO 7094 extra large"), ("iso7091", "ISO 7091 grade C")],
     ZINC, .35, 7850, "washer", "Flat washer under heads and nuts"),
    ("std_chamfered_washer", "ChamferedWasher", "Chamfered washer", "Washers", [("iso7090", "ISO 7090")], ZINC, .35, 7850, "washer", "Plain washer with a chamfered rim"),
    ("std_small_washer", "CheeseHeadWasher", "Small washer", "Washers", [("iso7092", "ISO 7092")], ZINC, .35, 7850, "washer", "Small-OD washer for cheese and pan heads"),
    ("std_tooth_lock_washer", "InternalToothLockWasher", "Internal tooth lock washer", "Washers", [("din6797", "DIN 6797"), ("asme_b18.21.1", "ASME B18.21.1 inch")],
     ZINC, .35, 7850, "washer", "Toothed washer that bites to resist loosening"),
]


def size_label(size):
    return size.split("-")[0] if size.startswith("M") else size


def screw_length(d, inch):
    if inch:
        return min(INCH_LENGTHS, key=lambda pair: abs(pair[1] - 2.5 * d))
    length = min(STANDARD_LENGTHS, key=lambda value: abs(value - 2.5 * d))
    return str(length), float(max(length, 3))


def fastener_family(kind, cls, title, category, standards, color, metallic, density, role, summary):
    tables = FASTENERS[cls]
    standards = [(t, label) for t, label in standards if t in tables]
    types = [t for t, _ in standards]
    rows = [tables[t] for t in types]
    diameters = [d for table in rows for _, d in table]
    default = 3.0 if any(abs(d - 3) < 1e-6 for _, d in rows[0]) else rows[0][0][1]
    params = []
    if len(types) > 1:
        params.append(("standard", "Standard: " + " · ".join(f"{i} {label}" for i, (_, label) in enumerate(standards)), 0, 0, len(types) - 1, "count"))
    size_name = "thread_diameter" if role in ("screw", "flush", "set") else "bore_diameter"
    params.append((size_name, "Thread size", default, min(diameters), max(diameters), "mm"))
    if role in ("screw", "flush", "set"):
        params.append(("height", "Overall length" if role == "flush" else "Length", 10 if role != "set" else 6, 1.5, 300, "mm"))
    make = {"screw": f"{cls}(size,p['height'],TYPES[i],simple=True)", "flush": f"{cls}(size,p['height'],TYPES[i],simple=True)",
            "set": f"{cls}(size,p['height'],TYPES[i],simple=True)", "nut": f"{cls}(size,TYPES[i],simple=True)", "washer": f"{cls}(size,TYPES[i])"}[role]
    build = (f"TYPES={types!r}\nTABLES={rows!r}\n"
             f"i=min(len(TYPES)-1,int(round(p.get('standard',0))))\n"
             f"size=nearest(TABLES[i],p['{size_name}'])\n"
             f"return on_floor({make})")
    sizes = []
    for i, (t, label) in enumerate(standards):
        inch = "asme" in t
        if i and not inch:
            continue  # presets for the preferred standard and the inch one; others via "standard"
        for size, d in tables[t]:
            values = {size_name: d}
            if len(types) > 1:
                values["standard"] = i
            name = size_label(size) if not inch else size
            if role in ("screw", "flush", "set"):
                text, length = screw_length(d, inch)
                if role == "set":
                    text, length = (text, length) if inch else (str(max(3, round(d * 1.5))), float(max(3, round(d * 1.5))))
                if role == "flush":
                    length = max(length, round(d * 2.2 + 1))
                    text = str(int(length)) if not inch else text
                values["height"] = length
                name += f" × {text}" + ('"' if inch else "")
            sizes.append((name, values))
    noun = {"screw": "screw", "flush": "screw", "set": "set screw", "nut": "nut", "washer": "washer"}[role]
    mates = {"screw": "Passes a clearance hole of its thread size and threads into a nut, insert or tapped hole of the same size and pitch",
             "flush": "Needs a 90° countersunk clearance hole of its thread size; threads into a nut, insert or tapped hole of the same size",
             "set": "Threads into a tapped radial hole of its size in a hub or collar and bears on the shaft",
             "nut": "Takes a screw of the same thread size and pitch",
             "washer": "Fits over a screw of its thread size, under the head or nut"}[role]
    return kind, dict(title=title, category=category, color=color, metallic=metallic, density=density,
                      summary=f"{summary}; {', '.join(label for _, label in standards)} sizes, snapped to the nearest standard {noun}",
                      imports=f"from bd_warehouse.fastener import {cls}\n", params=params, build=build, sizes=sizes, mates=mates, role=role)


CATALOG = dict(fastener_family(*family) for family in FASTENER_FAMILIES)

# ------------------------------------------------------------------ heat-set inserts
_insert_types = [("McMaster-Carr", "McMaster-Carr spec"), ("Hilitchi", "Hilitchi kit"), ("AE-SamZhihui", "AE-SamZhihui")]
CATALOG["std_heat_set_insert"] = dict(
    title="Heat-set threaded insert", category="Threaded inserts", color=BRASS, metallic=.45, density=8500,
    summary="Knurled brass insert melted into 3D prints (M3 standard length by default); 119 listed sizes",
    imports="from bd_warehouse.fastener import HeatSetNut\n",
    params=[("standard", "Standard: " + " · ".join(f"{i} {label}" for i, (_, label) in enumerate(_insert_types)), 0, 0, 2, "count"),
            ("bore_diameter", "Thread size", 3, 1.4, 10, "mm"), ("height", "Insert length", 5.7, 1.5, 15, "mm")],
    build=f"""TYPES={[t for t, _ in _insert_types]!r}
ROWS={[HEAT_SET[t] for t, _ in _insert_types]!r}
i=min(2,int(round(p['standard'])))
size=min(ROWS[i],key=lambda r:abs(r[1]-p['bore_diameter'])*10+abs(r[2]-p['height']))[0]
return on_floor(HeatSetNut(size,TYPES[i],simple=True))""",
    sizes=[(f"{size_label(s)} × {length:g}" + (" short" if "Short" in s else ""), dict(standard=i, bore_diameter=d, height=length))
           for i, (t, _) in enumerate(_insert_types[:2]) for s, d, length, od in HEAT_SET[t]],
    mates="Pressed with a soldering iron into a printed hole of about its outside diameter; then takes a screw of its thread size")

# ------------------------------------------------------------------ bearings
DESIGNATIONS = {
    (3, 10, 4): "623", (4, 13, 5): "624", (5, 16, 5): "625", (6, 19, 6): "626", (7, 22, 7): "627", (8, 22, 7): "608", (9, 24, 7): "609",
    (10, 26, 8): "6000", (10, 30, 9): "6200", (10, 35, 11): "6300", (5, 13, 4): "695", (6, 13, 5): "686", (6, 15, 5): "696", (7, 14, 5): "687",
    (7, 17, 5): "697", (8, 16, 5): "688", (8, 19, 6): "698", (9, 17, 5): "689", (9, 20, 6): "699", (10, 22, 6): "6900", (10, 19, 5): "6800",
    (5, 11, 5): "685", (4, 9, 4): "684", (4, 11, 4): "694", (8, 24, 8): "629? 8×24×8",
}
ANGULAR = {(10, 30, 9): "7200", (12, 32, 10): "7201", (12, 37, 12): "7301", (15, 35, 11): "7202", (15, 42, 13): "7302", (17, 40, 12): "7203",
           (17, 47, 14): "7303", (20, 52, 15): "7304", (25, 62, 17): "7305"}
CYLINDRICAL = {(15, 35, 11): "NU202", (17, 40, 12): "NU203", (17, 40, 16): "NU2203", (17, 47, 14): "NU303", (20, 47, 14): "NU204", (20, 47, 18): "NU2204",
               (20, 52, 15): "NU304", (20, 52, 21): "NU2304", (25, 52, 15): "NU205"}
TAPERED = {(15, 42, 14.25): "30302", (17, 40, 13.25): "30203", (17, 47, 15.25): "30303", (20, 47, 15.25): "30204", (20, 52, 16.25): "30304",
           (20, 52, 22.25): "32304", (20, 42, 15): "32004", (25, 47, 15): "32005", (25, 52, 16.25): "30205", (25, 52, 19.25): "32205",
           (25, 62, 18.25): "30305", (25, 62, 25.25): "32305", (30, 55, 17): "32006", (30, 62, 17.25): "30206", (30, 62, 21.25): "32206",
           (30, 72, 20.75): "30306", (30, 72, 28.75): "32306"}


def bearing_family(kind, cls, title, category, summary, names, caps=None):
    rows = BEARINGS[cls]
    default = next((r for r in rows if (r[2], r[3], r[4]) == (8, 22, 7)), rows[len(rows) // 2])
    sizes = []
    for t, s, bore, od, width in rows:
        key = (int(bore) if bore == int(bore) else bore, int(od) if od == int(od) else od, int(width) if width == int(width) else width)
        name = names.get(key, "")
        name = "" if "?" in name else name
        dims = f"{bore:g}×{od:g}×{width:g}"
        sizes.append((f"{name} · {dims}" if name else dims, dict(inner_diameter=bore, diameter=od, height=width)))
    cap = caps or RUBBER
    return kind, dict(
        title=title, category=category, color=STEEL, metallic=.5, density=7850, multi=True,
        summary=summary + f"; {len(rows)} listed sizes, snapped to the nearest bore × OD × width",
        imports=f"from bd_warehouse.bearing import {cls}\n",
        params=[("inner_diameter", "Bore", default[2], min(r[2] for r in rows), max(r[2] for r in rows), "mm"),
                ("diameter", "Outside diameter", default[3], min(r[3] for r in rows), max(r[3] for r in rows), "mm"),
                ("height", "Width", default[4], min(r[4] for r in rows), max(r[4] for r in rows), "mm")],
        build=f"""ROWS={[(r[0], r[1], r[2], r[3], r[4]) for r in rows]!r}
best=min(ROWS,key=lambda r:(r[2]-p['inner_diameter'])**2+(r[3]-p['diameter'])**2+(r[4]-p['height'])**2)
b=on_floor({cls}(best[1],best[0]))
for c in b.children:
    c.color=Color(*({STEEL!r} if 'Race' in c.label else {cap!r} if c.label=='Cap' else {CHROME!r}))
return b""",
        sizes=sizes, mates="Outside diameter presses into a housing bore of the same size; the bore takes a shaft of its size (Revolute mate)")


for _family in [
    ("std_deep_groove_ball_bearing", "SingleRowDeepGrooveBallBearing", "Deep groove ball bearing (open)", "Ball bearings",
     "The everyday radial ball bearing (608 skate bearing by default)", DESIGNATIONS),
    ("std_sealed_ball_bearing", "SingleRowCappedDeepGrooveBallBearing", "Sealed ball bearing (2RS)", "Ball bearings",
     "Deep groove bearing with rubber seals both sides", DESIGNATIONS),
    ("std_angular_contact_bearing", "SingleRowAngularContactBallBearing", "Angular contact ball bearing", "Ball bearings",
     "Takes combined radial and one-way axial load; fit in pairs for spindles and ball screws", ANGULAR),
    ("std_cylindrical_roller_bearing", "SingleRowCylindricalRollerBearing", "Cylindrical roller bearing", "Roller bearings",
     "High radial capacity, no axial load", CYLINDRICAL),
    ("std_tapered_roller_bearing", "SingleRowTaperedRollerBearing", "Tapered roller bearing", "Roller bearings",
     "Heavy radial plus one-way axial load (wheel hubs, gearboxes); fit in opposed pairs", TAPERED),
]:
    _kind, _spec = bearing_family(*_family, caps=(.75, .12, .10) if "Capped" in _family[1] else None)
    CATALOG[_kind] = _spec

# ------------------------------------------------------------------ chains & sprockets
# ANSI / ISO roller chain: pitch, roller diameter, inner width (mm)
CHAINS = [("ANSI 25", 6.35, 3.30, 3.18), ("ANSI 35", 9.525, 5.08, 4.77), ("ANSI 40", 12.7, 7.92, 7.85), ("ANSI 41", 12.7, 7.77, 6.38),
          ("ANSI 50", 15.875, 10.16, 9.40), ("ANSI 60", 19.05, 11.91, 12.57), ("ISO 04B", 6.0, 4.0, 2.8), ("ISO 05B", 8.0, 5.0, 3.0),
          ("ISO 06B", 9.525, 6.35, 5.72), ("ISO 08B", 12.7, 8.51, 7.75)]
CATALOG["std_sprocket"] = dict(
    title="Roller chain sprocket", category="Chains & sprockets", color=(.42, .43, .46), metallic=.4, density=7850,
    summary="Plate sprocket for roller chain (ANSI 25, 16 T by default); ANSI and ISO chain sizes",
    imports="from bd_warehouse.sprocket import Sprocket\n",
    params=[("teeth", "Teeth", 16, 6, 120, "count"), ("chain_pitch", "Chain pitch", 6.35, 4, 40, "mm"), ("roller_diameter", "Chain roller diameter", 3.3, 2, 25, "mm"),
            ("height", "Thickness", 2.8, 1, 30, "mm"), ("bore_diameter", "Bore", 6, 1, 150, "mm")],
    build="""return on_floor(Sprocket(int(round(p['teeth'])),chain_pitch=p['chain_pitch'],roller_diameter=p['roller_diameter'],clearance=.05,thickness=p['height'],bore_diameter=p['bore_diameter']))""",
    sizes=[(f"{name} · {z}T", dict(teeth=z, chain_pitch=pitch, roller_diameter=roller, height=round(width * .9, 2), bore_diameter=round(max(4, min(25, pitch * z * .08)), 1)))
           for name, pitch, roller, width in CHAINS for z in (9, 12, 18, 30)],
    mates="Runs roller chain of the same pitch and roller diameter (e.g. ANSI 25 = 6.35 mm pitch); bore takes a shaft of its size; ratio = driven teeth ÷ driver teeth")
CATALOG["std_double_sprocket"] = dict(
    title="Double sprocket", category="Chains & sprockets", color=(.42, .43, .46), metallic=.4, density=7850,
    summary="Two sprockets on one hub for chaining two drives (ANSI 25, 16 T + 16 T)",
    imports="from bd_warehouse.sprocket import Sprocket\n",
    params=[("teeth", "Teeth", 16, 6, 120, "count"), ("chain_pitch", "Chain pitch", 6.35, 4, 40, "mm"), ("roller_diameter", "Chain roller diameter", 3.3, 2, 25, "mm"),
            ("height", "Plate thickness", 2.8, 1, 30, "mm"), ("gap", "Gap between plates", 3, 1, 40, "mm"), ("bore_diameter", "Bore", 6, 1, 150, "mm")],
    build="""s=on_floor(Sprocket(int(round(p['teeth'])),chain_pitch=p['chain_pitch'],roller_diameter=p['roller_diameter'],clearance=.05,thickness=p['height'],bore_diameter=p['bore_diameter']))
hub=tube(p['bore_diameter']+max(6,p['chain_pitch']),p['bore_diameter'],p['gap'],p['height'])
return s+hub+Pos(0,0,p['height']+p['gap'])*s""",
    sizes=[(f"{name} · {z}T ×2", dict(teeth=z, chain_pitch=pitch, roller_diameter=roller, height=round(width * .9, 2), gap=round(width * .8, 1), bore_diameter=round(max(4, min(25, pitch * z * .08)), 1)))
           for name, pitch, roller, width in CHAINS[:6] for z in (12, 18)],
    mates="Both plates run chain of their pitch; the two chains turn together")
CATALOG["std_roller_chain"] = dict(
    title="Roller chain (straight run)", category="Chains & sprockets", color=(.30, .31, .33), metallic=.45, density=7850, multi=True,
    summary="Straight length of roller chain lying along Y, rollers upright (ANSI 25, 20 pitches by default)",
    params=[("chain_pitch", "Pitch", 6.35, 4, 40, "mm"), ("roller_diameter", "Roller diameter", 3.3, 2, 25, "mm"), ("width", "Inner width", 3.18, 2, 30, "mm"),
            ("links", "Pitches", 20, 2, 120, "count")],
    build="""P=p['chain_pitch']; d=p['roller_diameter']; w=p['width']; n=int(round(p['links'])); t=max(.6,P*.12); hgt=d*1.5
plate=extrude(SlotCenterToCenter(P,hgt),amount=t)
parts=[]
for i in range(n+1):
    y=(i-n/2)*P
    parts.append(paint(Pos(0,y,0)*cyl(d,w,2*t),{steel},'roller'))
    parts.append(paint(Pos(0,y,0)*cyl(d*.55,w+4*t),{chrome},'pin'))
for i in range(n):
    y=(i+.5-n/2)*P
    z0,z1=(t,2*t+w) if i%2==0 else (0,3*t+w)
    for z in (z0,z1):
        parts.append(paint(Pos(0,y,z)*Rot(0,0,90)*plate,{dark},'plate'))
return Compound(children=parts)""".format(steel=STEEL, chrome=CHROME, dark=(.22, .23, .25)),
    sizes=[(f"{name} × {n}", dict(chain_pitch=pitch, roller_diameter=roller, width=width, links=n)) for name, pitch, roller, width in CHAINS for n in (20,)],
    mates="Wraps sprockets of the same pitch and roller diameter")

# ------------------------------------------------------------------ pipe & fittings
# NPS: outside diameter, schedule 40 wall, schedule 80 wall (ASME B36.10, mm)
NPS = [("1/8", 10.3, 1.73, 2.41), ("1/4", 13.7, 2.24, 3.02), ("3/8", 17.1, 2.31, 3.20), ("1/2", 21.3, 2.77, 3.73), ("3/4", 26.7, 2.87, 3.91),
       ("1", 33.4, 3.38, 4.55), ("1-1/4", 42.2, 3.56, 4.85), ("1-1/2", 48.3, 3.68, 5.08), ("2", 60.3, 3.91, 5.54), ("2-1/2", 73.0, 5.16, 7.01),
       ("3", 88.9, 5.49, 7.62), ("4", 114.3, 6.02, 8.56), ("6", 168.3, 7.11, 10.97)]
COPPER_L = [("1/4", 9.525, .762), ("3/8", 12.7, .889), ("1/2", 15.875, 1.016), ("3/4", 22.225, 1.143), ("1", 28.575, 1.27), ("1-1/4", 34.925, 1.397), ("1-1/2", 41.275, 1.524), ("2", 53.975, 1.778)]


def pipe_family(kind, title, color, metallic, density, summary, sizes, mates):
    return kind, dict(title=title, category="Pipe & fittings", color=color, metallic=metallic, density=density, summary=summary,
                      params=[("diameter", "Outside diameter", 21.3, 3, 600, "mm"), ("inner_diameter", "Inside diameter", 15.8, 1, 590, "mm"),
                              ("height", "Length", 300, 5, 6000, "mm")],
                      build="return tube(p['diameter'],p['inner_diameter'],p['height'])", sizes=sizes, mates=mates)


for _kind, _spec in [
    pipe_family("std_steel_pipe", "Steel pipe (galvanised)", GALVANISED, .4, 7850, "NPS ½\" schedule 40 by default; ASME B36.10 sizes",
                [(f"NPS {n}\" sch {s}", dict(diameter=od, inner_diameter=round(od - 2 * (w40 if s == 40 else w80), 2), height=300))
                 for n, od, w40, w80 in NPS for s in (40, 80)], "Fits socket fittings and slip-on flanges of its outside diameter"),
    pipe_family("std_pvc_pipe", "PVC pipe", PVC_WHITE, 0, 1400, "Schedule 40 PVC on NPS outside diameters (½\" by default)",
                [(f"{n}\" sch 40", dict(diameter=od, inner_diameter=round(od - 2 * w40, 2), height=300)) for n, od, w40, _ in NPS[2:]],
                "Solvent-welds into PVC socket fittings of its outside diameter"),
    pipe_family("std_copper_tube", "Copper tube (type L)", COPPER, .55, 8940, "ASTM B88 type L water tube (½\" nominal by default)",
                [(f"{n}\" type L", dict(diameter=od, inner_diameter=round(od - 2 * w, 3), height=300)) for n, od, w in COPPER_L],
                "Solders into copper sweat fittings of its outside diameter"),
]:
    _spec["params"][0] = ("diameter", "Outside diameter", _spec["sizes"][0][1]["diameter"] if _kind == "std_copper_tube" else 21.3, 3, 600, "mm")
    _spec["params"][1] = ("inner_diameter", "Inside diameter", _spec["sizes"][0][1]["inner_diameter"] if _kind == "std_copper_tube" else 15.76, 1, 590, "mm")
    CATALOG[_kind] = _spec

FITTING_PARAMS = [("inner_diameter", "Socket bore (pipe OD)", 21.3, 3, 600, "mm"), ("wall", "Wall", 3, 1, 40, "mm"), ("socket_length", "Socket depth", 16, 3, 200, "mm")]


def fitting_sizes(extra=None):
    out = []
    for n, od, w40, _ in NPS[2:12]:
        values = dict(inner_diameter=od, wall=round(max(2, w40 * 1.1), 1), socket_length=round(max(10, od * .75), 1))
        values.update((extra or {}).get(n, {}) if extra else {})
        out.append((f"{n}\"", values))
    return out


FITTING_HELPERS = '''
def socket_ring(od_pipe, wall, length):
    return tube(od_pipe + 2 * wall, od_pipe, length)
def bore_of(p):
    return p['inner_diameter'] - 2 * max(1.0, p['wall'] * .8)
'''
FITTINGS = {
    "std_elbow_90": ("90° elbow", "Turns the run 90° (long radius), sockets both ends", """D=p['inner_diameter']; w=p['wall']; L=p['socket_length']; R=1.5*D; o=D/2+w; b=bore_of(p)/2
path=CenterArc((0,0),R,0,{angle})
sec=Plane(origin=path@0,z_dir=path%0)*(Circle(o)-Circle(b))
body=sweep(sec,path)
for point,direction in ((path@0,-(path%0)),(path@1,path%1)):
    body=body+Plane(origin=point,z_dir=direction)*(Cylinder(o,L,align=(Align.CENTER,Align.CENTER,Align.MIN))-Cylinder(D/2,L,align=(Align.CENTER,Align.CENTER,Align.MIN)))
return on_floor(body)"""),
    "std_elbow_45": ("45° elbow", "Turns the run 45°, sockets both ends", None),
    "std_tee": ("Tee", "Equal tee: a branch at 90° from the middle of the run", """D=p['inner_diameter']; w=p['wall']; L=p['socket_length']; o=D/2+w; b=bore_of(p)/2; run=2*L+D
main=Rot(0,90,0)*Cylinder(o,run)
branch=Rot(-90,0,0)*Cylinder(o,run/2,align=(Align.CENTER,Align.CENTER,Align.MIN))
body=main+branch
body=body-Rot(0,90,0)*Cylinder(b,run+2)-Rot(-90,0,0)*Cylinder(b,run/2+1,align=(Align.CENTER,Align.CENTER,Align.MIN))
for x in (-1,1):
    body=body-Pos(x*(run/2-L/2),0,0)*Rot(0,90,0)*Cylinder(D/2,L+.01)
body=body-Pos(0,run/2-L/2,0)*Rot(90,0,0)*Cylinder(D/2,L+.01)
return on_floor(body)"""),
    "std_cross": ("Cross", "Four-way equal cross", """D=p['inner_diameter']; w=p['wall']; L=p['socket_length']; o=D/2+w; b=bore_of(p)/2; run=2*L+D
body=Rot(0,90,0)*Cylinder(o,run)+Rot(90,0,0)*Cylinder(o,run)
body=body-Rot(0,90,0)*Cylinder(b,run+2)-Rot(90,0,0)*Cylinder(b,run+2)
for x in (-1,1):
    body=body-Pos(x*(run/2-L/2),0,0)*Rot(0,90,0)*Cylinder(D/2,L+.01)-Pos(0,x*(run/2-L/2),0)*Rot(90,0,0)*Cylinder(D/2,L+.01)
return on_floor(body)"""),
    "std_coupling": ("Coupling", "Joins two pipes end to end, with a centre stop", """D=p['inner_diameter']; w=p['wall']; L=p['socket_length']; stop=max(2,w)
body=cyl(D+2*w,2*L+stop)-cyl(bore_of(p),2*L+stop+2,-1)-cyl(D,L)-cyl(D,L+1,L+stop)
return body"""),
    "std_reducer": ("Reducer", "Concentric reducer from the socket size down to the outlet size", """D=p['inner_diameter']; d=p['outlet_diameter']; w=p['wall']; L=p['socket_length']; cone=max(D-d,6)
outer=cyl(D+2*w,L)+loft([Pos(0,0,L)*Circle(D/2+w),Pos(0,0,L+cone)*Circle(d/2+w)])+cyl(d+2*w,L*.8,L+cone)
inner=cyl(D,L+.01)+loft([Pos(0,0,L)*Circle(bore_of(p)/2),Pos(0,0,L+cone)*Circle(max(1,d/2-w*.8))])+cyl(d,L*.8+.01,L+cone)
return outer-inner"""),
    "std_end_cap": ("End cap", "Closes a pipe end", """D=p['inner_diameter']; w=p['wall']; L=p['socket_length']
return cyl(D+2*w,L+w)-cyl(D,L,w)"""),
    "std_ball_valve": ("Ball valve", "Quarter-turn shut-off with a lever handle", """D=p['inner_diameter']; w=p['wall']; L=p['socket_length']; o=D/2+w
body=cyl(2*o,2*L+D*1.2)+Pos(0,0,L+D*.6)*Sphere(o*1.25)
body=body-cyl(D,L)-cyl(D,L+1,L+D*1.2)-cyl(bore_of(p)*.8,2*L+D*1.2+2,-1)
stem=Pos(0,0,L+D*.6)*Rot(90,0,0)*Cylinder(max(2,D*.12),o*1.25+D*.5,align=(Align.CENTER,Align.CENTER,Align.MIN))
lever=Pos(0,o*1.25+D*.5,L+D*.6)*Box(D*.35,max(3,w),D*3,align=(Align.CENTER,Align.MIN,Align.MIN))
return Compound(children=[paint(body,{brass},'body'),paint(stem,{steel},'stem'),paint(lever,{red},'lever')])""".format(brass=BRASS, steel=STEEL, red=VALVE_RED)),
}
for _kind, (_title, _summary, _build) in FITTINGS.items():
    if _kind == "std_elbow_45":
        _build = FITTINGS["std_elbow_90"][2]
    params = list(FITTING_PARAMS)
    sizes = fitting_sizes()
    if _kind == "std_reducer":
        params.append(("outlet_diameter", "Outlet bore (smaller pipe OD)", 13.7, 3, 590, "mm"))
        sizes = [(f"{NPS[i][0]}\" × {NPS[i - 1][0]}\"", dict(inner_diameter=NPS[i][1], outlet_diameter=NPS[i - 1][1], wall=round(max(2, NPS[i][2] * 1.1), 1),
                                                            socket_length=round(max(10, NPS[i][1] * .75), 1))) for i in range(3, 12)]
    CATALOG[_kind] = dict(title=_title, category="Pipe & fittings", color=BRASS if _kind == "std_ball_valve" else PVC_GREY, metallic=.4 if _kind == "std_ball_valve" else 0,
                          density=8500 if _kind == "std_ball_valve" else 1400, multi=_kind == "std_ball_valve",
                          summary=_summary + " (½\" pipe by default; socket bores on NPS outside diameters)", params=params,
                          build=_build.replace("{angle}", "45" if _kind == "std_elbow_45" else "90"), sizes=sizes,
                          helpers=HELPERS + FITTING_HELPERS,
                          mates="Pipe of the socket bore's outside diameter slides into each socket")

# bd_warehouse 0.2.0 carries ASME B16.5 tables for class 150 (NPS 1-12") and class 300 (NPS 1/2-12");
# socket-weld flanges only in class 300, NPS 1/2-3". validate() refuses the combinations it has no table for.
FLANGE_NPS = ["1/2", "3/4", "1", "1 1/4", "1 1/2", "2", "2 1/2", "3", "4", "5", "6", "8", "10", "12"]
FLANGE_CLASSES = [150, 300]
FLANGE_MIN_150 = FLANGE_NPS.index("1")
SOCKET_WELD_MAX = FLANGE_NPS.index("3")
FLANGES = {}
for _kind, _cls, _title, _summary in [
    ("std_slip_on_flange", "SlipOnFlange", "Slip-on flange", "Slides over the pipe and is welded"),
    ("std_weld_neck_flange", "WeldNeckFlange", "Weld neck flange", "Tapered hub butt-welded to the pipe"),
    ("std_blind_flange", "BlindFlange", "Blind flange", "Closes a flanged pipe end"),
    ("std_lapped_flange", "LappedFlange", "Lap joint flange", "Loose flange over a stub end; rotates for bolt alignment"),
    ("std_socket_weld_flange", "SocketWeldFlange", "Socket weld flange", "Pipe seats in a socket and is fillet-welded"),
]:
    _socket = _kind == "std_socket_weld_flange"
    _top = SOCKET_WELD_MAX if _socket else len(FLANGE_NPS) - 1
    _names = FLANGE_NPS[:_top + 1]
    _params = [("nps", "NPS: " + " · ".join(f"{i} {n}\"" for i, n in enumerate(_names)), 5, 0, _top, "count")]
    if not _socket:
        _params.append(("flange_class", "Pressure class: 0 = 150 · 1 = 300", 0, 0, 1, "count"))
    _class = "300" if _socket else "CLASSES[int(round(p['flange_class']))]"
    FLANGES[_kind] = dict(
        title=_title, category="Pipe & fittings", color=FORGED, metallic=.35, density=7850,
        summary=(f"{_summary}; ASME B16.5 class 300, NPS ½–3\" (2\" by default)" if _socket else
                 f"{_summary}; ASME B16.5, class 150 (NPS 1–12\") or class 300 (NPS ½–12\"); 2\" class 150 by default"),
        imports=f"from bd_warehouse.flange import {_cls}\n",
        params=_params,
        build=f"""NPS={_names!r}
CLASSES={FLANGE_CLASSES!r}
return on_floor({_cls}(NPS[int(round(p['nps']))],{_class}))""",
        sizes=([(f"{n}\" class 300", dict(nps=i)) for i, n in enumerate(_names)] if _socket else
               [(f"{n}\" class {c}", dict(nps=i, flange_class=j)) for i, n in enumerate(_names) for j, c in enumerate(FLANGE_CLASSES)
                if (j == 0 and i >= FLANGE_MIN_150) or (j == 1 and (i < FLANGE_MIN_150 or n in ("2", "4", "6")))]),
        mates="Bolts to a flange of the same NPS and pressure class; welds to pipe of that NPS")
CATALOG.update(FLANGES)

# ------------------------------------------------------------------ OpenBuilds motion system
RAILS = ["20x20", "20x40", "20x60", "20x80", "40x40"]
SPACERS = [("3mm", 3), ("1/8in", 3.175), ("6mm", 6), ("1/4in", 6.35), ("9mm", 9), ("10mm", 10), ("13.2mm", 13.2), ("20mm", 20), ("35mm", 35), ("1-1/2in", 38.1), ("40mm", 40)]
OPENBUILDS = {
    "std_vslot_rail": dict(title="V-slot linear rail", category="Extrusions & profiles", color=ANODISED_SILVER, metallic=.3, density=2700,
        summary="OpenBuilds V-slot aluminium extrusion (20 × 20, 500 mm by default); 20×20 to 40×40",
        imports="from bd_warehouse.open_builds import VSlotLinearRail\n",
        params=[("profile", "Profile: " + " · ".join(f"{i} {r.replace('x', '×')}" for i, r in enumerate(RAILS)), 0, 0, 4, "count"), ("height", "Length", 500, 10, 3000, "mm")],
        build=f"RAILS={RAILS!r}\nreturn on_floor(VSlotLinearRail(RAILS[int(round(p['profile']))],p['height']))",
        sizes=[(f"{r.replace('x', '×')} × {L}", dict(profile=i, height=L)) for i, r in enumerate(RAILS) for L in (250, 500, 1000)],
        mates="V-wheels ride the V grooves; M5 T-nuts and low-profile screws mount plates in the slots; M5 tapped ends"),
    "std_cbeam_rail": dict(title="C-beam linear rail", category="Extrusions & profiles", color=ANODISED_SILVER, metallic=.3, density=2700,
        summary="OpenBuilds C-beam (40 × 80) for lead-screw driven axes (500 mm by default)",
        imports="from bd_warehouse.open_builds import CBeamLinearRail\n",
        params=[("height", "Length", 500, 10, 3000, "mm")], build="return on_floor(CBeamLinearRail(p['height']))",
        sizes=[(f"× {L}", dict(height=L)) for L in (250, 500, 1000, 1500)],
        mates="C-beam gantry plates with V-wheels ride it; a lead screw runs inside the C"),
    "std_vwheel": dict(title="Xtreme V-wheel", category="Linear motion", color=DELRIN_BLACK, metallic=0, density=1200,
        summary="OpenBuilds solid V-wheel that rides V-slot rails (bearings not shown)",
        imports="from bd_warehouse.open_builds import XtremeSolidVWheel\n", params=[], build="return on_floor(XtremeSolidVWheel())",
        mates="Rides the V groove of V-slot and C-beam rails; two 625 bearings on an M5 screw"),
    "std_lead_screw_8mm": dict(title="8 mm ACME lead screw", category="Linear motion", color=STAINLESS, metallic=.5, density=7900,
        summary="Tr8 metric lead screw (OpenBuilds; 300 mm by default)",
        imports="from bd_warehouse.open_builds import MetricLeadScrew\n",
        params=[("height", "Length", 300, 20, 500, "mm")], build="return on_floor(MetricLeadScrew(p['height']))",
        sizes=[(f"× {L}", dict(height=L)) for L in (150, 250, 300, 400, 500)],
        mates="Runs in an 8 mm anti-backlash nut block; couples to a NEMA motor with an 8 mm flexible coupler"),
    "std_antibacklash_nut_block": dict(title="Anti-backlash nut block (8 mm ACME)", category="Linear motion", color=DELRIN_BLACK, metallic=0, density=1410,
        summary="OpenBuilds Delrin nut block for 8 mm lead screws", imports="from bd_warehouse.open_builds import AcmeAntiBacklashNutBlock8mm\n",
        params=[], build="return on_floor(AcmeAntiBacklashNutBlock8mm())", mates="Runs on an 8 mm ACME lead screw; bolts to a gantry plate"),
    "std_cbeam_gantry_plate": dict(title="C-beam gantry plate", category="Brackets & plates", color=ANODISED_SILVER, metallic=.3, density=2700,
        summary="OpenBuilds gantry plate for C-beam carriages", imports="from bd_warehouse.open_builds import CBeamGantryPlate\n",
        params=[], build="return on_floor(CBeamGantryPlate())", mates="Carries V-wheels on eccentric and plain spacers to ride a C-beam"),
    "std_flexible_coupler": dict(title="Flexible shaft coupler", category="Shafts & couplings", color=ANODISED_SILVER, metallic=.3, density=2700,
        summary="Helical-beam coupler joining a motor shaft to a lead screw (8 mm bore by default)",
        imports="from bd_warehouse.open_builds import FlexibleCoupler\n",
        params=[("bore_diameter", "Bore: 8 mm or 6.35 mm (1/4\")", 8, 6.35, 8, "mm")],
        build="return on_floor(FlexibleCoupler('8mm' if p['bore_diameter']>7.2 else '1/4in'))",
        sizes=[("8 mm", dict(bore_diameter=8)), ("1/4\"", dict(bore_diameter=6.35))], mates="Clamps shafts of its bore size"),
    "std_lock_collar": dict(title="Lock collar", category="Shafts & couplings", color=BLACK_OXIDE, metallic=.3, density=7850, multi=True,
        summary="Set-screw shaft collar (OpenBuilds; 8 mm by default)", imports="from bd_warehouse.open_builds import LockCollar\n",
        params=[("bore_diameter", "Bore: 5, 6.35 or 8 mm", 8, 5, 8, "mm")],
        build="d=p['bore_diameter']\nreturn on_floor(LockCollar('5mm' if d<5.7 else '1/4in' if d<7.2 else '8mm'))",
        sizes=[("5 mm", dict(bore_diameter=5)), ("1/4\"", dict(bore_diameter=6.35)), ("8 mm", dict(bore_diameter=8))], mates="Locks onto a shaft of its bore size"),
    "std_aluminium_spacer": dict(title="Aluminium spacer", category="Standoffs & spacers", color=ANODISED_SILVER, metallic=.3, density=2700,
        summary="OpenBuilds round spacer for M5 screws (6 mm by default)", imports="from bd_warehouse.open_builds import AluminumSpacer\n",
        params=[("height", "Length", 6, 3, 40, "mm")],
        build=f"ROWS={SPACERS!r}\nreturn on_floor(AluminumSpacer(min(ROWS,key=lambda r:abs(r[1]-p['height']))[0]))",
        sizes=[(label.replace("in", "\""), dict(height=value)) for label, value in SPACERS], mates="Slides over an M5 screw"),
    "std_eccentric_spacer": dict(title="Eccentric spacer", category="Standoffs & spacers", color=ANODISED_SILVER, metallic=.3, density=2700,
        summary="Off-centre spacer that adjusts V-wheel preload (6 mm by default)", imports="from bd_warehouse.open_builds import EccentricSpacer\n",
        params=[("height", "Cam height: 6 mm or 6.35 mm", 6, 6, 6.35, "mm")],
        build="return on_floor(EccentricSpacer('6mm' if p['height']<6.2 else '1/4in'))",
        sizes=[("6 mm", dict(height=6)), ("1/4\"", dict(height=6.35))], mates="Fits a 7.1 mm plate hole and an M5 screw; turn it to tension V-wheels"),
    "std_spacer_block": dict(title="Spacer block", category="Standoffs & spacers", color=DELRIN_BLACK, metallic=0, density=1410,
        summary="OpenBuilds spacer block for lead-screw nut mounts", imports="from bd_warehouse.open_builds import SpacerBlock\n",
        params=[], build="return on_floor(SpacerBlock())", mates="Bolts between gantry plates with M5 screws"),
    "std_shim_washer": dict(title="Precision shim washer", category="Washers", color=STAINLESS, metallic=.45, density=7900,
        summary="Thin shims for wheels and bearings (10 × 5 × 1 by default)", imports="from bd_warehouse.open_builds import ShimWasher\n",
        params=[("standard", "Type: 0 10×5×1 · 1 12×8×1 · 2 mini V-wheel · 3 slot · 4 flat", 0, 0, 4, "count")],
        build="TYPES=['10x5x1','12x8x1','MiniVWheel','SlotWasher','FlatWasher']\nreturn on_floor(ShimWasher(TYPES[int(round(p['standard']))]))",
        sizes=[(label, dict(standard=i)) for i, label in enumerate(["10×5×1", "12×8×1", "Mini V-wheel", "Slot", "Flat"])], mates="Sits between a bearing and a plate on its bore size"),
    "std_openbuilds_stepper": dict(title="NEMA stepper (OpenBuilds)", category="Stepper motors", color=BLACK, metallic=.2, density=3900, multi=True,
        summary="NEMA 17 / 23 / 23 high-torque stepper with its shaft up (NEMA 17 by default)", imports="from bd_warehouse.open_builds import StepperMotor\n",
        params=[("standard", "Frame: 0 NEMA 17 · 1 NEMA 23 · 2 NEMA 23 high torque", 0, 0, 2, "count")],
        build="TYPES=['Nema17','Nema23','Nema23HighTorque']\nreturn on_floor(StepperMotor(TYPES[int(round(p['standard']))]))",
        sizes=[("NEMA 17", dict(standard=0)), ("NEMA 23", dict(standard=1)), ("NEMA 23 HT", dict(standard=2))],
        mates="5 mm (NEMA 17) or 6.35 mm (NEMA 23) shaft fits couplers and pulleys of that bore; face bolts to a NEMA mount"),
}
CATALOG.update(OPENBUILDS)


def validate(kind, v):
    spec = CATALOG[kind]
    role = spec.get("role")
    if "standard" in v and v["standard"] != int(v["standard"]):
        raise ValueError("Choose a whole-number standard")
    if role in ("screw", "set") and v["height"] < max(1.5, .6 * v["thread_diameter"]):
        raise ValueError(f"Length must be at least {max(1.5, .6 * v['thread_diameter']):.1f} mm for this thread size")
    if role == "flush" and v["height"] < 1.6 * v["thread_diameter"] + 1:
        raise ValueError(f"A countersunk screw must be at least {1.6 * v['thread_diameter'] + 1:.1f} mm long overall")
    if kind in ("std_sprocket", "std_double_sprocket"):
        from math import pi, sin
        z = v["teeth"]
        if z != int(z):
            raise ValueError("Teeth must be a whole number")
        root = v["chain_pitch"] / sin(pi / z) - v["roller_diameter"]
        if v["bore_diameter"] > root * .7:
            raise ValueError(f"Bore must be at most {root * .7:.1f} mm to leave metal under the teeth")
        if v["roller_diameter"] >= v["chain_pitch"] * .85:
            raise ValueError("Roller diameter must be smaller than the pitch")
    if kind == "std_roller_chain" and (v["roller_diameter"] >= v["chain_pitch"] * .85 or v["links"] != int(v["links"])):
        raise ValueError("Roller must be smaller than the pitch and the pitch count whole")
    if kind in ("std_steel_pipe", "std_pvc_pipe", "std_copper_tube") and v["inner_diameter"] > v["diameter"] - .5:
        raise ValueError("Inside diameter must leave a wall of at least 0.25 mm")
    if kind == "std_reducer" and v["outlet_diameter"] >= v["inner_diameter"]:
        raise ValueError("The outlet must be smaller than the socket")
    if kind in FLANGES:
        if v["nps"] != int(v["nps"]) or v.get("flange_class", 1) != int(v.get("flange_class", 1)):
            raise ValueError("Choose a whole-number pipe size and pressure class")
        if v.get("flange_class", 1) == 0 and v["nps"] < FLANGE_MIN_150:
            raise ValueError("Class 150 flanges start at NPS 1\"; choose class 300 for ½\" and ¾\"")
    if kind in FITTINGS and v["inner_diameter"] - 2 * max(1.0, v["wall"] * .8) < 1:
        raise ValueError("Socket bore is too small for this wall")
