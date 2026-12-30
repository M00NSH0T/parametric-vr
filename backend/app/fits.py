"""How a shaft fits a bore, in real-world terms, and the standard sizes that would fix it (LAB-14/15/16/17).

Owner, 2026-12-20: "if I need to make sure I'm using the correct dimensions on the bearing and shaft for it to work,
that's fine, but there should be some feedback around that, with an option for me to adjust to standard sizes. I don't
recall if the diameter of shafts is often slightly small (i.e. .245 vs .25) or if the buffer is on the bearing side, but
I'd like the app to be intelligent in its recommendations." And: "I'd like most mates to just happen due to physical fit".

Parts are drawn at nominal size, as CAD does; the report says what real parts of each kind do:
* rolling bearings are made at nominal bore or a few micrometres under (ISO 492 normal class: 0 to -8 um up to 18 mm),
  and the fit is chosen on the shaft: g6/h6 slides on (stationary shaft), k5/m5 is a light press (turning shaft);
* set-screw parts (collars, couplers, pulleys, gears, wheels) have bores slightly over (H7/H8) and slide on;
* precision rod and drill rod are nominal to about 0.01 mm under (h6, +0/-0.0005 in);
* 3D-printed holes come out about 0.1-0.2 mm small, so a printed bore is drawn 0.2-0.3 mm over the shaft for a slip
  fit and about 0.1 mm over for a press fit.
Holes in the user's own parts are treated as printed until materials and processes exist (LAB-06).
"""
from __future__ import annotations

from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, Field

from . import components
from .compatibility import SHAFT_KINDS, TABLE_ONLY, _buildable, inch_label

router = APIRouter(prefix="/components")

BEARINGS = {"hex_bore_bearing", "ball_bearing", "std_deep_groove_ball_bearing", "std_sealed_ball_bearing", "flange_bearing", "pillow_block"}
LINEAR = {"linear_bearing"}
SET_SCREW = {"print_spur_gear", "print_herringbone_gear", "shaft_collar", "std_lock_collar", "shaft_coupler", "std_flexible_coupler", "jaw_coupler", "oldham_coupler",
             "gt2_pulley", "htd_pulley", "robot_wheel", "sk_shaft_support"}
SPACERS = {"round_spacer"}

ROLE_NAMES = {"bearing": "bearings", "linear": "linear bearings", "setscrew": "set-screw bores", "spacer": "spacers"}
RELATIONS = {"revolute": "Turns on the shaft", "cylindrical": "Slides and turns", "fixed": "Locked in place"}


class FitSide(BaseModel):
    name: str = ""
    kind: str = ""
    template: str = ""
    values: dict[str, float] = Field(default_factory=dict)
    param: str = ""
    diameter_mm: float = Field(gt=0, le=2000)


class FitRequest(BaseModel):
    pin: FitSide
    bore: FitSide


def _label(mm: float) -> str:
    inch = inch_label(mm)
    return f"{mm:g} mm" + (f" ({inch})" if inch else "")


def _bore_role(side: FitSide) -> str:
    k = side.kind
    if not k:
        return "printed"
    if k in BEARINGS or (k.startswith("std_") and "bearing" in k and k not in LINEAR):
        return "bearing"
    if k in LINEAR:
        return "linear"
    if k in SET_SCREW or k.startswith("gear_") or k.endswith("_coupler") or k.endswith("_pulley") or "collar" in k:
        return "setscrew"
    if k in SPACERS:
        return "spacer"
    return "catalogue"


def _pin_role(side: FitSide) -> str:
    k = side.kind
    if not k:
        return "printed"
    if k in SHAFT_KINDS:
        return "shaft"
    if side.param == "shaft_diameter":
        return "motor"
    if k in BEARINGS or "bearing" in k:
        return "bearing_od"
    return "catalogue"


def _target(pin_role: str, bore_role: str) -> tuple[float, float, float, str]:
    """Drawn clearance (bore minus pin, mm): the target, the acceptable band, and what kind of fit that is."""
    if bore_role == "printed":
        if pin_role == "printed":
            return .3, .2, .45, "printed slip fit (both printed)"
        if pin_role == "bearing_od":
            return .1, .05, .2, "printed press fit for a bearing seat"
        return .25, .05, .35, "printed slip fit"
    if pin_role == "printed":
        return .15, .1, .25, "printed shaft in a real bore"
    return 0., -.005, .01, "nominal (line to line)"


def _default_mate(pin_role: str, bore_role: str, status: str, clearance: float) -> str:
    if bore_role == "setscrew" or pin_role == "bearing_od":
        return "fixed"
    if bore_role == "linear":
        return "cylindrical"
    if bore_role == "printed" and pin_role != "printed" and status == "ok" and clearance < .15:
        return "fixed"  # a printed press fit holds
    return "revolute"


