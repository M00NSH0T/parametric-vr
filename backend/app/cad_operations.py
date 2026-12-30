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
    operation: Literal["mirror", "fillet", "chamfer", "taper", "thread", "hole", "pocket", "boss", "profile", "sweep", "shell", "array", "groove", "pull", "scale"]
    plane: Literal["XY", "XZ", "YZ"] = "YZ"
    offset_mm: float = Field(0, ge=-1000, le=1000)
    linked: bool = False
    keep_side: Literal["negative", "positive"] = "negative"
    # "face": every edge of the face at point_mm (with its outward normal) that meets another face at an angle.
    edges: Literal["all", "vertical", "top", "bottom", "picked", "face"] = "vertical"
    # edges="picked": points (part CAD frame, mm) where the user pointed at edges; each rounds the edge nearest it.
    edge_points_mm: list[tuple[float, float, float]] = Field(default_factory=list, max_length=64)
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
    # Hole Wizard style: a plain hole, or a counterbore / countersink for a screw head (0 = sized from the hole: 2 x its
    # diameter, counterbore as deep as the hole is wide).
    hole_type: Literal["simple", "counterbore", "countersink"] = "simple"
    head_diameter_mm: float = Field(0, ge=0, le=500)
    head_depth_mm: float = Field(0, ge=0, le=500)
    # Pull: move the flat face at point_mm out (+, adds material) or in (-, removes it).
    distance_mm: float = Field(2, ge=-500, le=500)
    # Scale: the whole part in proportion about its base centre (HSET-39), as a percentage of its size before the feature.
    percent: float = Field(100, ge=1, le=10000)
    count: int = Field(1, ge=1, le=36)
    clock_deg: float = Field(0, ge=-360, le=360)
    pattern_radius_mm: float = Field(0, ge=0, le=500)
    # Copy the whole feature (with its bolt circle) N times around the part's vertical axis
    # through center_mm (quad motor mounts), and/or mirror it across the centre planes
    # (x: across the plane x = cx; y: across y = cy; xy: four corners of a chassis).
    repeat: int = Field(1, ge=1, le=12)
    mirror_axes: Literal["none", "x", "y", "xy"] = "none"
    center_mm: tuple[float, float] = (0, 0)
    # Sketch-plane profile (operation "profile"): drawn on the plane through point_mm facing
    # normal, with in-plane x direction x_dir. Circle and polygon use diameter_mm (polygon
    # across corners, with sides); rectangle uses width_mm along x_dir by length_mm, with
    # corner_mm rounding; freehand uses points_mm in the plane's x/y. extrude_mm > 0 pulls
    # new material out of the face, < 0 pushes a cut into the part.
    profile: Literal["circle", "rectangle", "polygon", "freehand"] = "circle"
    x_dir: tuple[float, float, float] = (1, 0, 0)
    sides: int = Field(6, ge=3, le=24)
    corner_mm: float = Field(0, ge=0, le=100)
    extrude_mm: float = Field(5, ge=-1000, le=1000)
    # Through all (owner, 2026-12-14: "for cuts, I should be able to set through all instead of a fixed distance"):
    # a cut goes through everything on its side of the plane, recomputed on every rebuild.
    through: bool = False
    points_mm: list[tuple[float, float]] = Field(default_factory=list, max_length=400)
    # Sweep (operation "sweep"): a circle of diameter_mm, or a width_mm x height_mm rectangle
    # when profile is "rectangle", along the hand-drawn path_mm (part frame, mm).
    path_mm: list[tuple[float, float, float]] = Field(default_factory=list, max_length=400)
    # Shell: wall thickness and which face is left open (none / top / bottom).
    thickness_mm: float = Field(2, ge=.2, le=100)
    open_face: Literal["none", "top", "bottom", "picked"] = "top"
    # Several picked faces (part-local mm and outward normals): Hollow's open faces, and the faces whose
    # edges Round / Bevel (edges "face") or that Pull moves. Empty: the single point_mm / normal.
    face_points_mm: list[list[float]] = []
    face_normals: list[list[float]] = []
    # Profile: True keeps a sketch pulled out of the face a cut (it removes what it reaches beyond the face).
    cut: bool = False
    # Array of the whole part: a row (count copies spacing_mm apart along axis) or a circle of
    # count copies around the vertical axis through center_mm over angle_deg (360 = full circle).
    array_mode: Literal["linear", "circular"] = "linear"
    axis: Literal["x", "y", "z"] = "x"
    spacing_mm: float = Field(20, ge=-2000, le=2000)
    array_angle_deg: float = Field(360, ge=-360, le=360)


