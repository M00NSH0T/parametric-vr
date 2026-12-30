"""Generic parametric mechanism and robotics components (exact CAD, mm, Z-up).

Each component is an ordinary editable model: its dimensions are parameters, and its
parameter names follow the contract the runtime uses to find pins and bores for mates
(``diameter`` = outer pin, ``bore_diameter`` / ``inner_diameter`` = bore, ``feature_N_*``
= vertical holes and bosses, ``opN_hole_*`` = placed cross holes, ``shaft_diameter`` +
``shaft_length`` = output shaft on top). Densities are chosen so that the solid gives a
typical real part's mass; they and any performance figures are labelled assumptions.
"""
from math import atan, pi, sqrt
from typing import Literal
from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, ConfigDict, Field
from . import store
from .executor import run_model_code, ExecutionError
from .schemas import ModelResponse, ParameterDef
from . import library_parts, library_standard, library_gears, library_mech, library_electro, library_inch, library_printable
from subprocess import TimeoutExpired
import base64

router = APIRouter(prefix="/components", tags=["Components"])

MIN = "align=(Align.CENTER, Align.CENTER, Align.MIN)"
# name, label, default, min, max, unit
CATALOG = {
    "wheel": dict(title="Wheel", category="Vehicle", summary="Tyre disc with hub recesses and a shaft bore (TT-motor size by default)",
        params=[("diameter","Outer diameter",65,10,400,"mm"),("width","Width",26,2,200,"mm"),("hub_diameter","Hub diameter",12,2,100,"mm"),
                ("bore_diameter","Shaft bore",5.4,.5,50,"mm"),("rim_thickness","Rim thickness",5,1,50,"mm"),("web_thickness","Web thickness",4,1,100,"mm")],
        build=f"""r=p['diameter']/2; w=p['width']; hub=p['hub_diameter']/2; inner=r-p['rim_thickness']
body=Cylinder(r,w,{MIN})
if inner>hub+.5 and p['web_thickness']<w:
    depth=(w-p['web_thickness'])/2
    ring=Cylinder(inner,depth,{MIN})-Cylinder(hub,depth,{MIN})
    body=body-ring-Pos(0,0,w-depth)*ring
return body-Cylinder(p['bore_diameter']/2,w,{MIN})"""),
    "propeller": dict(title="Propeller", category="Drone", summary="Two- to six-blade prop with pitched flat blades and a shaft bore (5 inch by default)",
        params=[("diameter","Diameter",127,20,800,"mm"),("pitch","Pitch",109,5,800,"mm"),("blades","Blades",2,2,6,"count"),
                ("hub_diameter","Hub diameter",12,4,80,"mm"),("hub_height","Hub height",7,2,40,"mm"),("bore_diameter","Shaft bore",5,1,20,"mm"),
                ("blade_width","Blade width",14,2,120,"mm"),("blade_thickness","Blade thickness",1.5,.4,10,"mm")],
        build=f"""R=p['diameter']/2; hub=p['hub_diameter']/2; hh=p['hub_height']; n=int(round(p['blades']))
angle=atan(p['pitch']/(2*pi*.75*R))*180/pi
L=R-hub*.6
blade=Pos(hub*.6+L/2,0,hh/2)*Rot(angle,0,0)*Box(L,p['blade_width'],p['blade_thickness'])
body=Cylinder(hub,hh,{MIN})
for i in range(n):
    body=body+Rot(0,0,360*i/n)*blade
return body-Cylinder(p['bore_diameter']/2,hh,{MIN})"""),
    "brushless_motor": dict(title="Brushless motor", category="Drone", summary="Outrunner bell with output shaft on top and a square M3 mount pattern (2207 size by default)",
        params=[("bell_diameter","Bell diameter",28,8,120,"mm"),("bell_height","Bell height",16,4,80,"mm"),("shaft_diameter","Shaft diameter",5,1,12,"mm"),
                ("shaft_length","Shaft length",12,2,40,"mm"),("mount_square","Mount hole square",16,4,80,"mm"),("mount_hole_diameter","Mount hole diameter",3,1,8,"mm")],
        build=f"""bd=p['bell_diameter']/2; bh=p['bell_height']
body=Cylinder(bd,bh,{MIN})+Pos(0,0,bh)*Cylinder(p['shaft_diameter']/2,p['shaft_length'],{MIN})
rm=p['mount_square']*sqrt(2)/2
for i in range(4):
    body=body-Rot(0,0,45+90*i)*Pos(rm,0,0)*Cylinder(p['mount_hole_diameter']/2,min(4,bh*.5),{MIN})
return body"""),
    "lipo_battery": dict(title="LiPo battery", category="Power", summary="Rounded pack; cells and capacity set its mass (4S 1500 mAh by default)",
        params=[("length","Length",72,10,300,"mm"),("width","Width",35,5,150,"mm"),("height","Height",36,3,150,"mm"),
                ("cells","Cells (S)",4,1,12,"count"),("capacity","Capacity mAh",1500,100,30000,"count")],
        build="""b=Box(p['length'],p['width'],p['height'],align=(Align.CENTER,Align.CENTER,Align.MIN))
return fillet(b.edges().filter_by(Axis.X),min(2,p['width']/4,p['height']/4))"""),
    "fc_stack": dict(title="Flight controller stack", category="Drone", summary="Two boards on standoffs with a square hole pattern (30.5 mm by default, 20 mm for mini stacks)",
        params=[("board_size","Board size",36,15,60,"mm"),("hole_spacing","Hole spacing",30.5,10,50,"mm"),("hole_diameter","Hole diameter",3.2,1.5,5,"mm"),
                ("board_thickness","Board thickness",1.6,.8,3,"mm"),("stack_height","Stack height",15,5,60,"mm")],
        build=f"""s=p['board_size']; t=p['board_thickness']; h=p['stack_height']; q=p['hole_spacing']/2; hd=p['hole_diameter']/2
board=Box(s,s,t,{MIN})
body=board+Pos(0,0,h-t)*board
for x in (-q,q):
    for y in (-q,q):
        body=body+Pos(x,y,0)*Cylinder(max(hd+1,2.5),h,{MIN})
for x in (-q,q):
    for y in (-q,q):
        body=body-Pos(x,y,0)*Cylinder(hd,h,{MIN})
return body"""),
    "crank_disk": dict(title="Crank disc", category="Mechanism", summary="Disc with a shaft bore and a crank pin at the throw radius",
        params=[("base_diameter","Disc diameter",40,10,300,"mm"),("base_height","Disc thickness",6,2,60,"mm"),("feature_1_diameter","Shaft bore",5,1,50,"mm"),
                ("feature_2_diameter","Crank pin diameter",4,1,40,"mm"),("feature_2_height","Crank pin length",10,2,80,"mm"),("feature_2_x","Crank throw (radius)",12,1,140,"mm")],
        build=f"""t=p['base_height']
body=Cylinder(p['base_diameter']/2,t,{MIN})-Cylinder(p['feature_1_diameter']/2,t,{MIN})
return body+Pos(p['feature_2_x'],0,t)*Cylinder(p['feature_2_diameter']/2,p['feature_2_height'],{MIN})"""),
    "connecting_rod": dict(title="Connecting rod", category="Mechanism", summary="Flat rod with big-end and small-end bores at a set centre distance",
        params=[("feature_2_x","Centre distance",40,5,500,"mm"),("feature_1_diameter","Big-end bore",4.2,1,60,"mm"),("feature_2_diameter","Small-end bore",3.2,1,60,"mm"),
                ("big_end_outer","Big-end outer diameter",10,3,100,"mm"),("small_end_outer","Small-end outer diameter",8,3,100,"mm"),
                ("beam_width","Beam width",5,1,80,"mm"),("thickness","Thickness",4,1,40,"mm")],
        build=f"""L=p['feature_2_x']; t=p['thickness']
body=Cylinder(p['big_end_outer']/2,t,{MIN})+Pos(L,0,0)*Cylinder(p['small_end_outer']/2,t,{MIN})+Pos(L/2,0,t/2)*Box(L,p['beam_width'],t)
return body-Cylinder(p['feature_1_diameter']/2,t,{MIN})-Pos(L,0,0)*Cylinder(p['feature_2_diameter']/2,t,{MIN})"""),
    "piston": dict(title="Piston", category="Mechanism", summary="Cylindrical piston with a cross wrist-pin bore",
        params=[("diameter","Diameter",20,3,300,"mm"),("height","Height",18,3,300,"mm"),("op1_hole_diameter","Wrist-pin bore",3.2,.5,100,"mm"),
                ("op1_hole_z","Wrist-pin height",8,.5,300,"mm"),
                # Cross-bore direction (horizontal). Published so mate detection and the
                # Holes page see the same placed hole the CAD drills (nz defaults to 1 there).
                ("op1_hole_nx","Wrist-pin direction X",1,-1,1,"count"),("op1_hole_ny","Wrist-pin direction Y",0,-1,1,"count"),
                ("op1_hole_nz","Wrist-pin direction Z",0,0,0,"count")],
        build="""base=Cylinder(p['diameter']/2,p['height'],align=(Align.CENTER,Align.CENTER,Align.MIN))
n=sqrt(p['op1_hole_nx']**2+p['op1_hole_ny']**2); nx,ny=p['op1_hole_nx']/n,p['op1_hole_ny']/n
return apply_operation(base,'hole',{'enabled':1,'x':p['diameter']/2*nx,'y':p['diameter']/2*ny,'z':p['op1_hole_z'],'nx':nx,'ny':ny,'nz':0,
    'diameter':p['op1_hole_diameter'],'depth':0,'count':1,'pattern_radius':0,'angle':0,'rounded':1})"""),
    "cylinder_block": dict(title="Air cylinder", category="Mechanism", summary="Tube closed at one end, for a piston; drill the air port with Holes & pins",
        params=[("outer_diameter","Outer diameter",30,5,400,"mm"),("inner_diameter","Bore",20.4,2,390,"mm"),("height","Length",60,5,800,"mm"),("end_thickness","End wall",6,1,100,"mm")],
        build=f"""od=p['outer_diameter']/2; t=p['end_thickness']
return Cylinder(od,p['height'],{MIN})-Pos(0,0,t)*Cylinder(min(p['inner_diameter']/2,od-.5),p['height']-t,{MIN})"""),
    "steering_axle": dict(title="Steering axle", category="Vehicle", summary="Servo-steered front axle: beam with a hub bore for the servo spline and raised stub axles for the wheels",
        # The stub axles are published as a mirrored face-placed pin (op1_boss_*), so pin
        # detection in the workbench finds both from the same numbers the CAD uses.
        params=[("op1_boss_x","Half track (upright outer face)",40,10,300,"mm"),("op1_boss_z","Stub axle height",22,3,200,"mm"),
                ("op1_boss_diameter","Stub axle diameter",5,1,30,"mm"),("op1_boss_height","Stub axle length",26,2,200,"mm"),
                ("beam_width","Beam width",12,3,80,"mm"),("beam_thickness","Beam thickness",5,1.5,40,"mm"),("upright_thickness","Upright thickness",5,1.5,40,"mm"),
                ("hub_diameter","Hub diameter",14,4,80,"mm"),("hub_height","Hub height",4,0,40,"mm"),("bore_diameter","Servo spline bore",5.1,1,30,"mm"),
                ("op1_boss_nx","Stub direction X",1,1,1,"count"),("op1_boss_ny","Stub direction Y",0,0,0,"count"),("op1_boss_nz","Stub direction Z",0,0,0,"count"),
                ("op1_boss_mirror","Stub on both sides",1,1,1,"count")],
        build=f"""s=p['op1_boss_x']; h=p['op1_boss_z']; d=p['op1_boss_diameter']; L=p['op1_boss_height']
t=p['beam_thickness']; w=p['beam_width']; u=p['upright_thickness']; hh=p['hub_height']
up=Box(u,w,h+d,{MIN})
body=Box(2*s,w,t,{MIN})+Pos(-s+u/2,0,0)*up+Pos(s-u/2,0,0)*up
body=body+Pos(s,0,h)*Rot(0,90,0)*Cylinder(d/2,L,{MIN})+Pos(-s,0,h)*Rot(0,-90,0)*Cylinder(d/2,L,{MIN})
if hh>0:
    body=body+Pos(0,0,t)*Cylinder(p['hub_diameter']/2,hh,{MIN})
return body-Cylinder(p['bore_diameter']/2,t+hh,{MIN})"""),
}
# Densities giving typical real masses (assumptions, shown to the user).
DENSITY = {"wheel": 1100, "propeller": 1200, "brushless_motor": 3300, "fc_stack": 1850,
           "crank_disk": 2700, "connecting_rod": 2700, "piston": 2700, "cylinder_block": 2700, "steering_axle": 1250}
