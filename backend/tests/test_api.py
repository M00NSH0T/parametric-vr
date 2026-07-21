"""API tests using the canned-template path (no LLM key required)."""
import base64

from fastapi.testclient import TestClient

from app.main import app

client = TestClient(app)


def test_health():
    r = client.get("/health")
    assert r.status_code == 200
    assert r.json()["status"] == "ok"


def test_generate_socket_wrench_with_inch_prompt():
    r = client.post("/generate", json={"prompt": "make a 3/4 inch socket wrench"})
    assert r.status_code == 200, r.text
    body = r.json()
    assert body["name"] == "socket wrench"
    glb = base64.b64decode(body["glb_b64"])
    assert glb[:4] == b"glTF"
    drive = next(p for p in body["parameters"] if p["name"] == "drive_size")
    assert drive["value"] == 0.75
    assert drive["unit"] == "in"

    # regenerate with a different drive size
    model_id = body["model_id"]
    r2 = client.post(f"/models/{model_id}/regenerate",
                     json={"values": {"drive_size": 0.5, "handle_length": 300}})
    assert r2.status_code == 200, r2.text
    body2 = r2.json()
    drive2 = next(p for p in body2["parameters"] if p["name"] == "drive_size")
    assert drive2["value"] == 0.5
    assert body2["glb_b64"] != body["glb_b64"]

    # STEP export
    r3 = client.get(f"/models/{model_id}/export?format=step")
    assert r3.status_code == 200
    assert b"ISO-10303-21" in r3.content[:100]

    # STL export
    r4 = client.get(f"/models/{model_id}/export?format=stl")
    assert r4.status_code == 200
    assert len(r4.content) > 500


def test_generate_unknown_prompt_without_llm_key(monkeypatch):
    monkeypatch.delenv("ANTHROPIC_API_KEY", raising=False)
    monkeypatch.delenv("OPENAI_API_KEY", raising=False)
    r = client.post("/generate", json={"prompt": "a left-handed smoke shifter"})
    assert r.status_code == 422


def test_export_bad_id():
    assert client.get("/models/nope123/export").status_code == 404