class CombineRequest(BaseModel):
    """Boolean with another stored part. matrix: the tool part's frame in this part's CAD frame
    (3x4 row-major, rotation then translation in mm)."""
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    tool_id: str = Field(min_length=1, max_length=80)
    tool_values: dict[str, float] = Field(default_factory=dict)
    mode: Literal["union", "cut", "intersect"] = "union"
    matrix: list[float] = Field(min_length=12, max_length=12)


class RevolveRequest(BaseModel):
    """A new part turned from a half-profile: points (radius, height) in mm revolved about Z."""
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    points_mm: list[tuple[float, float]] = Field(min_length=3, max_length=400)
    angle_deg: float = Field(360, gt=0, le=360)


class ProfileRequest(BaseModel):
    """A new part from a sketch drawn in free space: the profile, extruded by height_mm."""
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    profile: Literal["circle", "rectangle", "polygon", "freehand"] = "rectangle"
    diameter_mm: float = Field(30, ge=.5, le=2000)
    width_mm: float = Field(40, ge=.5, le=2000)
    length_mm: float = Field(30, ge=.5, le=2000)
    corner_mm: float = Field(0, ge=0, le=500)
    sides: int = Field(6, ge=3, le=24)
    height_mm: float = Field(10, ge=.2, le=2000)
    points_mm: list[tuple[float, float]] = Field(default_factory=list, max_length=400)


class SweepRequest(BaseModel):
    """A new part swept along a path drawn in free space (mm, part frame)."""
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    path_mm: list[tuple[float, float, float]] = Field(min_length=2, max_length=400)
    profile: Literal["circle", "rectangle"] = "circle"
    diameter_mm: float = Field(6, ge=.5, le=200)
    width_mm: float = Field(8, ge=.5, le=200)
    height_mm: float = Field(4, ge=.5, le=200)


