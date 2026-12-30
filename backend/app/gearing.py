"""Gear specs, mesh rules and gear-train ratios for the parts library.

Every gear family in ``library_gears`` is described here by the specs that decide what it
meshes with: module (mm of pitch diameter per tooth), pressure angle, helix angle and hand,
tooth count, and for worms the number of starts. ``mesh`` says whether two gears mesh and
gives the centre distance, ratio, direction and an efficiency estimate; ``train`` chains
meshes, shared shafts and gearboxes into one overall ratio, output speed and torque.

Conventions: ratio = driver speed / driven speed (a 2:1 reduction has ratio 2, the output
turns at half the speed with about twice the torque). Helix angles are signed: positive is
right hand. Efficiencies are typical textbook values (assumptions, shown as such).
"""
from __future__ import annotations

from math import atan, atan2, cos, degrees, pi, radians, sin, tan

from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, ConfigDict, Field

router = APIRouter(prefix="/gearing", tags=["Gearing"])

# Gear family → how it meshes. Gearboxes and planetary sets carry their own ratio.
EXTERNAL = {"print_spur_gear", "print_herringbone_gear", "gear_spur", "gear_pinion", "gear_helical", "gear_herringbone", "gear_cluster", "gear_sector", "gear_worm_wheel"}
KINDS = {**{k: "external" for k in EXTERNAL}, "gear_internal": "internal", "gear_rack": "rack", "gear_bevel": "bevel",
         "gear_miter": "bevel", "gear_spiral_bevel": "bevel", "gear_worm": "worm", "gear_planetary_set": "planetary",
         "gear_cycloidal_disc": "cycloidal", "spur_gear": "external"}
GEARBOXES = {"gearbox_planetary", "gearbox_worm", "gearbox_spur", "gearbox_bevel", "gearbox_harmonic", "gearbox_cycloidal"}
EFFICIENCY = {"external": .98, "internal": .98, "rack": .97, "bevel": .97}
FRICTION = .05  # steel worm on bronze wheel, lubricated (assumed)


def is_gear(kind: str) -> bool:
    return kind in KINDS or kind in GEARBOXES


def spec(kind: str, v: dict) -> dict:
    """The meshing specs of one part, from its family and parameter values."""
    g = dict(kind=kind, type=KINDS.get(kind, "gearbox" if kind in GEARBOXES else None))
    if g["type"] is None:
        raise ValueError(f"{kind} is not a gear")
    g["module"] = v.get("module", 1.0)
    g["pressure_angle"] = v.get("pressure_angle", 20.0)
    g["helix_angle"] = v.get("helix_angle", 0.0)
    g["teeth"] = int(round(v.get("teeth", 0)))
    if kind == "gear_cluster":
        g["teeth_small"] = int(round(v["small_teeth"]))
    if kind == "gear_worm":
        g["starts"] = int(round(v["starts"]))
        g["pitch_diameter"] = v["pitch_diameter"]
        g["lead_angle"] = degrees(atan(g["starts"] * g["module"] / v["pitch_diameter"]))
        g["helix_angle"] = g["lead_angle"]
    elif kind == "gear_worm_wheel":
        g["starts"] = int(round(v["starts"]))
        g["lead_angle"] = degrees(atan(g["starts"] * g["module"] / v["worm_pitch_diameter"]))
        g["helix_angle"] = g["lead_angle"]
    elif kind in ("gear_bevel", "gear_spiral_bevel"):
        g["mate_teeth"] = int(round(v["mate_teeth"]))
    elif kind == "gear_miter":
        g["mate_teeth"] = g["teeth"]
    if g["type"] in ("external", "internal", "bevel") or kind == "gear_worm_wheel":
        beta = radians(g["helix_angle"]) if kind not in ("gear_worm_wheel",) else 0
        transverse = g["module"] / cos(beta) if kind != "gear_worm_wheel" else g["module"]
        g["pitch_diameter"] = transverse * g["teeth"]
        g["outside_diameter"] = g["pitch_diameter"] + (-2 if g["type"] == "internal" else 2) * g["module"]
    if g["type"] == "planetary":
        ring = int(round(v["sun_teeth"] + 2 * v["planet_teeth"]))
        g.update(sun=int(round(v["sun_teeth"])), planet=int(round(v["planet_teeth"])), ring=ring, ratio=1 + ring / v["sun_teeth"])
    if g["type"] == "cycloidal":
        g["ratio"] = int(round(v["pins"])) - 1
    if g["type"] == "gearbox":
        g["ratio"] = gearbox_ratio(kind, v)
    return g


