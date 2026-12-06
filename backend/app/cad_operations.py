"""Typed, transactional CAD features. Each result has independent persisted history."""
import ast
import base64
from subprocess import TimeoutExpired
from typing import Literal
from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, ConfigDict, Field
from . import store
from .executor import run_model_code, ExecutionError
from .schemas import ModelResponse, ParameterDef

router = APIRouter(prefix="/cad", tags=["CAD features"])


class OperationRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    operation: Literal["mirror", "fillet", "chamfer", "taper", "thread", "hole", "pocket", "boss"]
    plane: Literal["XY", "XZ", "YZ"] = "YZ"
    offset_mm: float = Field(0, ge=-1000, le=1000)
    linked: bool = False
    keep_side: Literal["negative", "positive"] = "negative"
    edges: Literal["all", "vertical", "top", "bottom"] = "vertical"
    radius_mm: float = Field(1, ge=.05, le=50)
    angle_deg: float = Field(3, ge=-30, le=30)
    diameter_mm: float = Field(8, ge=.5, le=500)
    pitch_mm: float = Field(1.25, ge=.25, le=10)
    length_mm: float = Field(12, ge=.2, le=500)
    internal: bool = False
    left_hand: bool = False
    # Face-placed hole / pocket / boss: point on the face and outward normal,
    # in the part's CAD frame (mm, Z-up). The point is the pattern centre when
    # count > 1.
    point_mm: tuple[float, float, float] = (0, 0, 0)
    normal: tuple[float, float, float] = (0, 0, 1)
    depth_mm: float = Field(0, ge=0, le=1000)  # 0 = through all
    width_mm: float = Field(4, ge=.2, le=500)
    height_mm: float = Field(5, ge=.2, le=500)
    rounded: bool = True
    count: int = Field(1, ge=1, le=36)
    clock_deg: float = Field(0, ge=-360, le=360)
    pattern_radius_mm: float = Field(0, ge=0, le=500)
    # Copy the whole feature (with its bolt circle) N times around the part's vertical axis
    # through center_mm (quad motor mounts), and/or mirror it across the centre planes
    # (x: across the plane x = cx; y: across y = cy; xy: four corners of a chassis).
    repeat: int = Field(1, ge=1, le=12)
    mirror_axes: Literal["none", "x", "y", "xy"] = "none"
    center_mm: tuple[float, float] = (0, 0)


PLACED = ("hole", "pocket", "boss")
MIRROR_CODES = {"none": 0, "x": 1, "y": 2, "xy": 3}


class CurveRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    kind: Literal["helix", "spiral", "thread"] = "helix"
    radius_mm: float = Field(10, ge=1, le=100)
    pitch_mm: float = Field(5, ge=.25, le=50)
    turns: float = Field(3, ge=.25, le=20)
    wire_diameter_mm: float = Field(2, ge=.5, le=20)
    diameter_mm: float = Field(8, ge=2, le=100)
    length_mm: float = Field(12, ge=1, le=200)
    left_hand: bool = False


def parameter(name, value, unit, lo, hi, label=None):
    return dict(name=name, label=label or name.replace("_", " ").capitalize(), value=value, unit=unit, min=lo, max=hi, step=.1)


def execute(name, code):
    try:
        result = run_model_code(code, None)
    except (ExecutionError, TimeoutExpired) as exc:
        raise HTTPException(422, "CAD feature failed; original part retained. Check dimensions, edge scope and geometric validity.") from exc
    model_id = store.save(name, code, result.params)
    return ModelResponse(model_id=model_id, name=name, parameters=[ParameterDef(**p) for p in result.params], glb_b64=base64.b64encode(result.glb).decode())


@router.get("/models/{model_id}", response_model=ModelResponse)
def get_model(model_id: str):
    loaded=store.load(model_id)
    if not loaded:raise HTTPException(404,"Unknown exact CAD model")
    name,code,params=loaded
    try:result=run_model_code(code,{p['name']:p['value'] for p in params})
    except (ExecutionError,TimeoutExpired) as exc:raise HTTPException(422,"Stored model could not be rebuilt") from exc
    from .components import stored_physical
    density,notes=stored_physical(code)
    return ModelResponse(model_id=model_id,name=name,parameters=[ParameterDef(**p) for p in result.params],glb_b64=base64.b64encode(result.glb).decode(),density_kg_m3=density,notes=notes)


