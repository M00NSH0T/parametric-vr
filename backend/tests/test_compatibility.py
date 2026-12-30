"""Standard parts that fit the project (owner, 2026-12-20): bores matched to the project's shafts, gears that mesh."""
from fastapi.testclient import TestClient

from app import components
from app.compatibility import ProjectPart, compatible, inch_label
from app.main import app

client = TestClient(app)
INCH = 25.4


def items(out, role_prefix):
    return [i for g in out["groups"] if g["title"].startswith(role_prefix) for i in g["items"]]


def test_inch_labels():
    assert inch_label(3.175) == "1/8 in"
    assert inch_label(6.35) == "1/4 in"
    assert inch_label(12.7) == "1/2 in"
    assert inch_label(25.4) == "1 in"
    assert inch_label(3.17) == "1/8 in"  # library sizes rounded to 0.01 mm
    for metric in (3, 4, 5, 6, 8, 10):
        assert inch_label(metric) is None


def test_inch_sizes_are_listed_and_build():
    for kind in ("precision_rod", "ball_bearing", "shaft_collar", "shaft_coupler"):
        sizes = components.CATALOG[kind]["sizes"]
        assert any(abs(v.get("inner_diameter", v.get("diameter", v.get("bore_diameter"))) - INCH / 8) < .01 for _, v in sizes), kind
        for _, values in sizes:
            components.source(kind, values)  # raises if a listed size does not build
    r2 = dict(components.CATALOG["ball_bearing"]["sizes"])
    assert any(label.startswith("R2 ") for label in r2)


def test_eighth_inch_shaft_gets_eighth_inch_parts():
    out = compatible([ProjectPart(id="s", name="Drive shaft", kind="precision_rod", values=dict(diameter=INCH / 8, height=152.4))])
    assert out["shafts"][0]["label"] == "3.17 mm (1/8 in)"
    found = items(out, "On the 3.17 mm (1/8 in) shaft")
    roles = {i["role"] for i in found}
    assert {"bearing", "collar", "coupler", "gear"} <= roles
    for item in found:
        bores = [item["values"][k] for k in ("inner_diameter", "bore_diameter", "shaft_bore") if k in item["values"]]
        assert any(abs(bore - INCH / 8) <= .03 for bore in bores), item
        components.source(item["kind"], item["values"])
    labels = [i["label"] for i in found]
    assert any(label.startswith("R2 ") for label in labels)
    # Standard bearings from bd_warehouse tables have no 1/8 in size and are never re-bored.
    assert not any(i["kind"].startswith("std_") and "bored" in i["label"] for i in found)


def test_gears_offered_mesh_with_the_project_gear():
    gear = ProjectPart(id="g", name="Gear A", kind="gear_spur", values=dict(module=.8, teeth=20, pressure_angle=20, bore_diameter=INCH / 8, height=6, hub_diameter=8, hub_height=0))
    out = compatible([gear])
    meshes = items(out, "Meshes with Gear A")
    spur = [i for i in meshes if i["kind"] == "gear_spur"]
    assert {i["values"]["teeth"] for i in spur} >= {20, 40, 60}
    for item in spur:
        assert item["values"]["module"] == .8 and item["values"]["pressure_angle"] == 20
        assert abs(item["values"]["bore_diameter"] - INCH / 8) < 1e-6  # bored to the project's shaft (the gear's own bore here)
        assert abs(item["centre_distance_mm"] - .8 * (20 + item["values"]["teeth"]) / 2) < 1e-6
    assert any(i["kind"] == "gear_rack" for i in meshes) and any(i["kind"] == "gear_internal" for i in meshes)
    # The gear's bore implies a shaft: the shaft itself is offered.
    assert any(i["role"] == "shaft" for i in items(out, "On the"))


def test_helical_mates_have_opposite_hand_and_bevel_swaps_teeth():
    out = compatible([ProjectPart(id="h", name="H", kind="gear_helical", values=dict(module=1, teeth=15, helix_angle=20, bore_diameter=5, height=10, hub_diameter=12, hub_height=0))])
    for item in items(out, "Meshes with H"):
        assert item["values"]["helix_angle"] == -20
    out = compatible([ProjectPart(id="b", name="B", kind="gear_bevel", values=dict(module=1, teeth=15, mate_teeth=30, height=5.6, bore_diameter=4, hub_diameter=10.5, hub_height=4))])
    mate = items(out, "Meshes with B")[0]
    assert (mate["values"]["teeth"], mate["values"]["mate_teeth"]) == (30, 15)


def test_motor_shaft_gets_a_coupler_to_the_project_shaft():
    out = compatible([ProjectPart(id="s", name="Shaft", kind="precision_rod", values=dict(diameter=INCH / 8, height=100)),
                      ProjectPart(id="m", name="Motor", kind="n20_gearmotor", values=dict(shaft_diameter=3, shaft_length=10))])
    coupler = items(out, "On the 3.17 mm")[0]
    assert coupler["kind"] == "shaft_coupler" and coupler["values"]["bore_diameter"] == 3 and abs(coupler["values"]["inner_diameter"] - INCH / 8) < 1e-6


def test_slender_local_cylinder_is_a_shaft_and_route_answers():
    response = client.post("/components/compatible", json={"parts": [{"id": "c", "name": "Rod", "template": "cylinder", "values": {"diameter": 6.35, "height": 80}}]})
    assert response.status_code == 200
    body = response.json()
    assert body["shafts"][0]["diameter_mm"] == 6.35 and body["shafts"][0]["how"] == "rod"
    assert body["groups"] and all(g["items"] for g in body["groups"])
    assert client.post("/components/compatible", json={"parts": []}).json()["groups"] == []


def test_ai_sees_areas_first_and_fits_from_the_headset(monkeypatch):
    from app import assistant, mcp_server, runtime_control
    area = {"id": "area1", "current": True, "centre_m": [0, 1, .5], "radius_m": .02,
            "parts": [{"id": "s", "surface_point_m": [0, 1, .49], "surface_normal": [0, 0, -1]}]}
    models = [{"id": "s", "name": "Drive shaft", "kind": "precision_rod", "template": "",
               "parameters": [{"name": "diameter", "value": .125, "unit": "in"}, {"name": "height", "value": 6, "unit": "in"}]}]
    snapshot = {"focus_areas": [area], "models": models, "filler": "x" * 9000}
    monkeypatch.setattr(runtime_control, "inspect", lambda runtime_id="": {"runtime_id": "r", "online": True, "snapshot": snapshot}
                        if runtime_id else {"runtimes": [{"runtime_id": "r", "online": True, "snapshot": snapshot}]})
    text = assistant._workspace("r")
    assert text.startswith("Areas of interest") and '"area1"' in text.split("Current workspace")[0]
    assert "focus_areas" not in text.split("Current workspace")[1]
    assert "this area" in assistant.SYSTEM and "focus_areas" in assistant.SYSTEM
    parts = mcp_server.snapshot_parts("r")
    assert abs(parts[0]["values"]["diameter"] - INCH / 8) < 1e-9
    out = mcp_server.component_fits("r")
    assert out["shafts"][0]["label"] == "3.17 mm (1/8 in)"