# Display colours (sRGB) so parts read as the real thing in the headset.
COLOR = {"wheel": (.10, .10, .11), "propeller": (.95, .45, .10), "brushless_motor": (.22, .22, .25), "lipo_battery": (.95, .78, .15),
         "fc_stack": (.12, .12, .14), "crank_disk": library_parts.ALUMINIUM, "connecting_rod": library_parts.STEEL,
         "piston": library_parts.ALUMINIUM, "cylinder_block": library_parts.ALUMINIUM, "steering_axle": (.95, .50, .15)}
METALLIC = {"crank_disk": .2, "connecting_rod": .3, "piston": .2, "cylinder_block": .2}
# The parts library: about thirty categories in five sections. Each library module holds
# families (one kind each) with optional standard size presets ("sizes") and a short
# statement of what the part mates with ("mates").
SECTIONS = {
    "Fasteners": ["Screws & bolts", "Nuts", "Washers", "Threaded inserts", "Standoffs & spacers", "Pins & clips"],
    "Motion": ["Ball bearings", "Roller bearings", "Linear motion", "Shafts & couplings", "Spur & helical gears", "Bevel & worm gears",
               "Racks & special gears", "3D-printable gears", "Gearboxes", "Belts & pulleys", "Chains & sprockets", "Springs", "Mechanisms"],
    "Structure": ["Extrusions & profiles", "Brackets & plates", "Hinges & hardware", "Pipe & fittings"],
    "Actuation": ["Stepper motors", "DC motors & gearmotors", "Servos", "Brushless & propulsion", "Pneumatics", "Wheels & casters"],
    "Electronics": ["Controller boards", "Sensors", "Switches & controls", "LEDs & displays", "Connectors & wiring", "Power & batteries"],
}
SECTION_OF = {category: section for section, categories in SECTIONS.items() for category in categories}
# The first library parts used broad categories; file them in the finer ones.
RECATEGORISE = {
    "wheel": "Wheels & casters", "steering_axle": "Mechanisms", "caster_ball": "Wheels & casters", "propeller": "Brushless & propulsion",
    "brushless_motor": "Brushless & propulsion", "fc_stack": "Controller boards", "lipo_battery": "Power & batteries",
    "crank_disk": "Mechanisms", "connecting_rod": "Mechanisms", "piston": "Pneumatics", "cylinder_block": "Pneumatics",
    "socket_head_screw": "Screws & bolts", "button_head_screw": "Screws & bolts", "countersunk_screw": "Screws & bolts", "hex_bolt": "Screws & bolts",
    "hex_nut": "Nuts", "nyloc_nut": "Nuts", "washer": "Washers", "heat_set_insert": "Threaded inserts",
    "hex_standoff": "Standoffs & spacers", "mf_standoff": "Standoffs & spacers", "precision_rod": "Linear motion", "linear_bearing": "Linear motion",
    "ball_bearing": "Ball bearings", "shaft_collar": "Shafts & couplings", "shaft_coupler": "Shafts & couplings", "gt2_pulley": "Belts & pulleys",
    "extrusion_2020": "Extrusions & profiles", "corner_bracket": "Brackets & plates", "nema17_stepper": "Stepper motors",
    "n20_gearmotor": "DC motors & gearmotors", "ultrasonic_sensor": "Sensors", "breadboard_half": "Connectors & wiring",
    "led_5mm": "LEDs & displays", "tactile_button": "Switches & controls", "cell_18650": "Power & batteries", "aa_holder_4": "Power & batteries",
}
LIBRARIES = (library_parts, library_standard, library_gears, library_mech, library_electro, library_inch, library_printable)
VALIDATORS = {}
for _library in LIBRARIES:
    for _kind, _spec in _library.CATALOG.items():
        if _kind in CATALOG:
            raise RuntimeError(f"Duplicate component kind {_kind!r} in {_library.__name__}")
        _spec.setdefault("helpers", _library.HELPERS)
        CATALOG[_kind] = _spec
        DENSITY[_kind] = _spec["density"]
        COLOR[_kind] = _spec["color"]
        METALLIC[_kind] = _spec.get("metallic", 0)
        VALIDATORS[_kind] = _library.validate