def gearbox_ratio(kind: str, v: dict) -> float:
    if kind == "gearbox_planetary":
        stage = 1 + (v["sun_teeth"] + 2 * v["planet_teeth"]) / v["sun_teeth"]
        return stage ** int(round(v["stages"]))
    if kind == "gearbox_worm":
        return v["wheel_teeth"] / v["starts"]
    if kind == "gearbox_spur":
        return (v["gear_teeth"] / v["pinion_teeth"]) ** int(round(v["stages"]))
    if kind == "gearbox_bevel":
        return v["gear_teeth"] / v["pinion_teeth"]
    if kind == "gearbox_harmonic":
        return v["flexspline_teeth"] / v["tooth_difference"]
    if kind == "gearbox_cycloidal":
        return v["pins"] - 1
    raise ValueError(f"{kind} is not a gearbox")


def gearbox_efficiency(kind: str, v: dict) -> float:
    if kind == "gearbox_planetary":
        return .97 ** int(round(v["stages"]))
    if kind == "gearbox_worm":
        lead = atan(v["starts"] * v.get("module", 1) / v.get("worm_pitch_diameter", 16))
        return worm_efficiency(lead)
    if kind == "gearbox_spur":
        return .98 ** int(round(v["stages"]))
    return {"gearbox_bevel": .97, "gearbox_harmonic": .80, "gearbox_cycloidal": .90}[kind]


def worm_efficiency(lead_angle_rad: float) -> float:
    """Worm driving the wheel: tan(lead) / tan(lead + friction angle)."""
    phi = atan(FRICTION)
    return tan(lead_angle_rad) / tan(lead_angle_rad + phi)


def mesh(a: dict, b: dict) -> dict:
    """Whether gear ``a`` (driver) meshes with gear ``b`` (driven), and how.

    Returns ok, issues (why not), centre_distance_mm (for parallel / crossed axes),
    shaft_angle_deg, ratio (driver / driven speed), reverses (direction), efficiency.
    """
    issues = []
    ta, tb = a["type"], b["type"]
    pair = {ta, tb}
    if "planetary" in pair or "cycloidal" in pair or "gearbox" in pair:
        return dict(ok=False, issues=["Planetary sets, cycloidal discs and gearboxes carry their own ratio; chain them as a stage"],
                    centre_distance_mm=None, shaft_angle_deg=None, ratio=None, reverses=None, efficiency=None)
    if abs(a["module"] - b["module"]) > 1e-6 and not ({ta, tb} == {"worm", "external"}):
        issues.append(f"Modules differ ({a['module']:g} vs {b['module']:g} mm): only gears of the same module mesh")
    if abs(a["pressure_angle"] - b["pressure_angle"]) > 1e-6:
        issues.append(f"Pressure angles differ ({a['pressure_angle']:g}° vs {b['pressure_angle']:g}°)")
    za, zb = a["teeth"], b["teeth"]
    result = dict(centre_distance_mm=None, shaft_angle_deg=0.0, reverses=True, efficiency=.98)
    if pair <= {"external"}:
        ha, hb = a["helix_angle"], b["helix_angle"]
        if a["kind"] == "gear_worm_wheel" or b["kind"] == "gear_worm_wheel":
            if abs(ha) > .05 or abs(hb) > .05:
                issues.append("A worm wheel meshes with a worm of its own starts and diameter, not with another helical gear")
        if abs(ha + hb) < .05 and (abs(ha) > .05):
            beta = radians(abs(ha))
            result["centre_distance_mm"] = a["module"] * (za + zb) / (2 * cos(beta))
        elif abs(ha) < .05 and abs(hb) < .05:
            result["centre_distance_mm"] = a["module"] * (za + zb) / 2
        elif abs(ha - hb) < .05:
            # same hand: crossed helical (shaft angle = sum of the helix angles)
            result["shaft_angle_deg"] = abs(ha + hb)
            result["centre_distance_mm"] = a["module"] * (za / cos(radians(ha)) + zb / cos(radians(hb))) / 2
            result["efficiency"] = .90
            result["reverses"] = None
        else:
            issues.append("Parallel helical gears need the same helix angle with opposite hands (one right, one left)")
        result["ratio"] = zb / za
        result["efficiency"] = result.get("efficiency", .98) if abs(ha) < .05 else min(result["efficiency"], .98)
    elif pair == {"external", "internal"}:
        pinion, ring = (a, b) if ta == "external" else (b, a)
        if abs(pinion["helix_angle"] - ring["helix_angle"]) > .05:
            issues.append("An internal gear needs the same helix angle and the same hand as its pinion")
        if ring["teeth"] - pinion["teeth"] < 10:
            issues.append(f"Ring needs at least 10 more teeth than the pinion to avoid tip interference ({ring['teeth']} − {pinion['teeth']})")
        result.update(centre_distance_mm=pinion["module"] * (ring["teeth"] - pinion["teeth"]) / 2, reverses=False, ratio=zb / za)
    elif pair == {"external", "rack"}:
        pinion = a if ta == "external" else b
        travel = pi * pinion["module"] * pinion["teeth"]
        result.update(ratio=None, reverses=None, efficiency=.97, travel_per_rev_mm=travel,
                      centre_distance_mm=pinion["pitch_diameter"] / 2)  # pinion axis to the rack pitch line
    elif pair == {"bevel"}:
        if a["mate_teeth"] != zb or b["mate_teeth"] != za:
            issues.append(f"Bevel gears are cut as a pair: {za}T is made for a {a['mate_teeth']}T mate and {zb}T for a {b['mate_teeth']}T mate")
        result.update(shaft_angle_deg=90.0, ratio=zb / za, efficiency=.97, reverses=None,
                      pitch_cone_deg=(degrees(atan2(za, zb)), degrees(atan2(zb, za))))
    elif pair == {"worm", "external"}:
        worm, wheel = (a, b) if ta == "worm" else (b, a)
        if wheel["kind"] != "gear_worm_wheel":
            issues.append("A worm drives a worm wheel (cut with the worm's lead angle), not a spur gear")
        else:
            if abs(worm["module"] - wheel["module"]) > 1e-6:
                issues.append(f"Worm axial module {worm['module']:g} must equal the wheel module {wheel['module']:g}")
            if worm["starts"] != wheel["starts"]:
                issues.append(f"Wheel is cut for a {wheel['starts']}-start worm; this worm has {worm['starts']} starts")
            if abs(worm["lead_angle"] - wheel["lead_angle"]) > .25:
                issues.append(f"Lead angles differ ({worm['lead_angle']:.1f}° vs {wheel['lead_angle']:.1f}°): match the worm pitch diameter")
        lead = radians(worm["lead_angle"])
        wheel_teeth = wheel["teeth"]
        efficiency = worm_efficiency(lead)
        driver_is_worm = a is worm
        result.update(shaft_angle_deg=90.0, centre_distance_mm=(worm["pitch_diameter"] + wheel["module"] * wheel_teeth) / 2,
                      ratio=wheel_teeth / worm["starts"] if driver_is_worm else worm["starts"] / wheel_teeth,
                      efficiency=efficiency if driver_is_worm else 0.0, reverses=None,
                      self_locking=lead < atan(FRICTION))
        if not driver_is_worm and lead < atan(FRICTION):
            issues.append("This worm drive is self-locking: the wheel cannot drive the worm")
    else:
        issues.append(f"A {ta} gear does not mesh with a {tb} gear")
        result["ratio"] = None
    result["ok"] = not issues
    result["issues"] = issues
    return result