PLACED = ("hole", "pocket", "boss")
SKETCHED = ("profile", "sweep")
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
        # The feature code raises ValueError with a sentence meant for the user ("try a smaller size"); pass the last one on.
        reasons = [line[len("ValueError: "):].strip() for line in str(exc).splitlines() if line.startswith("ValueError: ")]
        reason = (" " + reasons[-1][:200]) if reasons else " Check dimensions, edge scope and geometric validity."
        raise HTTPException(422, "CAD feature failed; original part retained." + reason) from exc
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
    prefix = f"op{n}_{req.operation}_" if req.operation in PLACED + SKETCHED + ("shell", "array", "groove", "pull", "scale") else f"op{n}_"
    definitions = [parameter(prefix+"enabled", 1, "count", 0, 1, ("Hollow" if req.operation == "shell" else req.operation.capitalize())+" enabled")]
    settings = dict(plane=req.plane, linked=req.linked,keep_side=req.keep_side, edges=req.edges, internal=req.internal, left_hand=req.left_hand, rounded=req.rounded)
    if req.operation in ("fillet", "chamfer") and req.edges == "picked":
        if not req.edge_points_mm:
            raise HTTPException(422, "Point at one or more edges first")
        settings |= dict(edge_points=[tuple(round(c, 2) for c in point) for point in req.edge_points_mm])
    if req.operation in ("fillet", "chamfer", "pull") and (req.edges == "face" or req.operation == "pull"):
        nx, ny, nz = req.normal
        if (nx*nx+ny*ny+nz*nz) ** .5 < 1e-6:
            raise HTTPException(422, "Face direction is zero; pick the face again")
    if len(req.face_points_mm) != len(req.face_normals) or any(len(v) != 3 for v in req.face_points_mm + req.face_normals):
        raise HTTPException(422, "Each picked face needs a point and a direction")
    picks = [(tuple(round(c, 2) for c in p), tuple(round(c, 4) for c in n)) for p, n in zip(req.face_points_mm, req.face_normals)]
    if any(sum(c * c for c in n) ** .5 < 1e-6 for _, n in picks):
        raise HTTPException(422, "A picked face's direction is zero; pick it again")
    if req.operation in ("fillet", "chamfer") and req.edges == "face":
        settings |= dict(face=tuple(round(c, 2) for c in req.point_mm), face_normal=tuple(round(c, 4) for c in req.normal))
        if picks:
            settings |= dict(faces=picks)
    if req.operation == "pull" and len(picks) > 1:
        settings |= dict(more_faces=picks[1:])
    if req.operation == "shell" and req.open_face == "picked":
        if not picks:
            raise HTTPException(422, "Pick the faces to leave open first")
        settings |= dict(openings=picks)
    if req.operation == "profile" and req.cut and req.extrude_mm > 0:
        settings |= dict(cut_out=True)
    if req.operation == "pull" and abs(req.distance_mm) < .01:
        raise HTTPException(422, "Pull the face by more than zero")
    if req.operation == "profile":
        if req.profile == "freehand" and len(req.points_mm) < 3:
            raise HTTPException(422, "A freehand profile needs at least three points")
        settings |= dict(profile=req.profile, points=[(round(x, 2), round(y, 2)) for x, y in req.points_mm])
    if req.operation == "sweep":
        if len(req.path_mm) < 2:
            raise HTTPException(422, "Draw a path of at least two points")
        settings |= dict(profile="rectangle" if req.profile == "rectangle" else "circle",
                         path=[tuple(round(c, 2) for c in point) for point in req.path_mm])
    if req.operation == "groove" and req.depth_mm <= 0:
        raise HTTPException(422, "Give the groove a depth above zero")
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
              "hole": [("diameter", req.diameter_mm, "mm", .5, 500), ("depth", req.depth_mm, "mm", 0, 1000)] + (
                  [] if req.hole_type == "simple" else
                  [("type", 1 if req.hole_type == "counterbore" else 2, "count", 1, 2),
                   ("head_diameter", req.head_diameter_mm or round(req.diameter_mm * 4) / 2, "mm", .5, 500),
                   ("head_depth", req.head_depth_mm or req.diameter_mm, "mm", 0, 500)]),
              "pull": [("distance", req.distance_mm, "mm", -500, 500)] +
                      [(axis, req.point_mm[i], "mm", -1000, 1000) for i, axis in enumerate("xyz")] +
                      [(name, round(value, 4), "count", -1, 1) for name, value in zip(("nx", "ny", "nz"), req.normal)],
              "pocket": [("length", req.length_mm, "mm", .2, 500), ("width", req.width_mm, "mm", .2, 500), ("depth", req.depth_mm, "mm", 0, 1000)],
              "boss": [("diameter", req.diameter_mm, "mm", .5, 500), ("height", req.height_mm, "mm", .2, 500)],
              # Ring groove round the round face through the picked point (x, y, z with its normal).
              "groove": [("width", req.width_mm, "mm", .2, 500), ("depth", req.depth_mm, "mm", .05, 500)] +
                        [(axis, req.point_mm[i], "mm", -1000, 1000) for i, axis in enumerate("xyz")] +
                        [(name, round(value, 4), "count", -1, 1) for name, value in zip(("nx", "ny", "nz"), req.normal)],
              "profile": [("extrude", req.extrude_mm, "mm", -1000, 1000), ("through", 1 if req.through else 0, "count", 0, 1)] + {
                  "circle": [("diameter", req.diameter_mm, "mm", .5, 500)],
                  "rectangle": [("width", req.width_mm, "mm", .2, 500), ("length", req.length_mm, "mm", .2, 500), ("corner", req.corner_mm, "mm", 0, 100)],
                  "polygon": [("diameter", req.diameter_mm, "mm", .5, 500), ("sides", req.sides, "count", 3, 24)],
                  "freehand": []}[req.profile],
              "sweep": [("width", req.width_mm, "mm", .5, 200), ("height", req.height_mm, "mm", .5, 200)] if req.profile == "rectangle"
                       else [("diameter", req.diameter_mm, "mm", .5, 200)],
              "scale": [("percent", round(req.percent, 3), "%", 1, 10000)],
              "shell": [("thickness", req.thickness_mm, "mm", .2, 100), ("open", {"none": 0, "top": 1, "bottom": 2, "picked": 3}[req.open_face], "count", 0, 3)],
              "array": [("count", req.count, "count", 1, 36), ("mode", 0 if req.array_mode == "linear" else 1, "count", 0, 1),
                        ("axis", "xyz".index(req.axis), "count", 0, 2), ("spacing", req.spacing_mm, "mm", -2000, 2000),
                        ("angle", req.array_angle_deg, "deg", -360, 360), ("cx", req.center_mm[0], "mm", -1000, 1000), ("cy", req.center_mm[1], "mm", -1000, 1000)]}[req.operation]
    if req.operation in PLACED:
        fields = fields + place
    if req.operation == "profile":
        nx, ny, nz = req.normal
        if (nx*nx+ny*ny+nz*nz) ** .5 < 1e-6:
            raise HTTPException(422, "Sketch plane direction is zero; line the plane up again")
        fields = fields + [(axis, req.point_mm[i], "mm", -1000, 1000) for i, axis in enumerate("xyz")] + \
            [(name, round(value, 4), "count", -1, 1) for name, value in zip(("nx", "ny", "nz", "xx", "xy", "xz"), (*req.normal, *req.x_dir))]
    labels = {"nx": "direction X", "ny": "direction Y", "nz": "direction Z", "count": "pattern count", "pattern_radius": "pattern radius", "angle": "clock angle",
              "repeat": "copies around centre", "mirror": "mirror (0 none, 1 X, 2 Y, 3 both)", "cx": "centre X", "cy": "centre Y"}
    labels |= {"through": "through all (1 yes, 0 no)"}
    labels |= {"type": "type (1 counterbore, 2 countersink)", "head_diameter": "head diameter", "head_depth": "counterbore depth"}
    labels |= {"open": "open faces (0 sealed, 1 top, 2 bottom, 3 picked)", "thickness": "wall thickness", "mode": "pattern (0 row, 1 circle)", "axis": "row axis (0 X, 1 Y, 2 Z)", "spacing": "spacing"}
    labels |= {"extrude": "depth (+ out, - cut)", "corner": "corner radius", "xx": "x direction X", "xy": "x direction Y", "xz": "x direction Z"}
    for field, value, unit, lo, hi in fields:
        title = {"profile": "Sketch", "shell": "Hollow"}.get(req.operation, req.operation.capitalize())
        label = (title+" "+labels.get(field, field.replace("_", " "))) if req.operation in PLACED + SKETCHED + ("shell", "array", "groove", "pull", "scale") else None
        if field == "radius" and req.operation in ("fillet", "chamfer"):
            label = "Round radius" if req.operation == "fillet" else "Bevel size"
        definitions.append(parameter(prefix+field, value, unit, lo, hi, label))
    # Sweep sizes go to the runtime's own names (a circle's wire diameter, a rectangle's sides).
    rename = {"diameter": "wire_diameter", "width": "profile_width", "height": "profile_height"} if req.operation == "sweep" else {}
    settings_code = repr(settings) + " | {" + ",".join(repr(rename.get(field, field))+": p["+repr(prefix+field)+"]" for field in ["enabled"]+[f[0] for f in fields]) + "}"
    code = ast.unparse(module) + "\nfrom cad_ops_runtime import apply_operation\n"+frozen_schema+" = "+repr(params)+"\nPARAMS = " + repr(params+definitions)
    code += f"\ndef build(p):\n    return apply_operation(_pvr_base_{n}(p), {req.operation!r}, {settings_code})\n"
    suffix = " linked symmetry" if req.operation == "mirror" and req.linked else "" if req.operation in PLACED + SKETCHED else " " + req.operation
    return execute(name + suffix, code)


