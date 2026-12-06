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


from app.components import LIBRARIES, library_parts

# Every core part builds here; the large standard / gear / mechanism / electronics libraries
# (hundreds of sizes) are built exhaustively by live_benchmarks/library_check.py, so the unit
# test samples the first and last family of each.
_LARGE = [lib for lib in LIBRARIES if lib is not library_parts]
_SAMPLED = {k for lib in _LARGE for k in (list(lib.CATALOG)[:1] + list(lib.CATALOG)[-1:])}
_CORE = {k for k in CATALOG if not any(k in lib.CATALOG for lib in _LARGE)}


@pytest.mark.parametrize("kind", sorted(_CORE | _SAMPLED))
def test_every_component_is_one_editable_solid_with_mass(kind, client, tmp_path):
    response = client.post("/components", json={"kind": kind})
    assert response.status_code == 201, response.text
    body = response.json()
    shape = solid(body["model_id"], tmp_path)
    # bearings, valves and planetary sets are painted assemblies of several solids
    assert (len(shape.solids()) == 1 or CATALOG[kind].get("multi")) and shape.volume > 0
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


def test_piston_publishes_its_cross_bore_direction(client, tmp_path):
    # Unity's pin/bore detection reads opN_hole_nx/ny/nz and defaults a missing
    # direction to vertical, which would put the wrist-pin axis along the bore.
    body = client.post("/components", json={"kind": "piston"}).json()
    p = {q["name"]: q["value"] for q in body["parameters"]}
    assert (p["op1_hole_nx"], p["op1_hole_ny"], p["op1_hole_nz"]) == (1, 0, 0)
    # Turning the bore 90 degrees moves the hole from the X sides to the Y sides.
    def solid_at(values, point):
        b = client.post("/components", json={"kind": "piston", "values": values}).json()
        return solid(b["model_id"], tmp_path).is_inside(point)
    from build123d import Vector
    assert not solid_at({}, Vector(9, 0, 8)) and solid_at({}, Vector(0, 9, 8))
    assert solid_at({"op1_hole_nx": 0, "op1_hole_ny": 1}, Vector(9, 0, 8))
    assert not solid_at({"op1_hole_nx": 0, "op1_hole_ny": 1}, Vector(0, 9, 8))
    assert client.post("/components", json={"kind": "piston", "values": {"op1_hole_nx": 0, "op1_hole_ny": 0}}).status_code == 422


def test_steering_axle_publishes_both_stub_axles_and_the_spline_bore(client, tmp_path):
    # The workbench finds pins from opN_boss_* (mirrored across x = 0) and the hub bore
    # from bore_diameter; the CAD must put material exactly there.
    body = client.post("/components", json={"kind": "steering_axle"}).json()
    p = {q["name"]: q["value"] for q in body["parameters"]}
    assert (p["op1_boss_nx"], p["op1_boss_ny"], p["op1_boss_nz"], p["op1_boss_mirror"]) == (1, 0, 0, 1)
    shape = solid(body["model_id"], tmp_path)
    from build123d import Vector
    s, h, L = p["op1_boss_x"], p["op1_boss_z"], p["op1_boss_height"]
    for x in (s + L / 2, -s - L / 2):
        assert shape.is_inside(Vector(x, 0, h))  # stub axle core
        assert not shape.is_inside(Vector(x, 0, h + p["op1_boss_diameter"]))  # just above it
    assert not shape.is_inside(Vector(0, 0, 1))  # spline bore is open
    assert shape.is_inside(Vector(0, 0, 1) + Vector((p["bore_diameter"] + p["hub_diameter"]) / 4, 0, 0))  # hub wall


@pytest.mark.parametrize("kind,values", [("wheel", {"bore_diameter": 20}), ("crank_disk", {"feature_2_x": 30}),
                                         ("connecting_rod", {"feature_2_x": 6}), ("lipo_battery", {"cells": 2.5}),
                                         ("wheel", {"spokes": 5}), ("steering_axle", {"bore_diameter": 14})])
def test_invalid_components_are_rejected(kind, values, client):
    assert client.post("/components", json={"kind": kind, "values": values}).status_code == 422


def test_listing_files_every_part_in_a_section_and_hides_superseded_fasteners(client):
    listing = client.get("/components").json()
    kinds = {c["kind"] for c in listing["components"]}
    assert "socket_head_screw" not in kinds and "std_socket_head_cap_screw" in kinds
    assert client.post("/components", json={"kind": "socket_head_screw"}).status_code == 201  # still buildable by name
    assert len(listing["sections"]) >= 5 and sum(len(c) for c in listing["sections"].values()) >= 30
    for c in listing["components"]:
        assert c["category"] in listing["sections"][c["section"]]