for _kind, _category in RECATEGORISE.items():
    CATALOG[_kind]["category"] = _category
# Inch (US) size presets for families whose parameters already describe them (library_inch).
for _kind, _presets in library_inch.PRESETS.items():
    _sizes = CATALOG[_kind].setdefault("sizes", [])
    for _preset in _presets:
        if _preset[0] == "copy":
            _, _, _base, _label, _changes = _preset
            _from = next(v for l, v in _sizes if l.startswith(_base))
            _sizes.append((_label, dict(_from, **_changes)))
        else:
            _sizes.append(_preset)
CATALOG["std_socket_head_cap_screw"]["sizes"] += library_inch.socket_head_lengths(CATALOG["std_socket_head_cap_screw"]["sizes"])
_unfiled = sorted({spec["category"] for spec in CATALOG.values()} - set(SECTION_OF))
if _unfiled:
    raise RuntimeError("Library categories without a section: " + ", ".join(_unfiled))

Kind = Literal[tuple(CATALOG)]


class ComponentRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    kind: Kind
    values: dict[str, float] = Field(default_factory=dict)


def validate(kind, v):
    if kind in VALIDATORS:
        VALIDATORS[kind](kind, v)
    if kind == "wheel" and not v["bore_diameter"] < v["hub_diameter"] < v["diameter"]:
        raise ValueError("Wheel needs bore < hub < outer diameter")
    if kind == "propeller" and not (v["bore_diameter"] < v["hub_diameter"] < v["diameter"] / 2 and v["blades"] == int(v["blades"])):
        raise ValueError("Propeller needs bore < hub < radius and a whole number of blades")
    if kind == "brushless_motor" and v["mount_square"] * sqrt(2) / 2 + v["mount_hole_diameter"] / 2 >= v["bell_diameter"] / 2:
        raise ValueError("Mount holes must sit inside the bell diameter")
    if kind == "lipo_battery" and v["cells"] != int(v["cells"]):
        raise ValueError("Cell count must be a whole number")
    if kind == "fc_stack" and (v["hole_spacing"] + v["hole_diameter"] + 2 > v["board_size"] or v["stack_height"] < 2 * v["board_thickness"] + 2):
        raise ValueError("Holes must fit on the board and the stack must clear both boards")
    if kind == "crank_disk" and (v["feature_2_x"] + v["feature_2_diameter"] / 2 > v["base_diameter"] / 2 or v["feature_2_x"] < (v["feature_1_diameter"] + v["feature_2_diameter"]) / 2 + .5):
        raise ValueError("Crank pin must sit on the disc and clear the shaft bore")
    if kind == "connecting_rod" and (v["feature_1_diameter"] >= v["big_end_outer"] - 1 or v["feature_2_diameter"] >= v["small_end_outer"] - 1
                                     or v["beam_width"] > min(v["big_end_outer"], v["small_end_outer"]) or v["feature_2_x"] < (v["big_end_outer"] + v["small_end_outer"]) / 2):
        raise ValueError("Rod eyes need 0.5 mm wall around each bore, a beam no wider than the eyes, and eyes that do not overlap")
    if kind == "piston" and (v["op1_hole_diameter"] >= v["height"] - 1 or not v["op1_hole_diameter"] / 2 < v["op1_hole_z"] < v["height"] - v["op1_hole_diameter"] / 2):
        raise ValueError("Wrist-pin bore must fit inside the piston height")
    if kind == "piston" and v["op1_hole_nx"] ** 2 + v["op1_hole_ny"] ** 2 < 1e-6:
        raise ValueError("Wrist-pin direction must be horizontal (X and Y not both zero)")
    if kind == "cylinder_block" and (v["inner_diameter"] > v["outer_diameter"] - 1 or v["end_thickness"] >= v["height"] - 1):
        raise ValueError("Bore must leave a 0.5 mm wall and the end wall must be shorter than the tube")
    if kind == "steering_axle" and (v["upright_thickness"] * 2 + v["hub_diameter"] >= v["op1_boss_x"] * 2 or v["bore_diameter"] >= v["hub_diameter"] - 1
                                    or v["op1_boss_diameter"] >= v["beam_width"] or v["op1_boss_z"] < v["op1_boss_diameter"] / 2):
        raise ValueError("Steering axle needs the hub between the uprights, a 0.5 mm wall round the bore, stubs narrower than the beam and above its base")