@router.post("/profiles", response_model=ModelResponse, status_code=201)
def create_profile(req: ProfileRequest):
    """New part from a sketch in free space. The rectangle keeps the box names (width,
    depth, height) so the workbench's grips and box annotation work on it."""
    if req.profile == "freehand" and len(req.points_mm) < 3:
        raise HTTPException(422, "A freehand profile needs at least three points")
    sizes = {"circle": [parameter("diameter", req.diameter_mm, "mm", .5, 2000, "Diameter")],
             "rectangle": [parameter("width", req.width_mm, "mm", .5, 2000, "Width"), parameter("depth", req.length_mm, "mm", .5, 2000, "Depth"),
                           parameter("corner_radius", req.corner_mm, "mm", 0, 500, "Corner radius")],
             "polygon": [parameter("diameter", req.diameter_mm, "mm", .5, 2000, "Across corners"), parameter("sides", req.sides, "count", 3, 24, "Sides")],
             "freehand": []}[req.profile]
    params = sizes + [parameter("height", req.height_mm, "mm", .2, 2000, "Extrude height")]
    points = [(round(x, 2), round(y, 2)) for x, y in req.points_mm]
    settings = repr(dict(profile=req.profile, points=points)) + " | {" + ",".join(
        repr({"depth": "length", "corner_radius": "corner"}.get(p["name"], p["name"]))+": p["+repr(p["name"])+"]" for p in params) + "}"
    code = "from cad_ops_runtime import make_profile\nPARAMS = " + repr(params) + "\ndef build(p):\n    return make_profile(" + settings + ")\n"
    title = {"circle": "Cylinder", "rectangle": "Sketched block", "polygon": "Prism", "freehand": "Freehand extrusion"}[req.profile]
    return execute(title, code)


