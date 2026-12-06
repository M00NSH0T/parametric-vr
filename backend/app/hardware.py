"""Curated supplier geometry and printable mounting plates for the workbench."""
from __future__ import annotations

import base64
import json
import struct
from pathlib import Path

from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, Field

from . import store
from .executor import run_model_code, ExecutionError
from .schemas import ModelResponse, ParameterDef

router = APIRouter(prefix="/hardware", tags=["Robotics library"])
DATA = Path(__file__).parent / "data" / "hardware"


def catalog():
    return json.loads((DATA / "catalog.json").read_text(encoding="utf-8"))


def part(part_id):
    found = next((p for p in catalog() if p["id"] == part_id), None)
    if found is None:
        raise HTTPException(404, "Unknown hardware library part")
    return found


def tint(glb: bytes, rgb) -> bytes:
    """Show a supplier mesh in the product's real colour.

    The stored meshes carry one flat vertex colour and no material. This gives every
    primitive a matte material in the catalog colour (sRGB, converted to glTF's linear
    factors) and drops the vertex colour, which glTF would otherwise multiply in.
    """
    if glb[:4] != b"glTF":
        return glb
    length = struct.unpack("<I", glb[12:16])[0]
    doc = json.loads(glb[20:20 + length])
    linear = [c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in rgb]
    doc["materials"] = [{"name": "catalog colour", "pbrMetallicRoughness": {"baseColorFactor": linear + [1.0], "metallicFactor": 0.0, "roughnessFactor": .6}}]
    for mesh in doc.get("meshes", []):
        for primitive in mesh.get("primitives", []):
            primitive["material"] = 0
            primitive.get("attributes", {}).pop("COLOR_0", None)
    text = json.dumps(doc, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    out = bytearray(glb[:12]) + struct.pack("<I", len(text)) + glb[16:20] + text + glb[20 + length:]
    out[8:12] = struct.pack("<I", len(out))
    return bytes(out)


@router.get("")
def list_hardware():
    return {"parts": catalog()}


@router.get("/{part_id}/model")
def import_hardware(part_id: str):
    entry = part(part_id)
    path = DATA / (entry["id"] + ".glb")
    if not path.is_file():
        path = Path(__file__).parent.parent / "output" / "hardware" / (entry["id"] + ".glb")
    if not path.is_file():
        raise HTTPException(503, "This supplier model is not installed")
    glb = path.read_bytes()
    if entry.get("color"):
        glb = tint(glb, entry["color"])
    return dict(name=entry["name"], hardware_id=entry["id"], glb_b64=base64.b64encode(glb).decode(),
                provenance=entry["source_url"], supplier_url=entry["supplier_url"], scale_verified=True,
                output=entry.get("output"))


class MountRequest(BaseModel):
    thickness_mm: float = Field(default=3, ge=2, le=12)
    margin_mm: float = Field(default=8, ge=6, le=30)


@router.post("/{part_id}/mount", response_model=ModelResponse, status_code=201)
def mount_hardware(part_id: str, request: MountRequest):
    entry = part(part_id)
    # A universal strap plate uses the measured supplier-model envelope; it
    # deliberately does not invent OEM screw-hole locations from a bounding box.
    w, d = entry["footprint_mm"]
    params = [dict(name=n, label=label, value=v, unit="mm", min=lo, max=hi, step=.1)
              for n, label, v, lo, hi in [
                  ("width", "Plate width", w + request.margin_mm * 2, w + 12, w + 100),
                  ("depth", "Plate depth", d + request.margin_mm * 2, d + 12, d + 100),
                  ("height", "Thickness", request.thickness_mm, 2, 12),
                  ("corner_radius", "Corner radius", 4, 1, 8),
                  ("hole_diameter", "Chassis fastener", 3.2, 2, 5)]]
    code = "from build123d import *\nPARAMS = " + repr(params) + '''
def build(p):
    w,d,h=p['width'],p['depth'],p['height']
    shape=Box(w,d,h,align=(Align.CENTER,Align.CENTER,Align.MIN))
    shape=fillet(shape.edges().filter_by(Axis.Z),min(p['corner_radius'],w/5,d/5))
    for x in (-w/2+4,w/2-4):
        for y in (-d/2+4,d/2-4):
            shape-=Pos(x,y,-1)*Cylinder(p['hole_diameter']/2,h+2,align=(Align.CENTER,Align.CENTER,Align.MIN))
    for x in (-w/2+4,w/2-4):
        shape-=Pos(x,0,-1)*Box(3,min(20,d-16),h+2,align=(Align.CENTER,Align.CENTER,Align.MIN))
    return shape
'''
    try:
        result = run_model_code(code, values=None)
    except ExecutionError as exc:
        raise HTTPException(422, "Could not build this mounting plate") from exc
    name = entry["name"] + " strap mount"
    model_id = store.save(name, code, result.params)
    return ModelResponse(model_id=model_id, name=name, parameters=[ParameterDef(**p) for p in result.params],
                         glb_b64=base64.b64encode(result.glb).decode())
