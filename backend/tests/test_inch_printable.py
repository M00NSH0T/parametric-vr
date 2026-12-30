"""Inch (US) hardware and 3D-printable gears (owner requests, 2026-12-20)."""
import pytest
from fastapi.testclient import TestClient

from app import store
from app.components import CATALOG, is_inch, library_inch, library_printable
from app.main import app
from tests.test_cad_operations import solid


@pytest.fixture
def client(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path / "models")
    return TestClient(app)


def build(client, tmp_path, kind, **values):
    response = client.post("/components", json={"kind": kind, "values": values})
    assert response.status_code == 201, response.text
    return solid(response.json()["model_id"], tmp_path)


def test_inch_labels_are_told_apart_from_metric():
    for label in ('1/4-20 × 1"', "R4 · 1/4 in bore", "#6-32 · 1/4 in hex × 1/2 in", "24 DP · 12T", 'NPS 1/2"', "SAE 5/16"):
        assert is_inch(label) or label == "SAE 5/16" and CATALOG["inch_flat_washer"]
    for label in ("M3 × 10", "M2.5 × 6 + 5/5", "608 · 8×22×7", "2020 × 300", "m 1 · 20T"):
        assert not is_inch(label)
    listing = TestClient(app).get("/components").json()["components"]
    inch = sum(1 for c in listing for s in c["sizes"] if s["inch"])
    assert inch > 600 and any(c["category"] == "3D-printable gears" for c in listing)


@pytest.mark.parametrize("kind", sorted(library_inch.CATALOG) + sorted(library_printable.CATALOG))
def test_new_families_build_one_solid(kind, client, tmp_path):
    shape = build(client, tmp_path, kind)
    assert (len(shape.solids()) == 1 or CATALOG[kind].get("multi")) and shape.volume > 0


def test_inch_nut_matches_asme_dimensions(client, tmp_path):
    nut = build(client, tmp_path, "inch_hex_nut", **dict(CATALOG["inch_hex_nut"]["sizes"])["1/4-20"])
    box = nut.bounding_box()
    assert box.size.Y == pytest.approx(7 / 16 * 25.4, abs=.01)   # across flats along Y
    assert box.size.Z == pytest.approx(7 / 32 * 25.4, abs=.01)


def test_printed_gear_bore_allowance_shapes_and_backlash(client, tmp_path):
    base = dict(module=1.5, teeth=20, height=9, bore_diameter=6.35, hub_height=0, set_screw=0, backlash=0, clearance=.25)
    round_ = build(client, tmp_path, "print_spur_gear", bore_shape=0, **base)
    d_flat = build(client, tmp_path, "print_spur_gear", bore_shape=1, flat_depth=.5, **base)
    hexed = build(client, tmp_path, "print_spur_gear", **dict(base, bore_shape=2, bore_diameter=9.525))
    thinned = build(client, tmp_path, "print_spur_gear", bore_shape=0, **dict(base, backlash=.3))
    # The round bore is drawn 0.25 mm over the 1/4 in shaft: its area is pi/4 * 6.6^2 out of the gear.
    from math import pi
    small = build(client, tmp_path, "print_spur_gear", bore_shape=0, **dict(base, bore_diameter=1))
    hole = (small.volume - round_.volume) / 9
    assert hole == pytest.approx(pi / 4 * (6.6 ** 2 - 1.25 ** 2), rel=.01)
    assert d_flat.volume > round_.volume                 # the D-flat leaves material in the bore
    assert hexed.volume < round_.volume                  # a 3/8 in hex bore takes more
    # 0.3 mm of backlash moves the whole tooth outline 0.15 mm in (each flank, and the tips and roots too):
    # about 0.15 mm times the outline's length (40 flanks of 2.25 m plus the tip and root lands).
    lost = (round_.volume - thinned.volume) / 9
    outline = 40 * 2.25 * 1.5 * 1.15 + pi * 1.5 * 20
    assert .7 * .15 * outline < lost < 1.3 * .15 * outline


def test_printable_presets_respect_the_nozzle_minimums():
    for kind in library_printable.CATALOG:
        for label, values in CATALOG[kind]["sizes"]:
            assert values["module"] >= 2.5 * values["nozzle"] - 1e-6 and values["teeth"] >= 12, label
            assert ("0.2 nozzle" in label) == (values["nozzle"] == .2), label
            assert values["clearance"] > 0 and values["backlash"] > 0, label
    assert any(v["module"] == .5 for _, v in CATALOG["print_spur_gear"]["sizes"])   # fine pitch for a 0.2 mm nozzle
    with pytest.raises(ValueError, match="too fine for a 0.4 mm nozzle"):
        library_printable.validate("print_spur_gear", dict(module=.5, teeth=20, bore_diameter=2, clearance=.15, bore_shape=0, flat_depth=.3, hub_height=0, hub_diameter=8, nozzle=.4))
    library_printable.validate("print_spur_gear", dict(module=.5, teeth=20, bore_diameter=2, clearance=.15, bore_shape=0, flat_depth=.3, hub_height=0, hub_diameter=8, nozzle=.2))
    with pytest.raises(ValueError, match="three printed walls"):
        library_printable.validate("print_spur_gear", dict(module=1, teeth=12, bore_diameter=6.35, clearance=.25, bore_shape=0, flat_depth=.5, hub_height=0, hub_diameter=12))


def test_smallest_fine_pitch_gear_builds(client, tmp_path):
    """m 0.5 x 12 teeth for a 0.2 mm nozzle: 6 mm pitch, 7 mm outside, on a 2 mm shaft."""
    values = dict(CATALOG["print_spur_gear"]["sizes"])["m 0.5 · 12T · 2 mm round (Ø6.0 pitch) · 0.2 nozzle"]
    gear = build(client, tmp_path, "print_spur_gear", **values)
    box = gear.bounding_box()
    assert max(box.size.X, box.size.Y) == pytest.approx(7, abs=.15) and len(gear.solids()) == 1