def describe(kind: str, v: dict) -> str:
    """One line for the part's notes: the specs that decide what it meshes with."""
    g = spec(kind, v)
    m, pa = g["module"], g["pressure_angle"]
    if g["type"] == "gearbox":
        return f"ratio {g['ratio']:.4g} : 1 (output turns {1/g['ratio']:.3g}× input speed with ≈{g['ratio']*gearbox_efficiency(kind, v):.3g}× torque, assumed efficiency {gearbox_efficiency(kind, v):.0%})"
    if g["type"] == "planetary":
        return (f"module {m:g}, {pa:g}° · sun {g['sun']}T, planets {g['planet']}T, ring {g['ring']}T: ring fixed, sun in, carrier out = "
                f"{g['ratio']:.4g} : 1")
    if g["type"] == "cycloidal":
        return f"{int(v['pins'])} pins, {int(v['pins'])-1} lobes: {g['ratio']} : 1 with the pin ring fixed and the disc's eccentric input"
    if g["type"] == "rack":
        return f"module {m:g}, {pa:g}°: meshes with any module-{m:g}, {pa:g}° pinion; travel per pinion turn = π·{m:g}·teeth mm"
    if g["type"] == "worm":
        return (f"module {m:g} axial, {g['starts']} start(s), Ø{g['pitch_diameter']:g} pitch, lead angle {g['lead_angle']:.1f}°: drives a module-{m:g} "
                f"worm wheel cut for {g['starts']} start(s) and this diameter; ratio = wheel teeth / {g['starts']}"
                + ("; self-locking" if radians(g['lead_angle']) < atan(FRICTION) else ""))
    hand = "" if abs(g["helix_angle"]) < .05 else f", {abs(g['helix_angle']):g}° {'right' if g['helix_angle'] > 0 else 'left'} hand"
    text = f"module {m:g}, {pa:g}°{hand} · {g['teeth']}T, pitch Ø{g['pitch_diameter']:.2f} mm"
    if g["type"] == "internal":
        return text + f": meshes inside with module-{m:g} pinions of ≤ {g['teeth']-10}T; centre distance = {m:g}·(ring − pinion)/2"
    if g["type"] == "bevel":
        return text + f": pairs with a {g['mate_teeth']}T module-{m:g} bevel at 90°, ratio {g['mate_teeth']/g['teeth']:.3g}"
    if kind == "gear_worm_wheel":
        return text + f": driven by a module-{m:g} worm with {g['starts']} start(s), lead {g['lead_angle']:.1f}°; ratio {g['teeth']/g['starts']:.3g} : 1"
    mate = "opposite-hand" if hand else "spur"
    return text + f": meshes with any module-{m:g}, {pa:g}° {mate} gear; centre distance = {m:g}·(z1+z2)/2" + (
        f"/cos {abs(g['helix_angle']):g}°" if hand else "") + " mm; ratio = driven teeth / driver teeth"