def physical(kind, v, volume_mm3):
    """Density for physics and the assumptions behind it."""
    if kind == "lipo_battery":
        mass_g = .030 * v["cells"] * v["capacity"]  # ~30 g per cell-Ah (typical hobby LiPo, assumed)
        note = f"{int(v['cells'])}S {int(v['capacity'])} mAh ≈ {mass_g:.0f} g (assumed 30 g per cell-Ah), {3.7*v['cells']:.1f} V nominal"
        return mass_g / 1000 / (volume_mm3 * 1e-9), note
    density = DENSITY[kind]
    mass_g = density * volume_mm3 * 1e-6
    note = f"≈ {mass_g:.0f} g at an assumed {density} kg/m³"
    if kind == "propeller":
        d = v["diameter"] / 1000
        n = 165 / (pi * d)  # rev/s at an assumed 165 m/s tip speed
        thrust = .15 * 1.225 * n * n * d ** 4  # static thrust, assumed C_T = 0.15
        note += f"; static thrust ≈ {thrust:.1f} N at {n*60:.0f} rpm (assumed C_T 0.15, 165 m/s tip). Use it as the rotor's max thrust"
    if kind == "brushless_motor":
        note += "; mate the frame with Fixed, the propeller bore to the shaft with Revolute, then give the prop a Rotor thrust drive"
    if kind == "piston":
        note += "; Slider-mate it in an air cylinder bore and give it an Air cylinder drive"
    if kind == "steering_axle":
        note += ("; Auto-mate the hub bore onto a servo spline (revolute) and each wheel bore onto a stub axle (revolute), then give the axle a Servo drive."
                 " Turning radius of the rear-axle centre = wheelbase / tan(steer angle)")
    if CATALOG[kind].get("describe"):
        from . import gearing
        note += "; " + gearing.describe(kind, v)
    if CATALOG[kind].get("note"):
        note += "; " + CATALOG[kind]["note"]
    return density, note


