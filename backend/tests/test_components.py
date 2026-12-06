from math import pi
import pytest
from fastapi.testclient import TestClient
from app.main import app
from app import store
from app.components import CATALOG
from tests.test_cad_operations import solid


@pytest.fixture
def client(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path / "models")
    return TestClient(app)


@pytest.mark.parametrize("kind", sorted(CATALOG))
def test_every_component_is_one_editable_solid_with_mass(kind, client, tmp_path):
    response = client.post("/components", json={"kind": kind})
    assert response.status_code == 201, response.text
    body = response.json()
    shape = solid(body["model_id"], tmp_path)
    assert len(shape.solids()) == 1 and shape.volume > 0
    assert body["density_kg_m3"] > 0 and body["notes"]
    # The persisted model reports the same physics density on re-import.
    again = client.get("/cad/models/" + body["model_id"]).json()
    assert again["density_kg_m3"] == body["density_kg_m3"]


def mass_g(client, tmp_path, kind, **values):
    body = client.post("/components", json={"kind": kind, "values": values}).json()
    return body["density_kg_m3"] * solid(body["model_id"], tmp_path).volume * 1e-6, body


def test_masses_match_typical_real_parts(client, tmp_path):
    # Typical catalogue masses: 4S 1500 mAh LiPo ~180 g, 2207 motor ~30-35 g,
    # 5" two-blade prop ~4-5 g, TT-motor wheel ~25-40 g, 30.5 mm FC stack ~15-25 g.
    lipo, _ = mass_g(client, tmp_path, "lipo_battery")
    assert lipo == pytest.approx(180, rel=.01)
    motor, _ = mass_g(client, tmp_path, "brushless_motor")
    assert 25 < motor < 45
    prop, body = mass_g(client, tmp_path, "propeller")
    assert 2 < prop < 8
    assert "thrust" in body["notes"]
    wheel, _ = mass_g(client, tmp_path, "wheel")
    assert 20 < wheel < 50
    stack, _ = mass_g(client, tmp_path, "fc_stack")
    assert 8 < stack < 35


def test_mechanism_parts_keep_mate_parameter_contract(client, tmp_path):
    names = lambda kind: {p["name"] for p in client.post("/components", json={"kind": kind}).json()["parameters"]}
    assert {"diameter", "bore_diameter"} <= names("wheel")
    assert {"feature_1_diameter", "feature_2_diameter", "feature_2_height", "feature_2_x"} <= names("crank_disk")
    assert {"feature_1_diameter", "feature_2_diameter", "feature_2_x"} <= names("connecting_rod")
    assert {"diameter", "op1_hole_diameter", "op1_hole_z"} <= names("piston")
    assert "inner_diameter" in names("cylinder_block")
    assert {"shaft_diameter", "shaft_length"} <= names("brushless_motor")
    # Crank throw is an editable dimension: moving the pin keeps the solid valid.
    crank = client.post("/components", json={"kind": "crank_disk", "values": {"feature_2_x": 15}}).json()
    shape = solid(crank["model_id"], tmp_path)
    expected = pi * 20**2 * 6 - pi * 2.5**2 * 6 + pi * 2**2 * 10
    assert shape.volume == pytest.approx(expected, rel=1e-6)


@pytest.mark.parametrize("kind,values", [("wheel", {"bore_diameter": 20}), ("crank_disk", {"feature_2_x": 30}),
                                         ("connecting_rod", {"feature_2_x": 6}), ("lipo_battery", {"cells": 2.5}),
                                         ("wheel", {"spokes": 5})])
def test_invalid_components_are_rejected(kind, values, client):
    assert client.post("/components", json={"kind": kind, "values": values}).status_code == 422
