"""Check physical dimensions in the STEP solids, including after regeneration."""
import math

import pytest
from build123d import import_step
from fastapi.testclient import TestClient

from app import store
from app.main import app


@pytest.fixture
def client(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path / "models")
    return TestClient(app)


def export_solid(client, model_id, tmp_path):
    response = client.get(f"/models/{model_id}/export", params={"format": "step"})
    assert response.status_code == 200, response.text
    step = tmp_path / f"{model_id}.step"
    step.write_bytes(response.content)
    solid, = import_step(step).solids()
    return solid


def test_plate_and_mating_pin(client, tmp_path):
    plate = client.post("/models/features", json={
        "name": "Hinge plate",
        "unit": "in",
        "base": {"kind": "box", "width": 1, "length": 1, "height": 0.125},
        "features": [{"kind": "hole", "diameter": 0.255}],
    })
    assert plate.status_code == 201, plate.text
    plate_id = plate.json()["model_id"]
    plate_solid = export_solid(client, plate_id, tmp_path)
    assert plate_solid.bounding_box().size.X == pytest.approx(25.4)
    hole_diameter = 0.255 * 25.4
    assert plate_solid.volume == pytest.approx(
        (25.4**2 - math.pi * (hole_diameter / 2)**2) * (0.125 * 25.4)
    )

    fitting_pin = client.post("/models/features", json={
        "name": "Hinge pin",
        "unit": "in",
        "base": {"kind": "cylinder", "diameter": 0.5, "height": 0.125},
        "features": [{"kind": "boss", "diameter": 0.25, "height": 0.375, "z": 0.125}],
    })
    assert fitting_pin.status_code == 201, fitting_pin.text
    pin_id = fitting_pin.json()["model_id"]
    pin_solid = export_solid(client, pin_id, tmp_path)
    pin_diameter = 0.25 * 25.4
    assert hole_diameter - pin_diameter == pytest.approx(0.127)
    assert pin_solid.volume == pytest.approx(
        math.pi * ((0.5 * 25.4 / 2)**2 * (0.125 * 25.4)
                   + (pin_diameter / 2)**2 * (0.375 * 25.4))
    )


def test_partial_feature_edits_preserve_saved_dimensions(client, tmp_path):
    response = client.post("/models/features", json={
        "name": "Plate",
        "base": {"kind": "box", "width": 25, "length": 25, "height": 3},
        "features": [{"kind": "hole", "diameter": 6}],
    })
    assert response.status_code == 201, response.text
    model_id = response.json()["model_id"]

    for values in ({"base_width": 30}, {"feature_1_diameter": 7}):
        response = client.post(f"/models/{model_id}/regenerate", json={"values": values})
        assert response.status_code == 200, response.text

    solid = export_solid(client, model_id, tmp_path)
    assert solid.bounding_box().size.X == pytest.approx(30)
    assert solid.volume == pytest.approx((30 * 25 - math.pi * 3.5**2) * 3)


@pytest.mark.parametrize("feature", [
    {"kind": "hole", "diameter": 0},
    {"kind": "hole", "diameter": 6, "x": 100},
    {"kind": "boss", "diameter": 6, "height": 3, "z": 20},
])
def test_invalid_features_are_rejected(client, feature):
    response = client.post("/models/features", json={
        "name": "Plate",
        "base": {"kind": "box", "width": 25, "length": 25, "height": 3},
        "features": [feature],
    })
    assert response.status_code == 422, response.text
    assert not store.STORE_DIR.exists()
