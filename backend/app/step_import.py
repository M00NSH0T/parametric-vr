"""Tessellate supplier STEP geometry to a meter-scale glTF preview."""
import json
import struct
from pathlib import Path
from tempfile import TemporaryDirectory

from build123d import Compound, Unit, export_gltf, import_step


MAX_STEP_BYTES = 20 * 1024 * 1024


def step_to_glb(source: bytes) -> bytes:
    if not source.lstrip().startswith(b"ISO-10303-21;"):
        raise ValueError("Expected a STEP Part 21 file.")
    with TemporaryDirectory(prefix="pvr_step_") as directory:
        input_path = Path(directory) / "component.step"
        output_path = Path(directory) / "component.glb"
        input_path.write_bytes(source)
        shape = import_step(input_path)
        # Export explicit solids to handle STEP labels with a compound wrapper.
        solids = shape.solids()
        if not solids:
            raise ValueError("The STEP file contains no solids.")
        preview = solids[0] if len(solids) == 1 else Compound(children=solids)
        exported = export_gltf(preview, output_path, unit=Unit.MM, binary=True,
                               linear_deflection=0.05, angular_deflection=0.2)
        if not exported:
            raise ValueError("The STEP geometry could not be tessellated.")
        glb = output_path.read_bytes()
        json_size, = struct.unpack_from("<I", glb, 12)
        if not json.loads(glb[20:20 + json_size])["meshes"]:
            raise ValueError("The STEP file contains no exportable mesh.")
        return glb