@router.post("/sweeps", response_model=ModelResponse, status_code=201)
def create_sweep(req: SweepRequest):
    """New part swept along a hand-drawn path."""
    path = [tuple(round(c, 2) for c in point) for point in req.path_mm]
    sizes = [parameter("profile_width", req.width_mm, "mm", .5, 200, "Profile width"), parameter("profile_height", req.height_mm, "mm", .5, 200, "Profile height")] \
        if req.profile == "rectangle" else [parameter("wire_diameter", req.diameter_mm, "mm", .5, 200, "Profile diameter")]
    settings = repr(dict(profile=req.profile)) + " | {" + ",".join(repr(p["name"])+": p["+repr(p["name"])+"]" for p in sizes) + "}"
    code = "from cad_ops_runtime import make_sweep\nPATH = " + repr(path) + "\nPARAMS = " + repr(sizes) + "\ndef build(p):\n    return make_sweep(PATH, " + settings + ")\n"
    return execute("Swept path", code)


def _merge_tool(tool_code: str, prefix: str) -> ast.Module:
    """The tool part's source with every top-level name it defines given a prefix (scope-aware:
    function parameters and locals keep their names), so it can sit beside the base part's code."""
    module = ast.parse(tool_code)
    top = set()
    for node in module.body:
        if isinstance(node, (ast.FunctionDef, ast.ClassDef)):
            top.add(node.name)
        elif isinstance(node, ast.Assign):
            top |= {n.id for t in node.targets for n in ast.walk(t) if isinstance(n, ast.Name)}
        elif isinstance(node, ast.AnnAssign) and isinstance(node.target, ast.Name):
            top.add(node.target.id)

    class Rename(ast.NodeTransformer):
        def __init__(self):
            self.scopes = [set()]

        def visit_FunctionDef(self, node):
            args = node.args
            local = {a.arg for a in args.posonlyargs + args.args + args.kwonlyargs}
            local |= {a.arg for a in (args.vararg, args.kwarg) if a}
            declared = set()
            for sub in ast.walk(node):
                if isinstance(sub, ast.Global):
                    declared |= set(sub.names)
                elif isinstance(sub, ast.Name) and isinstance(sub.ctx, ast.Store):
                    local.add(sub.id)
            if len(self.scopes) == 1 and node.name in top:
                node.name = prefix + node.name
            self.scopes.append(local - declared)
            self.generic_visit(node)
            self.scopes.pop()
            return node

        def visit_Global(self, node):
            node.names = [prefix + n if n in top else n for n in node.names]
            return node

        def visit_Name(self, node):
            if node.id in top and node.id not in self.scopes[-1]:
                node.id = prefix + node.id
            return node

    return Rename().visit(module)


