import base64
import io

import numpy as np
import pytest
import trimesh
from fastapi.testclient import TestClient

from app import hardware, store
from app.main import app


def test_curated_catalog_has_sources_units_and_loadable_geometry():
    client = TestClient(app)
    parts = client.get('/hardware').json()['parts']
    assert {'Motors', 'Controllers', 'Cameras', 'Sensors'} <= {p['category'] for p in parts}
    assert len({p['id'] for p in parts}) == len(parts) >= 12
    for part in parts:
        assert part['source_url'].startswith('https://') and part['supplier_url'].startswith('https://')
        assert part['license'] and part['fidelity']
        response = client.get('/hardware/' + part['id'] + '/model')
        if part['id'] == 'raspberrypi-cm5' and response.status_code == 503:
            continue  # Supplier reference is cached locally rather than redistributed.
        assert response.status_code == 200, part['id']
        scene = trimesh.load(io.BytesIO(base64.b64decode(response.json()['glb_b64'])), file_type='glb')
        mesh = scene.to_geometry() if isinstance(scene, trimesh.Scene) else scene
        assert np.isfinite(mesh.vertices).all() and len(mesh.faces) > 0
        assert mesh.extents[[0, 2]] * 1000 == pytest.approx(part['footprint_mm'], abs=.02)
        assert mesh.bounds[0, 1] == pytest.approx(0, abs=1e-6)
    assert client.get('/hardware/not-a-part/model').status_code == 404


def test_hardware_strap_mount_is_editable_exact_cad(tmp_path, monkeypatch):
    monkeypatch.setattr(store, 'STORE_DIR', tmp_path)
    client = TestClient(app)
    response = client.post('/hardware/adafruit-3405/mount', json={})
    assert response.status_code == 201, response.text
    model = response.json()
    values = {p['name']: p['value'] for p in model['parameters']}
    part = hardware.part('adafruit-3405')
    assert values['width'] == pytest.approx(part['footprint_mm'][0] + 16)
    assert values['depth'] == pytest.approx(part['footprint_mm'][1] + 16)
    assert values['height'] == 3
    step = client.get('/models/' + model['model_id'] + '/export?format=step')
    assert step.status_code == 200 and b'ISO-10303-21' in step.content[:100]
    assert client.post('/hardware/adafruit-3405/mount', json={'thickness_mm': -1}).status_code == 422