@router.post("/models/{model_id}/operations", response_model=ModelResponse, status_code=201)
def apply(model_id: str, req: OperationRequest):
    loaded = store.load(model_id)
    if not loaded:
        raise HTTPException(404, "Unknown exact CAD model")
    name, code, params = loaded
    module = ast.parse(code)
    build = next((node for node in module.body if isinstance(node, ast.FunctionDef) and node.name == "build"), None)
    if build is None:
        raise HTTPException(422, "Source has no editable build function")
    n = 1 + sum(1 for node in module.body if isinstance(node, ast.FunctionDef) and node.name.startswith("_pvr_base_"))
    if n > 24:
        raise HTTPException(422, "Feature history limit reached")
    build.name = f"_pvr_base_{n}"
    frozen_schema=f"_pvr_params_{n}"
    class FreezeBaseSchema(ast.NodeTransformer):
        def visit_Name(self,node):
            return ast.copy_location(ast.Name(id=frozen_schema,ctx=node.ctx),node) if node.id=='PARAMS' and isinstance(node.ctx,ast.Load) else node
    FreezeBaseSchema().visit(build)
    if req.operation == "thread" and (req.length_mm < 1 or req.length_mm > 200 or req.diameter_mm < 2 or req.diameter_mm > 100):
        raise HTTPException(422, "Thread needs a 2-100 mm diameter and 1-200 mm length")
    # Placed features carry their type in the parameter names (op3_hole_x...)
    # so the runtime can find pins and bores for mates without the source.
    prefix = f"op{n}_{req.operation}_" if req.operation in PLACED else f"op{n}_"
    definitions = [parameter(prefix+"enabled", 1, "count", 0, 1, req.operation.capitalize()+" enabled")]
    settings = dict(plane=req.plane, linked=req.linked,keep_side=req.keep_side, edges=req.edges, internal=req.internal, left_hand=req.left_hand, rounded=req.rounded)
    if req.operation in PLACED:
        nx, ny, nz = req.normal
        if (nx*nx+ny*ny+nz*nz) ** .5 < 1e-6:
            raise HTTPException(422, "Feature direction is zero; pick a face")
        place = [("x", req.point_mm[0], "mm", -1000, 1000), ("y", req.point_mm[1], "mm", -1000, 1000), ("z", req.point_mm[2], "mm", -1000, 1000),
                 ("nx", round(nx, 4), "count", -1, 1), ("ny", round(ny, 4), "count", -1, 1), ("nz", round(nz, 4), "count", -1, 1),
                 ("count", req.count, "count", 1, 36), ("pattern_radius", req.pattern_radius_mm, "mm", 0, 500), ("angle", req.clock_deg, "deg", -360, 360),
                 ("repeat", req.repeat, "count", 1, 12), ("mirror", MIRROR_CODES[req.mirror_axes], "count", 0, 3),
                 ("cx", req.center_mm[0], "mm", -1000, 1000), ("cy", req.center_mm[1], "mm", -1000, 1000)]
    fields = {"mirror": [("offset", req.offset_mm, "mm", -1000, 1000)],
              "fillet": [("radius", req.radius_mm, "mm", .05, 50)],
              "chamfer": [("radius", req.radius_mm, "mm", .05, 50)],
              "taper": [("angle", req.angle_deg, "deg", -30, 30)],
              "thread": [("diameter", req.diameter_mm, "mm", 2, 100), ("pitch", req.pitch_mm, "mm", .25, 10), ("length", req.length_mm, "mm", 1, 200)],
              "hole": [("diameter", req.diameter_mm, "mm", .5, 500), ("depth", req.depth_mm, "mm", 0, 1000)],
              "pocket": [("length", req.length_mm, "mm", .2, 500), ("width", req.width_mm, "mm", .2, 500), ("depth", req.depth_mm, "mm", 0, 1000)],
              "boss": [("diameter", req.diameter_mm, "mm", .5, 500), ("height", req.height_mm, "mm", .2, 500)]}[req.operation]
    if req.operation in PLACED:
        fields = fields + place
    labels = {"nx": "direction X", "ny": "direction Y", "nz": "direction Z", "count": "pattern count", "pattern_radius": "pattern radius", "angle": "clock angle",
              "repeat": "copies around centre", "mirror": "mirror (0 none, 1 X, 2 Y, 3 both)", "cx": "centre X", "cy": "centre Y"}
    for field, value, unit, lo, hi in fields:
        label = (req.operation.capitalize()+" "+labels.get(field, field.replace("_", " "))) if req.operation in PLACED else None
        definitions.append(parameter(prefix+field, value, unit, lo, hi, label))
    settings_code = repr(settings) + " | {" + ",".join(repr(field)+": p["+repr(prefix+field)+"]" for field in ["enabled"]+[f[0] for f in fields]) + "}"
    code = ast.unparse(module) + "\nfrom cad_ops_runtime import apply_operation\n"+frozen_schema+" = "+repr(params)+"\nPARAMS = " + repr(params+definitions)
    code += f"\ndef build(p):\n    return apply_operation(_pvr_base_{n}(p), {req.operation!r}, {settings_code})\n"
    suffix = " linked symmetry" if req.operation == "mirror" and req.linked else "" if req.operation in PLACED else " " + req.operation
    return execute(name + suffix, code)


@router.post("/curves", response_model=ModelResponse, status_code=201)
def create_curve(req: CurveRequest):
    if req.kind == "thread":
        params = [parameter("diameter",req.diameter_mm,"mm",2,100),parameter("pitch",req.pitch_mm,"mm",.25,10),parameter("length",req.length_mm,"mm",1,200)]
        build = "make_thread(p)"
    else:
        params = [parameter("radius",req.radius_mm,"mm",1,100),parameter("pitch",req.pitch_mm,"mm",.25,50),parameter("turns",req.turns,"count",.25,20),parameter("wire_diameter",req.wire_diameter_mm,"mm",.5,20)]
        build = f"make_curve(p,{req.kind!r})"
    params.append(parameter("left_hand",int(req.left_hand),"count",0,1))
    code = "from cad_ops_runtime import make_thread, make_curve\nPARAMS = " + repr(params) + "\ndef build(p):\n    return " + build + "\n"
    return execute("Printable triangular thread" if req.kind == "thread" else "Parametric " + req.kind, code)