def train(stages: list[dict], input_rpm: float = 0, input_torque_nm: float = 0) -> dict:
    """Chain stages. Each stage is ``{"driver": part, "driven": part}`` (a mesh) or
    ``{"gearbox": part}``; parts are ``{"kind", "values"}``. Consecutive stages are on the
    same shaft (the previous driven gear's shaft carries the next driver)."""
    ratio, efficiency, direction, details, issues = 1.0, 1.0, 1, [], []
    for i, stage in enumerate(stages, 1):
        if "gearbox" in stage:
            part = stage["gearbox"]
            g = spec(part["kind"], part["values"])
            if g["type"] not in ("gearbox", "planetary", "cycloidal"):
                raise ValueError(f"Stage {i}: {part['kind']} is not a gearbox")
            stage_ratio = g["ratio"]
            stage_eff = gearbox_efficiency(part["kind"], part["values"]) if g["type"] == "gearbox" else .97 if g["type"] == "planetary" else .90
            ratio *= stage_ratio
            efficiency *= stage_eff
            details.append(dict(stage=i, ratio=stage_ratio, efficiency=stage_eff, reverses=False))
            continue
        a = spec(stage["driver"]["kind"], stage["driver"]["values"])
        b = spec(stage["driven"]["kind"], stage["driven"]["values"])
        m = mesh(a, b)
        issues += [f"Stage {i}: {text}" for text in m["issues"]]
        if m.get("ratio") is None:
            if m.get("travel_per_rev_mm"):
                details.append(dict(stage=i, travel_per_rev_mm=m["travel_per_rev_mm"]))
                continue
            continue
        ratio *= m["ratio"]
        efficiency *= m["efficiency"] or 0
        if m["reverses"]:
            direction = -direction
        details.append(dict(stage=i, ratio=m["ratio"], efficiency=m["efficiency"], reverses=m["reverses"],
                            centre_distance_mm=m["centre_distance_mm"], shaft_angle_deg=m["shaft_angle_deg"]))
    output = dict(ratio=ratio, efficiency=efficiency, same_direction=direction > 0, stages=details, issues=issues, ok=not issues)
    if input_rpm:
        output["output_rpm"] = input_rpm / ratio
    if input_torque_nm:
        output["output_torque_nm"] = input_torque_nm * ratio * efficiency
    return output


class Part(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    kind: str
    values: dict[str, float] = Field(default_factory=dict)


class MeshRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    driver: Part
    driven: Part


class Stage(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    driver: Part | None = None
    driven: Part | None = None
    gearbox: Part | None = None


class TrainRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    stages: list[Stage] = Field(min_length=1, max_length=20)
    input_rpm: float = Field(0, ge=0, le=1e6)
    input_torque_nm: float = Field(0, ge=0, le=1e6)


def _values(part: Part) -> dict:
    from .components import CATALOG
    if part.kind not in CATALOG:
        raise HTTPException(422, f"Unknown library part {part.kind!r}")
    values = {name: default for name, _, default, *_ in CATALOG[part.kind]["params"]}
    values.update(part.values)
    return dict(kind=part.kind, values=values)


@router.post("/mesh")
def check_mesh(req: MeshRequest):
    try:
        a, b = _values(req.driver), _values(req.driven)
        return mesh(spec(a["kind"], a["values"]), spec(b["kind"], b["values"]))
    except (KeyError, ValueError) as exc:
        raise HTTPException(422, str(exc)) from exc


@router.post("/train")
def gear_train(req: TrainRequest):
    stages = []
    for stage in req.stages:
        if stage.gearbox is not None:
            stages.append(dict(gearbox=_values(stage.gearbox)))
        elif stage.driver is not None and stage.driven is not None:
            stages.append(dict(driver=_values(stage.driver), driven=_values(stage.driven)))
        else:
            raise HTTPException(422, "Each stage is a gearbox or a driver/driven pair")
    try:
        return train(stages, req.input_rpm, req.input_torque_nm)
    except (KeyError, ValueError) as exc:
        raise HTTPException(422, str(exc)) from exc
