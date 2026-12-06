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
from subprocess import TimeoutExpired
import base64

router = APIRouter(prefix="/components", tags=["Components"])

Kind = Literal["wheel", "propeller", "brushless_motor", "lipo_battery", "fc_stack",
               "crank_disk", "connecting_rod", "piston", "cylinder_block"]


class ComponentRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    kind: Kind
    values: dict[str, float] = Field(default_factory=dict)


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
                ("op1_hole_z","Wrist-pin height",8,.5,300,"mm")],
        build="""base=Cylinder(p['diameter']/2,p['height'],align=(Align.CENTER,Align.CENTER,Align.MIN))
return apply_operation(base,'hole',{'enabled':1,'x':p['diameter']/2,'y':0,'z':p['op1_hole_z'],'nx':1,'ny':0,'nz':0,
    'diameter':p['op1_hole_diameter'],'depth':0,'count':1,'pattern_radius':0,'angle':0,'rounded':1})"""),
    "cylinder_block": dict(title="Air cylinder", category="Mechanism", summary="Tube closed at one end, for a piston; drill the air port with Holes & pins",
        params=[("outer_diameter","Outer diameter",30,5,400,"mm"),("inner_diameter","Bore",20.4,2,390,"mm"),("height","Length",60,5,800,"mm"),("end_thickness","End wall",6,1,100,"mm")],
        build=f"""od=p['outer_diameter']/2; t=p['end_thickness']
return Cylinder(od,p['height'],{MIN})-Pos(0,0,t)*Cylinder(min(p['inner_diameter']/2,od-.5),p['height']-t,{MIN})"""),
}
# Densities giving typical real masses (assumptions, shown to the user).
DENSITY = {"wheel": 1100, "propeller": 1200, "brushless_motor": 3300, "fc_stack": 1850,
           "crank_disk": 2700, "connecting_rod": 2700, "piston": 2700, "cylinder_block": 2700}


def validate(kind, v):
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
    if kind == "cylinder_block" and (v["inner_diameter"] > v["outer_diameter"] - 1 or v["end_thickness"] >= v["height"] - 1):
        raise ValueError("Bore must leave a 0.5 mm wall and the end wall must be shorter than the tube")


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
    header = "from build123d import *\nfrom math import atan, pi, sqrt\n"
    if kind == "piston":
        header += "from cad_ops_runtime import apply_operation\n"
    return header + "PARAMS = " + repr(params) + "\ndef build(p):\n" + body + "\n", v


@router.get("")
def list_components():
    return {"components": [dict(kind=k, title=s["title"], category=s["category"], summary=s["summary"],
                                parameters=[dict(name=n, label=l, value=d, min=lo, max=hi, unit=u) for n, l, d, lo, hi, u in s["params"]])
                           for k, s in CATALOG.items()]}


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
                         glb_b64=base64.b64encode(result.glb).decode(), density_kg_m3=round(density, 1), notes=notes)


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