def _notes(pin: FitSide, bore: FitSide, pin_role: str, bore_role: str) -> list[str]:
    d = bore.diameter_mm
    inch = inch_label(d)
    notes = []
    if bore_role == "bearing":
        real = f"{d:g} mm +0/-0.008" + (f" ({inch} +0/-0.0003 in)" if inch else "")
        notes.append(f"Real bearing bores are made at nominal or a hair under: {real}. The fit is chosen on the shaft: "
                     "a g6/h6 shaft (nominal to about 0.01 mm under) slides on, right for a stationary shaft; a shaft that "
                     "turns with the inner ring wants k5/m5 (a few micrometres over, a light press) or a slip fit with "
                     "retaining compound.")
    elif bore_role == "linear":
        notes.append("Linear bearings run on hardened h6 rod (nominal to about 0.01 mm under) and slide along it.")
    elif bore_role == "setscrew":
        notes.append("Set-screw bores are made slightly over (H7/H8, about +0.01 mm): the part slides on and the set screw "
                     "holds it. On a driven shaft, file a flat (or use a D shaft) for the set screw.")
    elif bore_role == "printed":
        notes.append("3D-printed holes come out about 0.1-0.2 mm small: draw a printed bore 0.2-0.3 mm over the shaft for a "
                     "slip fit and about 0.1 mm over for a press fit, or drill or ream it to size.")
    if pin_role == "shaft":
        notes.append("Precision rod and drill rod are made at nominal to about 0.01 mm under (h6, +0/-0.0005 in), so "
                     "0.245 in is far too small for a 1/4 in bore: it would rattle.")
    elif pin_role == "motor":
        notes.append("Motor shafts are nominal to slightly under (h6/h7).")
    elif pin_role == "printed" and bore_role != "printed":
        notes.append("Printed pins come out slightly large and rough: draw them 0.1-0.2 mm under a real bore.")
    return notes


def _family_sizes(kind: str) -> list[tuple[str, dict]]:
    fam = components.CATALOG.get(kind) or {}
    return list(fam.get("sizes") or [])


def _standard_shafts() -> list[tuple[str, float]]:
    out = []
    for kind in SHAFT_KINDS:
        for label, values in _family_sizes(kind):
            if "diameter" in values:
                out.append((label, float(values["diameter"])))
    return out


def _fixes(pin: FitSide, bore: FitSide, pin_role: str, bore_role: str, target: float, status: str) -> list[dict]:
    fixes: list[dict] = []
    p, b = pin.diameter_mm, bore.diameter_mm
    if status == "ok" and bore_role != "printed":
        return fixes

    # 1. Change the shaft to suit the bore: a printed pin to the printed allowance; a real shaft only to the size of a real
    #    (standard) bore, never to an odd size to suit a printed hole (change the hole instead).
    want = round(b - target, 3)
    if pin.param and want > 0 and pin_role in ("shaft", "printed", "catalogue") and (pin_role == "printed" or bore_role != "printed"):
        values = dict(pin.values, **{pin.param: want})
        if not pin.kind or _buildable(pin.kind, values) is not None:
            if pin_role == "printed":
                label = f"Shaft → {want:g} mm (printed, {target:g} mm under the bore)"
            else:
                standard = next((lab for lab, d in _standard_shafts() if abs(d - want) < .01), None)
                label = f"Shaft → {_label(want)}" + (" · standard rod" if standard else "")
            fixes.append(dict(label=label, side="pin", values={pin.param: want}))

    # 2. Change the bored part: a listed size of its family with the right bore, else re-bored where the family allows.
    if bore.param:
        if bore_role == "printed":
            current = b - p
            for clearance, what in ((.25, "slip"), (.1, "press")):
                d = round(p + clearance, 3)
                if status == "ok" and (current < .15) == (what == "press"):
                    continue
                if abs(d - b) > .005:
                    fixes.append(dict(label=f"Bore → {d:g} mm (printed {what} fit)", side="bore", values={bore.param: d}))
        elif pin_role != "printed":
            want_bore = round(p + target, 3)
            def unlike(values):
                return sum(abs(float(values[k]) - float(v)) / max(abs(float(v)), 1e-6)
                           for k, v in bore.values.items() if k in values and k != bore.param)
            sized = sorted(((label, values) for label, values in _family_sizes(bore.kind)
                            if abs(float(values.get(bore.param, -1)) - want_bore) < .01), key=lambda lv: unlike(lv[1]))
            if sized:
                label, values = sized[0]
                noun = "Bearing" if bore_role in ("bearing", "linear") else "Part"
                fixes.append(dict(label=f"{noun} → {label.split(' ·')[0]} ({_label(want_bore)} bore)", side="bore",
                                  values={k: float(v) for k, v in values.items()}))
            elif bore.kind not in TABLE_ONLY and bore_role not in ("bearing", "linear") and want_bore > 0:
                values = dict(bore.values, **{bore.param: want_bore})
                if _buildable(bore.kind, values) is not None:
                    fixes.append(dict(label=f"Bore → {_label(want_bore)}", side="bore", values={bore.param: want_bore}))
    return fixes[:3]