@router.post("/models/{model_id}/combine", response_model=ModelResponse, status_code=201)
def combine(model_id: str, req: CombineRequest):
    """Union, cut or intersect another part into this one (Tinkercad hole shapes, Fusion Combine).
    The tool part is frozen at its current sizes; the result keeps this part's history, and the
    boolean is a feature with its own on/off and mode (0 union, 1 cut, 2 intersect)."""
    base, tool = store.load(model_id), store.load(req.tool_id)
    if not base or not tool:
        raise HTTPException(404, "Unknown exact CAD model")
    if model_id == req.tool_id:
        raise HTTPException(422, "Pick a different part to combine with")
    name, code, params = base
    tool_name, tool_code, tool_params = tool
    module = ast.parse(code)
    build = next((node for node in module.body if isinstance(node, ast.FunctionDef) and node.name == "build"), None)
    tool_module = ast.parse(tool_code)
    if build is None or not any(isinstance(node, ast.FunctionDef) and node.name == "build" for node in tool_module.body):
        raise HTTPException(422, "Source has no editable build function")
    n = 1 + sum(1 for node in module.body if isinstance(node, ast.FunctionDef) and node.name.startswith("_pvr_base_"))
    if n > 24:
        raise HTTPException(422, "Feature history limit reached")
    build.name = f"_pvr_base_{n}"
    frozen_schema = f"_pvr_params_{n}"

    class FreezeBaseSchema(ast.NodeTransformer):
        def visit_Name(self, node):
            return ast.copy_location(ast.Name(id=frozen_schema, ctx=node.ctx), node) if node.id == 'PARAMS' and isinstance(node.ctx, ast.Load) else node
    FreezeBaseSchema().visit(build)
    tool_prefix = f"_pvrT{n}_"
    merged_tool = _merge_tool(tool_code, tool_prefix)
    values = {p["name"]: p["value"] for p in tool_params} | {k: v for k, v in req.tool_values.items() if any(p["name"] == k for p in tool_params)}
    prefix = f"op{n}_combine_"
    mode = {"union": 0, "cut": 1, "intersect": 2}[req.mode]
    definitions = [parameter(prefix + "enabled", 1, "count", 0, 1, "Combine enabled"),
                   parameter(prefix + "mode", mode, "count", 0, 2, "Combine mode (0 join, 1 cut, 2 intersect)")]
    matrix = [round(float(v), 6) for v in req.matrix]
    code = (ast.unparse(module) + "\n" + ast.unparse(merged_tool) +
            "\nfrom cad_ops_runtime import apply_operation, place_shape\n" + frozen_schema + " = " + repr(params) +
            f"\n{tool_prefix}VALUES = " + repr(values) + f"\n{tool_prefix}MATRIX = " + repr(matrix) +
            "\nPARAMS = " + repr(params + definitions) +
            f"\ndef build(p):\n    return apply_operation(_pvr_base_{n}(p), 'combine', {{'enabled': p[{prefix + 'enabled'!r}], 'mode': p[{prefix + 'mode'!r}], "
            f"'tool': place_shape({tool_prefix}build({tool_prefix}VALUES), {tool_prefix}MATRIX)}})\n")
    verb = {"union": "joined with", "cut": "cut by", "intersect": "intersected with"}[req.mode]
    return execute(f"{name} {verb} {tool_name}"[:120], code)


