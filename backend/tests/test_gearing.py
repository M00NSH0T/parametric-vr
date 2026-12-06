"""Gear mesh rules and gear-train ratios (owner request: gears whose specs decide what they
mate with, prebuilt gearboxes, and gear ratios that are easy to work out)."""
from math import atan, cos, pi, radians

import pytest
from fastapi.testclient import TestClient

from app import gearing, store
from app.components import CATALOG
from app.main import app


def part(kind, **values):
    defaults = {name: default for name, _, default, *_ in CATALOG[kind]["params"]}
    return gearing.spec(kind, defaults | values)


def test_spur_pairs_mesh_only_with_matching_module_and_pressure_angle():
    small, big = part("gear_spur", teeth=20), part("gear_spur", teeth=40)
    result = gearing.mesh(small, big)
    assert result["ok"] and result["ratio"] == 2 and result["reverses"]
    assert result["centre_distance_mm"] == pytest.approx(30)
    assert not gearing.mesh(small, part("gear_spur", module=1.5))["ok"]
    assert not gearing.mesh(small, part("gear_spur", pressure_angle=14.5))["ok"]
    # a brass motor pinion drives a plastic cluster gear of the same module
    assert gearing.mesh(part("gear_pinion", module=1, teeth=10, bore_diameter=3), part("gear_cluster"))["ok"]


def test_helical_hands_parallel_and_crossed():
    right, left = part("gear_helical", helix_angle=20, teeth=20), part("gear_helical", helix_angle=-20, teeth=30)
    parallel = gearing.mesh(right, left)
    assert parallel["ok"] and parallel["shaft_angle_deg"] == 0
    assert parallel["centre_distance_mm"] == pytest.approx(1 * 50 / (2 * cos(radians(20))))
    crossed = gearing.mesh(part("gear_helical", helix_angle=45), part("gear_helical", helix_angle=45))
    assert crossed["ok"] and crossed["shaft_angle_deg"] == pytest.approx(90)
    assert not gearing.mesh(right, part("gear_helical", helix_angle=-15))["ok"]
    assert not gearing.mesh(right, part("gear_spur"))["ok"]


def test_internal_rack_bevel_worm_rules():
    ring = part("gear_internal", teeth=48)
    inside = gearing.mesh(part("gear_spur", teeth=12), ring)
    assert inside["ok"] and not inside["reverses"] and inside["centre_distance_mm"] == pytest.approx(18)
    assert not gearing.mesh(part("gear_spur", teeth=42, bore_diameter=5), ring)["ok"]  # tip interference
    rack = gearing.mesh(part("gear_spur", teeth=20), part("gear_rack"))
    assert rack["ok"] and rack["travel_per_rev_mm"] == pytest.approx(pi * 20)
    a, b = part("gear_bevel", teeth=20, mate_teeth=40), part("gear_bevel", teeth=40, mate_teeth=20, bore_diameter=6)
    bevel = gearing.mesh(a, b)
    assert bevel["ok"] and bevel["ratio"] == 2 and bevel["shaft_angle_deg"] == 90
    assert not gearing.mesh(a, part("gear_bevel", teeth=30, mate_teeth=20))["ok"]
    assert gearing.mesh(part("gear_miter"), part("gear_miter"))["ok"]
    worm, wheel = part("gear_worm"), part("gear_worm_wheel")
    drive = gearing.mesh(worm, wheel)
    lead = atan(1 / 12)
    assert drive["ok"] and drive["ratio"] == 30 and drive["shaft_angle_deg"] == 90
    assert drive["efficiency"] == pytest.approx(gearing.worm_efficiency(lead)) and drive["efficiency"] < .7
    assert drive["centre_distance_mm"] == pytest.approx((12 + 30) / 2)
    assert not gearing.mesh(worm, part("gear_worm_wheel", starts=2))["ok"]
    assert not gearing.mesh(worm, part("gear_spur"))["ok"]
    back = gearing.mesh(part("gear_worm", pitch_diameter=40, bore_diameter=8), part("gear_worm_wheel", worm_pitch_diameter=40))
    assert back["self_locking"]
    assert not gearing.mesh(part("gear_worm_wheel", worm_pitch_diameter=40), part("gear_worm", pitch_diameter=40, bore_diameter=8))["ok"]


def test_trains_gearboxes_and_planetary_ratios():
    motor = dict(kind="gear_pinion", values={"module": 1, "teeth": 12, "bore_diameter": 3, "hub_diameter": 7, "height": 6})
    gear = dict(kind="gear_spur", values={"module": 1, "teeth": 36})
    two = gearing.train([dict(driver=motor, driven=gear), dict(driver=motor, driven=gear)], input_rpm=3000, input_torque_nm=.1)
    assert two["ok"] and two["ratio"] == pytest.approx(9) and two["same_direction"]
    assert two["output_rpm"] == pytest.approx(3000 / 9)
    assert two["output_torque_nm"] == pytest.approx(.1 * 9 * .98 ** 2)
    defaults = {name: default for name, _, default, *_ in CATALOG["gearbox_planetary"]["params"]}
    boxed = gearing.train([dict(gearbox=dict(kind="gearbox_planetary", values=defaults)), dict(driver=motor, driven=gear)], input_rpm=1000)
    assert boxed["ratio"] == pytest.approx(25 * 3)
    assert part("gear_planetary_set")["ratio"] == pytest.approx(5)
    assert part("gear_cycloidal_disc")["ratio"] == 11
    assert "5 : 1" in gearing.describe("gear_planetary_set", {name: d for name, _, d, *_ in CATALOG["gear_planetary_set"]["params"]})


def test_gearing_endpoints_and_gear_components(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path / "models")
    client = TestClient(app)
    mesh = client.post("/gearing/mesh", json={"driver": {"kind": "gear_spur"}, "driven": {"kind": "gear_spur", "values": {"teeth": 50}}})
    assert mesh.status_code == 200 and mesh.json()["ratio"] == 2.5
    train = client.post("/gearing/train", json={"stages": [{"gearbox": {"kind": "gearbox_worm"}}], "input_rpm": 1500})
    assert train.status_code == 200 and train.json()["output_rpm"] == pytest.approx(50)
    assert client.post("/gearing/mesh", json={"driver": {"kind": "wheel"}, "driven": {"kind": "gear_spur"}}).status_code == 422
    listing = client.get("/components").json()
    assert {"Spur & helical gears", "Bevel & worm gears", "Racks & special gears", "Gearboxes"} <= set(listing["sections"]["Motion"])
    spur = next(c for c in listing["components"] if c["kind"] == "gear_spur")
    assert len(spur["sizes"]) > 40 and "same module" in spur["mates"] and spur["section"] == "Motion"
    built = client.post("/components", json={"kind": "gear_spur", "values": {"teeth": 30}})
    assert built.status_code == 201, built.text
    body = built.json()
    assert body["kind"] == "gear_spur" and "module 1" in body["notes"] and "30T" in body["notes"]