def source(kind, values):
    spec = CATALOG[kind]
    known = {name for name, *_ in spec["params"]}
    if set(values) - known:
        raise ValueError("Unknown component dimension: " + ", ".join(sorted(set(values) - known)))
    params, v = [], {}
    for name, label, default, lo, hi, unit in spec["params"]:
        value = float(values.get(name, default))
        if not lo <= value <= hi:
            raise ValueError(f"{label} must be between {lo:g} and {hi:g} {unit}")
        v[name] = value
        params.append(dict(name=name, label=label, value=value, unit=unit, min=lo, max=hi, step=1 if unit == "count" else .1))
    validate(kind, v)
    body = "\n".join("    " + line for line in spec["build"].splitlines())
    header = "from build123d import *\nfrom math import *\n" + spec.get("imports", "")
    if kind == "piston":
        header += "from cad_ops_runtime import apply_operation\n"
    header += spec.get("helpers", "")
    header += f"COLOR = {tuple(COLOR[kind])!r}\nMETALLIC = {METALLIC.get(kind, 0)!r}\n"
    return header + "PARAMS = " + repr(params) + "\ndef build(p):\n" + body + "\n", v


# Simple first-generation fasteners that the standard (ISO / ASME) families replace in the menu.
# They stay buildable because templates, voice commands and saved scenes name them.
HIDDEN = {"socket_head_screw", "button_head_screw", "countersunk_screw", "hex_bolt", "hex_nut", "washer", "heat_set_insert"}


