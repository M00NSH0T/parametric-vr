"""Verify that the uploaded CAD solid survives the STEP to glTF path at scale."""
import json
import struct

import pytest
from build123d import Box, export_step
from fastapi.testclient import TestClient

from app.main import app


def test_step_preview_has_geometry_in_meters(tmp_path):
    path = tmp_path / "supplier.step"
    export_step(Box(20, 34, 26), path)
    response = TestClient(app).post("/imports/step", content=path.read_bytes())
    assert response.status_code == 200
    assert response.headers["content-type"] == "model/gltf-binary"
    glb = response.content
    assert glb[:4] == b"glTF"
    size, = struct.unpack_from("<I", glb, 12)
    tree = json.loads(glb[20:20 + size])
    positions = [tree["accessors"][primitive["attributes"]["POSITION"]]
                 for mesh in tree["meshes"] for primitive in mesh["primitives"]]
    spans = [max(p["max"][i] for p in positions) - min(p["min"][i] for p in positions)
             for i in range(3)]
    assert sorted(spans) == pytest.approx([0.02, 0.026, 0.034])


def test_invalid_step_returns_bad_input():
    response = TestClient(app).post("/imports/step", content=b"this is not STEP")
    assert response.status_code == 422
