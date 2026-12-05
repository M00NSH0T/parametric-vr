import pytest
from fastapi.testclient import TestClient
from app import store
from app.main import app


@pytest.mark.parametrize("template", ["box", "cylinder", "tube", "hex_prism", "wine_glass", "spur_gear"])
def test_every_local_template_has_a_real_step_counterpart(tmp_path, monkeypatch, template):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path)
    client=TestClient(app)
    response=client.post("/models/local",json={"template":template,"values":{}})
    assert response.status_code==201, response.text
    model=response.json()
    assert model["parameters"]
    export=client.get(f"/models/{model['model_id']}/export?format=step")
    assert export.status_code==200, export.text
    assert b"ISO-10303-21" in export.content[:100]


def test_duplicate_has_independent_backend_state(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path)
    client=TestClient(app)
    original=client.post("/models/local",json={"template":"box","values":{"width":25}}).json()
    duplicate=client.post(f"/models/{original['model_id']}/clone",json={"values":{"width":40}})
    assert duplicate.status_code==200
    copy=duplicate.json()
    assert copy["model_id"]!=original["model_id"]
    assert next(p["value"] for p in store.load(original["model_id"])[2] if p["name"]=="width")==25
    assert next(p["value"] for p in store.load(copy["model_id"])[2] if p["name"]=="width")==40


def test_local_adapter_rejects_unknown_dimensions(tmp_path, monkeypatch):
    monkeypatch.setattr(store,"STORE_DIR",tmp_path)
    response=TestClient(app).post("/models/local",json={"template":"box","values":{"arbitrary_dimension":1}})
    assert response.status_code==422