@router.post("/revolves", response_model=ModelResponse, status_code=201)
def create_revolve(req: RevolveRequest):
    """New part turned from a half-profile drawn beside its axis (a lathe part: knobs, pulleys, nozzles)."""
    points = [(round(max(0.0, r), 2), round(z, 2)) for r, z in req.points_mm]
    sizes = [parameter("angle", req.angle_deg, "deg", 1, 360, "Revolve angle")]
    code = ("from cad_ops_runtime import make_revolve\nPOINTS = " + repr(points) + "\nPARAMS = " + repr(sizes) +
            "\ndef build(p):\n    return make_revolve({'points': POINTS, 'angle': p['angle']})\n")
    return execute("Revolved part", code)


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


class LoftSection(BaseModel):
    """One loft section, in the new part's CAD frame (mm, Z-up). The VR sketch tool uses the
    first sketch plane as that frame: origin at the first profile's centre, x along its sketch x,
    z along its normal, so the first section is origin (0,0,0), normal (0,0,1), x_dir (1,0,0).
    points_mm are (x, y) in this section's own plane about origin_mm, x along x_dir and y along
    normal x x_dir; profile "circle" ignores them and uses an exact circle of diameter_mm."""
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    points_mm: list[tuple[float, float]] = Field(default_factory=list, max_length=400)
    origin_mm: tuple[float, float, float] = (0, 0, 0)
    normal: tuple[float, float, float] = (0, 0, 1)
    x_dir: tuple[float, float, float] = (1, 0, 0)
    profile: Literal["points", "circle"] = "points"
    diameter_mm: float = Field(0, ge=0, le=2000)


class LoftRequest(BaseModel):
    """A new part lofted through two to eight sections in order (first = base)."""
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    sections: list[LoftSection] = Field(min_length=2, max_length=8)
    ruled: bool = False


@router.post("/lofts", response_model=ModelResponse, status_code=201)
def create_loft(req: LoftRequest):
    """New part skinned through sketched sections on different planes (a transition from a
    round port to a square flange, a tapered handle)."""
    sections = []
    for number, s in enumerate(req.sections, 1):
        values = [c for p in s.points_mm for c in p] + list(s.origin_mm)
        if any(abs(c) > 5000 for c in values):
            raise HTTPException(422, f"Section {number} is more than 5 m from the first section")
        if sum(c * c for c in s.normal) < 1e-8:
            raise HTTPException(422, f"Section {number} has no plane direction")
        if s.profile == "circle" and s.diameter_mm < .5:
            raise HTTPException(422, f"Section {number}: a round section needs a diameter of at least 0.5 mm")
        if s.profile == "points" and len(s.points_mm) < 3:
            raise HTTPException(422, f"Section {number} needs at least three points")
        sections.append({"profile": s.profile, "diameter": round(s.diameter_mm, 3),
                         "points": [(round(x, 2), round(y, 2)) for x, y in s.points_mm] if s.profile == "points" else [],
                         "origin": tuple(round(c, 3) for c in s.origin_mm), "normal": tuple(round(c, 6) for c in s.normal),
                         "x_dir": tuple(round(c, 6) for c in s.x_dir)})
    params = [parameter("ruled", int(req.ruled), "count", 0, 1, "Straight sides (1) or smooth (0)")]
    code = ("from cad_ops_runtime import make_loft\nSECTIONS = " + repr(sections) + "\nPARAMS = " + repr(params) +
            "\ndef build(p):\n    return make_loft({'sections': SECTIONS, 'ruled': p['ruled']})\n")
    return execute("Lofted part", code)
