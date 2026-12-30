"""Fit reports and standard-size fixes (LAB-14..17)."""
from fastapi.testclient import TestClient

from app.fits import FitRequest, fit
from app.main import app


def side(name, kind, values, param, template=""):
    return dict(name=name, kind=kind, template=template, values=values, param=param, diameter_mm=values[param])


ROD = lambda d: side("rod", "precision_rod", {"diameter": d, "height": 152.4}, "diameter")
R2 = side("R2", "ball_bearing", {"inner_diameter": 3.175, "diameter": 9.525, "height": 3.969}, "inner_diameter")
B623 = side("623", "ball_bearing", {"inner_diameter": 3, "diameter": 10, "height": 4}, "inner_diameter")


def report(pin, bore):
    return fit(FitRequest(pin=pin, bore=bore))


def labels(r):
    return [f["label"] for f in r["fixes"]]


def test_bearing_on_matching_rod_is_nominal_and_turns_and_explains_the_shaft_side():
    r = report(ROD(3.175), R2)
    assert r["status"] == "ok" and r["default_mate"] == "revolute" and r["fixes"] == []
    assert r["verdict"] == "Good fit" and "made for each other" in r["plain"]
    assert report(ROD(3.175), B623)["verdict"] == "Won't fit"
    text = " ".join(r["notes"])
    assert "g6/h6" in text and "k5/m5" in text and "+0/-0.008" in text and "0.245 in" in text


def test_blocked_and_loose_bearings_get_standard_sizes_most_like_the_current_part():
    blocked = report(ROD(3.175), B623)
    assert blocked["status"] == "blocked" and "0.175 mm bigger" in blocked["summary"]
    assert any(l.startswith("Bearing → R2") for l in labels(blocked)) and any(l.startswith("Shaft → 3 mm") for l in labels(blocked))
    loose = report(ROD(3), R2)
    assert loose["status"] == "loose" and any(l.startswith("Bearing → 623") for l in labels(loose))
    assert any(l.startswith("Shaft → 3.175 mm (1/8 in)") for l in labels(loose))
    # A real bearing is never offered re-bored to an odd size.
    pin = side("printed pin", "", {"diameter": 3.175}, "diameter", template="cylinder")
    assert not any(l.startswith("Bore") for l in labels(report(pin, R2)))


def test_printed_bores_get_print_allowances_and_a_press_fit_locks():
    hole = lambda d: side("bracket", "", {"op1_hole_diameter": d}, "op1_hole_diameter", template="box")
    tight = report(ROD(3.175), hole(3.175))
    assert tight["status"] == "tight" and labels(tight) == ["Bore → 3.425 mm (printed slip fit)", "Bore → 3.275 mm (printed press fit)"]
    assert not any(l.startswith("Shaft") for l in labels(tight))  # change the printed hole, not the real rod
    slip = report(ROD(3.175), hole(3.425))
    assert slip["status"] == "ok" and slip["default_mate"] == "revolute" and labels(slip) == ["Bore → 3.275 mm (printed press fit)"]
    press = report(ROD(3.175), hole(3.275))
    assert press["status"] == "ok" and press["default_mate"] == "fixed" and "press" in press["summary"]


def test_set_screw_parts_lock_and_the_route_answers():
    collar = side("collar", "shaft_collar", {"inner_diameter": 6.35}, "inner_diameter")
    r = report(ROD(6.35), collar)
    assert r["status"] == "ok" and r["default_mate"] == "fixed" and "set screw" in " ".join(r["notes"])
    body = TestClient(app).post("/components/fit", json=dict(pin=ROD(3.175), bore=B623)).json()
    assert body["status"] == "blocked" and body["fixes"]
