import base64
import io
import json
import struct
import zipfile
import numpy as np

import pytest
from fastapi import HTTPException
from fastapi.testclient import TestClient

from app import acquisition, robotics
from app.main import app
from test_engineering import box_mesh


@pytest.fixture
def client(tmp_path, monkeypatch):
    monkeypatch.setattr(acquisition, "ROOT", tmp_path)
    return TestClient(app)


def capture(client, session, angle):
    return client.post(f"/acquisition/{session}/frames", json={"image_b64": base64.b64encode(b"\x89PNG\r\n\x1a\nfixture").decode(), "angle_deg": angle})


def test_search_first_and_full_orbit_enforced(client, monkeypatch):
    sid = client.post("/acquisition").json()["session_id"]
    assert client.post(f"/acquisition/{sid}/reconstruct", json={}).status_code == 409
    assert capture(client, sid, 0).status_code == 200
    monkeypatch.setattr(acquisition, "provider", lambda *_a, **_k: {"results": []})
    response = client.post(f"/acquisition/{sid}/search", json={"query": "small electric motor"})
    assert response.json()["search_status"] == "completed"
    assert client.post(f"/acquisition/{sid}/reconstruct", json={}).status_code == 422
    for angle in range(45, 360, 45):
        assert capture(client, sid, angle).status_code == 200
    monkeypatch.setenv("MESHY_API_KEY", "fixture-only")
    calls = []
    def provider(*args, **kwargs):
        calls.append((args, kwargs)); return {"id": "fixture-task"}
    monkeypatch.setattr(acquisition, "provider", provider)
    response = client.post(f"/acquisition/{sid}/reconstruct", json={})
    assert response.status_code == 202, response.text
    assert len(calls) == 1
    assert len(calls[0][1]["json"]["image_urls"]) == 4
    assert response.json()["missing_angles"] == []
    assert capture(client, sid, 45).status_code == 409


def test_search_failure_is_not_treated_as_no_match(client, monkeypatch):
    sid = client.post("/acquisition").json()["session_id"]
    capture(client, sid, 0)
    def failed(*args, **kwargs): raise HTTPException(502, "Network failed")
    monkeypatch.setattr(acquisition, "provider", failed)
    assert client.post(f"/acquisition/{sid}/search", json={"query": "motor"}).status_code == 502
    assert client.get(f"/acquisition/{sid}").json()["search_status"] == "failed"
    assert client.post(f"/acquisition/{sid}/reconstruct", json={}).status_code == 409


def test_candidates_require_review_before_generation(client, monkeypatch):
    sid = client.post("/acquisition").json()["session_id"]
    capture(client, sid, 0)
    monkeypatch.setattr(acquisition, "provider", lambda *_a, **_k: {"results": [{"uid": "uid", "name": "Motor", "user": {}, "license": {}}]})
    client.post(f"/acquisition/{sid}/search", json={"query": "motor"})
    assert client.post(f"/acquisition/{sid}/reconstruct", json={}).status_code == 409
    assert client.post(f"/acquisition/{sid}/import/unrelated").status_code == 404


def test_archive_repacked_with_resources_embedded():
    tree = {"asset": {"version": "2.0"}, "buffers": [{"uri": "buffer.bin", "byteLength": 12}],
            "bufferViews": [{"buffer": 0, "byteLength": 12}], "images": [{"uri": "texture.png"}]}
    data = io.BytesIO()
    with zipfile.ZipFile(data, "w") as archive:
        archive.writestr("scene.gltf", json.dumps(tree)); archive.writestr("buffer.bin", b"\0" * 12)
        archive.writestr("texture.png", b"\x89PNG\r\n\x1a\nfixture")
    glb = acquisition.archive_to_glb(data.getvalue())
    magic, version, length = struct.unpack_from("<4sII", glb)
    assert magic == b"glTF" and version == 2 and length == len(glb)
    json_length = struct.unpack_from("<I", glb, 12)[0]
    packed = json.loads(glb[20:20+json_length])
    assert "uri" not in packed["images"][0]
    assert packed["images"][0]["bufferView"] == 1
    assert "uri" not in packed["buffers"][0]


def test_download_rejects_arbitrary_asset_hosts():
    with pytest.raises(HTTPException): acquisition.download("http://127.0.0.1/private")
    with pytest.raises(HTTPException): acquisition.download("https://untrusted.example/model.glb")


def test_motor_segmentation_retains_components_and_flags_fused_mesh():
    a, b = box_mesh((.02, .05, .02)), box_mesh((.005, .07, .005), (.006, 0, .006))
    combined = a.model_copy(update={"vertices": a.vertices + b.vertices, "triangles": a.triangles + [i+8 for i in b.triangles]})
    result = robotics.segment(combined)
    assert result["can_decouple"] and result["requires_review"]
    assert {c["role"] for c in result["components"]} == {"housing", "rotor"}
    assert sum(len(c["mesh"]["triangles"]) for c in result["components"]) == len(combined.triangles)
    assert not robotics.segment(a)["can_decouple"]
    assert robotics.segment(a)["requires_review"]


def test_explicit_plane_split_preserves_closed_geometry_and_total_volume():
    import trimesh
    mesh=box_mesh()
    result=robotics.split(robotics.SplitRequest(mesh=mesh,plane={"point":[.05,0,0],"normal":[1,0,0]}))
    assert result["can_decouple"] and result["requires_review"]
    total=0
    for component in result["components"]:
        shape=trimesh.Trimesh(vertices=np.array(component["mesh"]["vertices"]).reshape(-1,3),
                              faces=np.array(component["mesh"]["triangles"]).reshape(-1,3))
        assert shape.is_watertight
        total+=abs(shape.volume)
    assert total==pytest.approx(.1*.02*.02)
    with pytest.raises(HTTPException):
        robotics.split(robotics.SplitRequest(mesh=mesh,plane={"point":[1,0,0],"normal":[1,0,0]}))
