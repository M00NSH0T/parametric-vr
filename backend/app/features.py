"""Translate validated, dimensioned features into a model for the CAD runner."""
from typing import Annotated, Literal

from pydantic import BaseModel, ConfigDict, Field

MIN_DIMENSION = 0.001
MAX_DIMENSION = 10000
POSITION_FIELDS = ("x", "y", "z")
Dimension = Annotated[float, Field(ge=MIN_DIMENSION, le=MAX_DIMENSION, allow_inf_nan=False)]
Coordinate = Annotated[float, Field(ge=-MAX_DIMENSION, le=MAX_DIMENSION, allow_inf_nan=False)]


class FeatureInput(BaseModel):
    model_config = ConfigDict(extra="forbid")


class Box(FeatureInput):
    kind: Literal["box"]
    width: Dimension
    length: Dimension
    height: Dimension


class Cylinder(FeatureInput):
    kind: Literal["cylinder"]
    diameter: Dimension
    height: Dimension


class Hole(FeatureInput):
    kind: Literal["hole"]
    diameter: Dimension
    x: Coordinate = 0
    y: Coordinate = 0


class Boss(FeatureInput):
    kind: Literal["boss"]
    diameter: Dimension
    height: Dimension
    x: Coordinate = 0
    y: Coordinate = 0
    z: Coordinate


class FeatureModelRequest(FeatureInput):
    name: str = Field(pattern=r"^[A-Za-z0-9][A-Za-z0-9 _-]{0,79}$")
    unit: Literal["mm", "in"] = "mm"
    base: Annotated[Box | Cylinder, Field(discriminator="kind")]
    features: list[Annotated[Hole | Boss, Field(discriminator="kind")]] = Field(
        default_factory=list, max_length=24
    )


def model_source(request: FeatureModelRequest) -> str:
    """Build source from fixed CAD operations and numeric parameters.

    The runner, model store, and export route also handle template and AI models.
    This adapter gives feature models the same regeneration and export behavior.
    """
    params = []
    base_extent = max(request.base.model_dump(exclude={"kind"}).values())
    feature_stack = [request.base, *request.features]
    step = 0.001 if request.unit == "in" else 0.01
    for index, feature in enumerate(feature_stack):
        prefix = f"feature_{index}" if index else "base"
        for field, value in feature.model_dump(exclude={"kind"}).items():
            is_position = field in POSITION_FIELDS
            extent = max(base_extent if is_position else 0, abs(value), step * 10)
            limit = min(MAX_DIMENSION, 2 * extent)
            label = f"{feature.kind.title()} {index}" if index else "Base"
            params.append({
                "name": f"{prefix}_{field}",
                "label": f"{label} {field}",
                "value": value,
                "unit": request.unit,
                "min": -limit if is_position else MIN_DIMENSION,
                "max": limit,
                "step": step,
            })

    return f"""from math import isfinite
from build123d import Align, Box, Cylinder, Pos

PARAMS = {params!r}
SCALE = {25.4 if request.unit == "in" else 1.0}
BASE_KIND = {request.base.kind!r}
FEATURE_KINDS = {[feature.kind for feature in request.features]!r}


def build(p):
    for param in PARAMS:
        value = p[param["name"]]
        is_position = param["name"].rsplit("_", 1)[-1] in {POSITION_FIELDS!r}
        minimum = {-MAX_DIMENSION} if is_position else {MIN_DIMENSION}
        if not isfinite(value) or not minimum <= value <= {MAX_DIMENSION}:
            raise ValueError(f'Out-of-range dimension: {{param["name"]}}')

    def mm(name):
        return p[name] * SCALE

    align = (Align.CENTER, Align.CENTER, Align.MIN)
    height = mm("base_height")
    if BASE_KIND == "box":
        part = Box(mm("base_width"), mm("base_length"), height, align=align)
    else:
        part = Cylinder(mm("base_diameter") / 2, height, align=align)

    for index, kind in enumerate(FEATURE_KINDS, 1):
        prefix = f"feature_{{index}}_"
        x, y = mm(prefix + "x"), mm(prefix + "y")
        radius = mm(prefix + "diameter") / 2
        before = part.volume
        if kind == "hole":
            bounds = part.bounding_box()
            cutter = Pos(x, y, bounds.min.Z - 1) * Cylinder(
                radius, bounds.size.Z + 2, align=align
            )
            part = part - cutter
        else:
            z = mm(prefix + "z")
            part = part + Pos(x, y, z) * Cylinder(
                radius, mm(prefix + "height"), align=align
            )

        if not part or not hasattr(part, "solids") or len(part.solids()) != 1 or not part.is_valid:
            raise ValueError(f"Feature {{index}} must leave one valid solid")
        if kind == "hole" and part.volume >= before:
            raise ValueError(f"Hole {{index}} did not remove any material")
        if kind == "boss" and part.volume <= before:
            raise ValueError(f"Boss {{index}} did not add any material")

    return part
"""