VERDICTS = {"ok": "Good fit", "tight": "Too tight", "loose": "Too loose", "blocked": "Won't fit"}


def _plain(status: str, pin_role: str, bore_role: str, c: float, kind_of_fit: str, mate: str) -> str:
    """One sentence for someone who is not a machinist: is this pairing right, and what happens."""
    if status == "blocked":
        return f"The shaft is {-c:.3g} mm too big for the hole, so it can't go on. Pick a matching size below."
    if status == "tight":
        if bore_role == "printed":
            return "Printed holes come out a little small, so this would be too tight to push on. Pick a printed size below."
        return f"Only {c:.3g} mm of room: it would need pressing on. Pick a size below for an easy fit."
    if status == "loose":
        return f"There is {c:.3g} mm of play, so it would wobble on the shaft. Pick a matching size below."
    if bore_role == "bearing":
        return "These are made for each other: the bearing slides onto the shaft and turns on it."
    if bore_role == "linear":
        return "These are made for each other: the linear bearing glides along the rod."
    if bore_role == "setscrew":
        return "These are made for each other: it slides on, and its set screw locks it where you want it."
    if bore_role == "printed" and mate == "fixed":
        return "Good printed press fit: push it on firmly and it stays put."
    if bore_role == "printed":
        return f"Good printed fit: {c:.2g} mm of room lets it slide on and turn."
    if pin_role == "bearing_od":
        return "Good bearing seat: press the bearing in and it stays."
    return "These sizes match."


def fit(req: FitRequest) -> dict:
    pin, bore = req.pin, req.bore
    pin_role, bore_role = _pin_role(pin), _bore_role(bore)
    target, low, high, kind_of_fit = _target(pin_role, bore_role)
    c = round(bore.diameter_mm - pin.diameter_mm, 4)
    pin_name, bore_name = pin.name or "shaft", bore.name or "bore"
    if c < -.005:
        status, summary = "blocked", f"Won't go on: the {_label(pin.diameter_mm)} shaft is {-c:.3g} mm bigger than the {_label(bore.diameter_mm)} bore"
    elif c < low:
        status = "tight"
        summary = (f"Too tight once printed: {c:.3g} mm clearance; a printed bore needs {low:g} (press) to {high:g} mm (slip)" if bore_role == "printed"
                   else f"Tight: {c:.3g} mm clearance")
    elif c > high:
        status = "loose"
        summary = f"Loose: {c:.3g} mm of play ({c / 25.4:.4f} in); {kind_of_fit} wants {low:g} to {high:g} mm" if bore_role == "printed" or pin_role == "printed" \
            else f"Loose: {c:.3g} mm ({c / 25.4:.4f} in) of play, so it will wobble; real {ROLE_NAMES.get(bore_role, 'parts')} fit within micrometres"
    else:
        status = "ok"
        if bore_role == "printed" and pin_role not in ("printed", "bearing_od"):
            kind_of_fit = "printed press fit" if c < .15 else "printed slip fit"
        summary = f"Fits: {kind_of_fit}" + (f", {c:.3g} mm clearance" if abs(c) > .001 else "")
    mate = _default_mate(pin_role, bore_role, status, c)
    return dict(
        status=status, clearance_mm=c, target_mm=target, summary=summary,
        verdict=VERDICTS[status], plain=_plain(status, pin_role, bore_role, c, kind_of_fit, mate),
        title=f"{bore_name} on {_label(pin.diameter_mm)} {pin_name}",
        notes=_notes(pin, bore, pin_role, bore_role),
        pin_role=pin_role, bore_role=bore_role,
        default_mate=mate, relation=RELATIONS[mate],
        why={"fixed": "set screw, press fit or glue holds it" if bore_role != "bearing" else "",
             "revolute": "a bearing or plain bore turns on its shaft",
             "cylindrical": "a linear bearing slides along its rod"}[mate],
        fixes=_fixes(pin, bore, pin_role, bore_role, target, status),
    )


@router.post("/fit")
def fit_route(req: FitRequest):
    try:
        return fit(req)
    except (KeyError, ValueError) as e:  # pragma: no cover - defensive
        raise HTTPException(422, str(e))
