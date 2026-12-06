import re

from build123d import Box, Cylinder, Pos
from fastapi.testclient import TestClient

from app import store
from app.drawings import render_drawing
from app.main import app


def view_groups(svg):
    return re.findall(r'<g id="view-(\w+)" class="view"', svg)


def hidden_paths(svg, view):
    block = svg.split(f'<g id="view-{view}"', 1)[1].split('<g class="visible"', 1)[0]
    assert 'stroke-dasharray' in block
    return re.findall(r'<path d="M[^"]+"', block)


def test_box_with_through_hole_drawing():
    part = Box(40, 30, 20) - Pos(8, 4, 0) * Cylinder(3, 20)
    svg = render_drawing(part, "Hole block <A&B>", params=[{"name": "width", "value": 40.0, "unit": "mm"}],
                         model_id="abc123", today="2026-12-06")

    assert sorted(view_groups(svg)) == ["front", "isometric", "right", "top"]
    assert "40 × 30 × 20 mm" in svg  # overall W x D x H
    for text in ("W 40 × H 20 mm", "W 40 × D 30 mm", "D 30 × H 20 mm"):
        assert text in svg
    # The through hole is hidden in front and right views: dashed lines exist there.
    assert len(hidden_paths(svg, "front")) >= 2
    assert len(hidden_paths(svg, "right")) >= 2
    assert "⌀6 THRU" in svg
    assert "2026-12-06" in svg and "THIRD ANGLE" in svg and ">mm<" in svg
    assert re.search(r">\d+(:\d+)?:1<|>1:\d+<", svg)  # scale label
    assert "Hole block &lt;A&amp;B&gt;" in svg and "<A&B>" not in svg


def test_drawing_endpoint_rebuilds_with_current_values(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path / "models")
    client = TestClient(app)
    plate = client.post('/models/features', json={
        'name': 'Hole plate', 'unit': 'mm', 'base': {'kind': 'box', 'width': 30, 'length': 20, 'height': 4},
        'features': [{'kind': 'hole', 'diameter': 3, 'x': -8, 'y': 0}]})
    assert plate.status_code == 201, plate.text
    model_id = plate.json()['model_id']

    response = client.get(f'/cad/models/{model_id}/drawing', params={'values': '{"base_width": 50}'})
    assert response.status_code == 200, response.text
    assert response.headers['content-type'].startswith('image/svg+xml')
    assert 'filename="Hole plate_drawing.svg"' in response.headers['content-disposition']
    svg = response.text
    assert len(view_groups(svg)) == 4
    assert "50 × 20 × 4 mm" in svg
    assert hidden_paths(svg, "front")
    assert "⌀3 THRU" in svg

    assert client.get(f'/cad/models/{model_id}/drawing', params={'values': '[1]'}).status_code == 400
    assert client.get(f'/cad/models/{model_id}/drawing', params={'values': '{"base_width": "x"}'}).status_code == 400
    assert client.get(f'/cad/models/{model_id}/drawing', params={'format': 'dxf'}).status_code == 400
    assert client.get('/cad/models/doesnotexist/drawing').status_code == 404
