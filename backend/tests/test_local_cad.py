import pytest
from fastapi.testclient import TestClient
from app import store
from app.main import app


@pytest.mark.parametrize("template", ["box", "cylinder", "tube", "hex_prism", "wine_glass", "spur_gear", "sphere", "cone", "pyramid", "wedge", "torus"])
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


@pytest.mark.parametrize("template,volume", [("sphere", 268083), ("cone", 39270), ("pyramid", 41667), ("wedge", 36000), ("torus", 37899)])
def test_new_shapes_stand_on_the_floor_with_their_volume(template, volume):
    """HSET-37: the exact solids match the on-device meshes: base on z = 0, centred, default volume."""
    from app.local_cad import LocalCadRequest, source
    namespace = {}
    exec(source(LocalCadRequest(template=template)), namespace)
    solid = namespace["build"]({p["name"]: p["value"] for p in namespace["PARAMS"]})
    box = solid.bounding_box()
    assert solid.is_valid and abs(solid.volume - volume) < volume * .002
    assert abs(box.min.Z) < 1e-6 and abs(box.min.Y + box.max.Y) < 1e-6
    if template == "wedge":   # upright face at CAD -x
        assert solid.center().X < 0
    else:
        assert abs(box.min.X + box.max.X) < 1e-6


def test_torus_tube_must_fit_the_ring():
    from app.local_cad import LocalCadRequest, source
    with pytest.raises(ValueError):
        source(LocalCadRequest(template="torus", values={"ring_diameter": 20, "tube_diameter": 20}))