# The family whose picture stands for a whole section or category tile; any category not named
# here uses its first listed family.
SECTION_ICON = {"Fasteners": "std_socket_head_cap_screw", "Motion": "gear_spur", "Structure": "std_vslot_rail",
                "Actuation": "nema17_stepper", "Electronics": "fc_stack"}
CATEGORY_ICON = {"3D-printable gears": "print_spur_gear", "Spur & helical gears": "gear_spur", "Bevel & worm gears": "gear_bevel", "Gearboxes": "gearbox_planetary",
                 "Screws & bolts": "std_socket_head_cap_screw", "Ball bearings": "std_deep_groove_ball_bearing",
                 "Stepper motors": "nema17_stepper", "Wheels & casters": "wheel"}


def icon_kinds():
    listed = [k for k in CATALOG if k not in HIDDEN]
    categories = {}
    for k in listed:
        categories.setdefault(CATALOG[k]["category"], k)
    categories.update({c: k for c, k in CATEGORY_ICON.items() if k in CATALOG})
    sections = {s: SECTION_ICON[s] if SECTION_ICON.get(s) in CATALOG else categories.get(cats[0], "")
                for s, cats in SECTIONS.items()}
    return sections, categories


@router.get("/{kind}/icon")
def component_icon(kind: str, refresh: bool = False):
    from fastapi.responses import Response
    from . import icons
    if kind not in CATALOG:
        raise HTTPException(404, f"No library part {kind!r}")
    try:
        png = icons.icon_for(kind, refresh)
    except (ValueError, ExecutionError, TimeoutExpired) as exc:
        raise HTTPException(500, f"Could not draw {kind}: {exc}") from exc
    return Response(png, media_type="image/png", headers={"Cache-Control": "max-age=86400"})


