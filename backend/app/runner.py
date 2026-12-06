"""Subprocess entry point: executes one model-build job.

Reads a job JSON (code path, parameter values, output paths), imports the
generated module, builds the part and exports GLB (always) plus optional
STEP / STL. Runs isolated from the API server so bad code can only kill
this process.
"""
import importlib.util
import json
import struct
import sys


def matte_materials(path, metallic=0.0):
    """Give exported materials explicit PBR factors.

    build123d writes only baseColorFactor, and glTF then defaults metallicFactor to 1,
    so every coloured part rendered as dark bare metal in the headset (no reflections
    to show). Parts are made matte unless the source asks for some metallic sheen.
    """
    data = bytearray(open(path, "rb").read())
    if data[:4] != b"glTF":
        return
    length = struct.unpack("<I", data[12:16])[0]
    doc = json.loads(data[20:20 + length])
    if not doc.get("materials"):
        return
    for material in doc["materials"]:
        pbr = material.setdefault("pbrMetallicRoughness", {})
        pbr.setdefault("metallicFactor", float(metallic))
        pbr.setdefault("roughnessFactor", 0.55)
    text = json.dumps(doc, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    rest = data[20 + length:]
    out = bytearray(data[:12]) + struct.pack("<I", len(text)) + data[16:20] + text + rest
    out[8:12] = struct.pack("<I", len(out))
    open(path, "wb").write(bytes(out))


def main() -> int:
    job = json.loads(open(sys.argv[1], encoding="utf-8").read())

    spec = importlib.util.spec_from_file_location("generated_model", job["code_path"])
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)

    params = getattr(module, "PARAMS", [])
    if not isinstance(params, list):
        raise TypeError("PARAMS must be a list of dicts")

    values = {p["name"]: float(p["value"]) for p in params}
    values.update({k: float(v) for k, v in job.get("values", {}).items()})

    # keep schema in sync with the values actually used
    for p in params:
        if p["name"] in values:
            p["value"] = values[p["name"]]

    part = module.build(values)
    if part is None:
        raise ValueError("build(params) returned None")

    from build123d import Color, Unit, export_gltf, export_step, export_stl

    if hasattr(part, "part"):  # tolerate builder-mode objects
        part = part.part

    # A source may name its colour (sRGB 0-1). Parts that already carry colours
    # (multi-colour library parts) keep theirs; a CAD feature applied later keeps the
    # part's main colour because the boolean result is painted here again.
    color = getattr(module, "COLOR", None)
    children = list(getattr(part, "children", ()) or ())
    if color and getattr(part, "color", None) is None and not any(getattr(c, "color", None) is not None for c in children):
        part.color = Color(*color)

    export_gltf(part, job["glb_path"], unit=Unit.MM, binary=True,
                linear_deflection=0.05, angular_deflection=0.2)
    matte_materials(job["glb_path"], getattr(module, "METALLIC", 0.0))
    if job.get("step_path"):
        export_step(part, job["step_path"])
    if job.get("stl_path"):
        export_stl(part, job["stl_path"])

    with open(job["result_path"], "w", encoding="utf-8") as fh:
        json.dump({"params": params}, fh)
    return 0


if __name__ == "__main__":
    sys.exit(main())