_INCH = __import__("re").compile(r'(?<![\d.])(1|3|5|7|9|11|13|15|17|19|21|23|25|27|29|31|33|35|41)/(2|4|8|16|32|64)(?!\d)|\d"|\bin\b|#\d|\bDP\b|\bNPS\b|\bANSI\b|\bACME\b|″')


def is_inch(label: str) -> bool:
    """True for a size preset given in inch units (fractions, #-sizes, inch marks, DP gears, ANSI chain, NPS pipe)."""
    return bool(_INCH.search(label))


@router.get("")
def list_components():
    section_icons, category_icons = icon_kinds()
    return {"sections": SECTIONS, "section_icons": section_icons, "category_icons": category_icons,
            "components": [dict(kind=k, title=s["title"], section=SECTION_OF[s["category"]], category=s["category"], summary=s["summary"],
                                color=list(COLOR[k]), mates=s.get("mates", ""),
                                sizes=[dict(label=label, values=values, inch=k.startswith("inch_") or is_inch(label)) for label, values in s.get("sizes", [])],
                                parameters=[dict(name=n, label=l, value=d, min=lo, max=hi, unit=u) for n, l, d, lo, hi, u in s["params"]])
                           for k, s in CATALOG.items() if k not in HIDDEN]}


@router.post("", response_model=ModelResponse, status_code=201)
def create_component(req: ComponentRequest):
    try:
        code, values = source(req.kind, req.values)
    except ValueError as exc:
        raise HTTPException(422, str(exc)) from exc
    try:
        result = run_model_code(code, None)
    except (ExecutionError, TimeoutExpired) as exc:
        raise HTTPException(422, "Component could not be built with these dimensions") from exc
    volume = component_volume(code, values)
    density, notes = physical(req.kind, values, volume)
    name = CATALOG[req.kind]["title"]
    # Keep the physics density with the source so imports and copies carry it.
    code += f"DENSITY_KG_M3 = {round(density, 1)!r}\nNOTES = {notes!r}\n"
    model_id = store.save(name, code, result.params)
    return ModelResponse(model_id=model_id, name=name, parameters=[ParameterDef(**p) for p in result.params],
                         glb_b64=base64.b64encode(result.glb).decode(), density_kg_m3=round(density, 1), notes=notes, kind=req.kind)


def stored_physical(code):
    """(density, notes) constants saved with a component's source, else (0, "")."""
    import ast
    density, notes = 0.0, ""
    try:
        for node in ast.parse(code).body:
            if isinstance(node, ast.Assign) and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name) and isinstance(node.value, ast.Constant):
                if node.targets[0].id == "DENSITY_KG_M3" and isinstance(node.value.value, (int, float)):
                    density = float(node.value.value)
                elif node.targets[0].id == "NOTES" and isinstance(node.value.value, str):
                    notes = node.value.value
    except SyntaxError:
        pass
    return density, notes


def component_volume(code, values):
    """Exact solid volume (mm³) from the same source, for the mass estimate."""
    import tempfile
    from pathlib import Path
    from build123d import import_step
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / "part.step"
        run_model_code(code, values, export_step=path)
        return import_step(path).volume
