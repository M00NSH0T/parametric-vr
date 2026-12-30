"""Standard parts that fit what is already in a project (owner, 2026-12-20: "if I'm using 1/8th shafts, I'd be able
to see 1/8th in shaft couplers, bearings, and gears that have the correct bore hole. If there's already a gear or gears
in there, then I would see compatible gears that would mate with it").

The headset sends its parts (library kind or local template, and dimensions). This module reads the shaft sizes they
use (rods and shafts, motor output shafts, slender cylinders, and the bores of gears, bearings and couplers) and the
gears they hold (module, pressure angle, teeth, helix), then offers library parts from the catalogue:

* for each shaft size: bearings, collars, couplers, gears, pulleys, wheels and supports with that bore. A listed
  standard size with that bore is offered as it is; otherwise the nearest listed size is re-bored (labelled
  "bored to") when the family is parametric. Standard bearings (bd_warehouse tables) are offered only in listed sizes.
* for each gear: gears that mesh with it (same module and pressure angle; opposite helix hand for helical and
  herringbone pairs; the paired tooth counts for bevel gears; worm and worm wheel), at 1:1, 2:1, 1:2 and 3:1, plus a
  rack and an internal ring where they apply, bored to the project's shaft.

Every suggestion is checked by the family's own validation (components.source), so it builds. Nothing is purchased
or claimed to be in stock.
"""
from __future__ import annotations

from fractions import Fraction
from math import isclose

from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, ConfigDict, Field

from . import components

router = APIRouter(prefix="/components", tags=["components"])

TOL = .03  # mm: two diameters within this are the same shaft size
MAX_SHAFTS, MAX_GEARS, MAX_ITEMS = 4, 4, 12

# Families that are shafts themselves: their diameter is a shaft size.
SHAFT_KINDS = {"precision_rod": "diameter", "hex_shaft": "across_flats", "d_shaft": "diameter", "keyed_shaft": "diameter", "lead_screw": "diameter"}
# Bores that imply a shaft (the part sits on a shaft of this size).
BORE_PARAMS = ("bore_diameter", "inner_diameter", "shaft_bore", "rod_bore")
# Shaft accessories in the order they are offered: (kind, bore parameter, what it is).
ACCESSORIES = [
    ("ball_bearing", "inner_diameter", "bearing"),
    ("std_deep_groove_ball_bearing", "inner_diameter", "bearing"),
    ("std_sealed_ball_bearing", "inner_diameter", "bearing"),
    ("flange_bearing", "inner_diameter", "bearing"),
    ("hex_bore_bearing", "inner_diameter", "bearing"),
    ("pillow_block_bearing", "shaft_bore", "bearing"),
    ("shaft_collar", "inner_diameter", "collar"),
    ("std_lock_collar", "bore_diameter", "collar"),
    ("shaft_coupler", "bore_diameter", "coupler"),
    ("std_flexible_coupler", "bore_diameter", "coupler"),
    ("jaw_coupler", "bore_diameter", "coupler"),
    ("oldham_coupler", "bore_diameter", "coupler"),
    ("gt2_pulley", "bore_diameter", "pulley"),
    ("htd_pulley", "bore_diameter", "pulley"),
    ("robot_wheel", "bore_diameter", "wheel"),
    ("round_spacer", "inner_diameter", "spacer"),
    ("linear_bearing", "inner_diameter", "linear"),
    ("sk_shaft_support", "shaft_bore", "support"),
]
# Families whose geometry is a fixed standard table: offer listed sizes only, never re-bored.
TABLE_ONLY = {"std_deep_groove_ball_bearing", "std_sealed_ball_bearing", "std_lock_collar", "std_flexible_coupler"}
# Outside sizes that must grow with a re-bored part: parameter -> minimum as a function of the bore.
WALL = {"diameter": lambda d: d * 1.8 + 3, "hub_diameter": lambda d: d * 1.8 + 3}
SPUR_LIKE = {"gear_spur", "gear_pinion", "spur_gear", "print_spur_gear"}


class ProjectPart(BaseModel):
    model_config = ConfigDict(extra="ignore", allow_inf_nan=False)
    id: str = ""
    name: str = ""
    kind: str = ""
    template: str = ""
    values: dict[str, float] = Field(default_factory=dict)


class CompatibleRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    parts: list[ProjectPart] = Field(default_factory=list, max_length=500)


def inch_label(mm: float) -> str | None:
    """'1/8 in' when the size is a common inch fraction (to 1/64 in), else None."""
    inches = mm / 25.4
    for den in (1, 2, 4, 8, 16, 32, 64):
        n = round(inches * den)
        if n > 0 and abs(inches * den - n) < .02:
            f = Fraction(n, den)
            whole, rest = divmod(f.numerator, f.denominator)
            if rest == 0:
                return f"{whole} in"
            return (f"{whole} " if whole else "") + f"{rest}/{f.denominator} in"
    return None


def size_label(mm: float) -> str:
    inch = inch_label(mm)
    return f"{mm:.3g} mm ({inch})" if inch else f"{mm:g} mm"


def _name(part: ProjectPart) -> str:
    return part.name or (part.kind or part.template or "part").replace("_", " ")


def shafts_in(parts: list[ProjectPart]) -> list[dict]:
    """Shaft sizes the project uses, strongest evidence first: shafts and rods, motor shafts, slender cylinders, bores."""
    found: list[dict] = []

    def add(d, part, how, rank):
        if not d or d <= 0:
            return
        for s in found:
            if abs(s["diameter_mm"] - d) <= TOL:
                if rank < s["rank"]:
                    s.update(rank=rank, source_id=part.id, source=_name(part), how=how)
                s["count"] += 1
                return
        found.append(dict(diameter_mm=round(d, 3), label=size_label(d), source_id=part.id, source=_name(part), how=how, rank=rank, count=1))

    for p in parts:
        v = p.values
        if p.kind in SHAFT_KINDS:
            add(v.get(SHAFT_KINDS[p.kind]), p, "shaft", 0)
        if p.template.lower() in ("cylinder", "rod") and v.get("diameter") and v.get("height", 0) >= 3 * v["diameter"]:
            add(v["diameter"], p, "rod", 0)
        if v.get("shaft_diameter") and p.kind not in SHAFT_KINDS:
            add(v["shaft_diameter"], p, "motor shaft", 1)
        for name in BORE_PARAMS:
            if name in v and p.kind not in SHAFT_KINDS and not p.kind.startswith(("std_socket", "std_hex_nut", "std_plain_washer")):
                add(v[name], p, "bore", 2)
    found.sort(key=lambda s: (s["rank"], -s["count"]))
    return [{k: s[k] for k in ("diameter_mm", "label", "source_id", "source", "how")} for s in found[:MAX_SHAFTS]]


def gears_in(parts: list[ProjectPart]) -> list[dict]:
    gears = []
    for p in parts:
        kind = p.kind or ("spur_gear" if p.template == "spur_gear" else "")
        v = p.values
        if not (kind.startswith("gear_") or kind == "spur_gear") or "module" not in v:
            continue
        gears.append(dict(id=p.id, name=_name(p), kind=kind, module=v["module"], teeth=v.get("teeth"), pressure_angle=v.get("pressure_angle", 20),
                          helix_angle=v.get("helix_angle", 0), mate_teeth=v.get("mate_teeth"), starts=v.get("starts", 1),
                          pitch_diameter=v.get("pitch_diameter"), worm_pitch_diameter=v.get("worm_pitch_diameter"), bore=v.get("bore_diameter")))
    # One entry per distinct gear (same family, module and teeth).
    seen, unique = set(), []
    for g in gears:
        key = (g["kind"], round(g["module"], 4), g["teeth"], round(g["helix_angle"] or 0, 1))
        if key not in seen:
            seen.add(key)
            unique.append(g)
    return unique[:MAX_GEARS]


def _buildable(kind: str, values: dict) -> dict | None:
    """The values the family accepts (defaults filled in), or None if it would not build."""
    try:
        _, v = components.source(kind, values)
    except (ValueError, KeyError):
        return None
    return v


def _param_range(kind: str, name: str):
    for n, _label, _default, lo, hi, _unit in components.CATALOG[kind]["params"]:
        if n == name:
            return lo, hi
    return None


def _defaults(kind: str) -> dict:
    return {n: d for n, _l, d, *_ in components.CATALOG[kind]["params"]}


def accessories(d: float) -> list[dict]:
    items = []
    for kind, bore, role in ACCESSORIES:
        if kind not in components.CATALOG:
            continue
        spec = components.CATALOG[kind]
        sizes = spec.get("sizes", [])
        exact = [(label, values) for label, values in sizes if isclose(values.get(bore, -1), d, abs_tol=TOL)]
        for label, values in exact[:2]:
            v = _buildable(kind, values)
            if v:
                items.append(dict(kind=kind, title=spec["title"], label=label, values=values, standard=True, role=role,
                                  reason=f"{size_label(d)} bore"))
        if exact or kind in TABLE_ONLY:
            continue
        rng = _param_range(kind, bore)
        if not rng or not rng[0] <= d <= rng[1]:
            continue
        # Nearest listed size with a bore at least this big keeps sensible outside sizes; else the defaults.
        larger = sorted((s for s in sizes if s[1].get(bore, 0) >= d), key=lambda s: s[1][bore])
        base_label, base = (larger[0][0], dict(larger[0][1])) if larger else (None, {})
        values = {**_defaults(kind), **base, bore: d}
        if kind == "shaft_coupler":  # a rigid coupler of the same size on both sides
            values["inner_diameter"] = d
        for name, minimum in WALL.items():
            if name in values:
                values[name] = max(values[name], round(minimum(d), 1))
        v = _buildable(kind, values)
        if not v:
            continue
        label = (f"{size_label(d)} to {size_label(d)}, rigid" if kind == "shaft_coupler"
                 else f"{base_label}, bored to {size_label(d)}" if base_label else f"{size_label(d)} bore")
        items.append(dict(kind=kind, title=spec["title"], label=label, values=values, standard=False, role=role,
                          reason=f"{size_label(d)} bore (re-bored, not a listed size)" if base_label else f"{size_label(d)} bore"))
    return items


def _gear_values(kind: str, module: float, teeth: int | None, pa: float, bore: float | None, extra: dict | None = None) -> tuple[str, dict] | None:
    """A buildable gear of this family: a listed size with that module and tooth count if there is one, else the
    family defaults set to it; bored to the shaft when it fits inside the teeth."""
    spec = components.CATALOG.get(kind)
    if not spec:
        return None
    listed = None
    for label, values in spec.get("sizes", []):
        if isclose(values.get("module", -1), module, abs_tol=1e-3) and (teeth is None or values.get("teeth") == teeth) \
                and all(isclose(values.get(k, v), v, abs_tol=1e-3) for k, v in (extra or {}).items() if k in values):
            listed = (label, dict(values))
            break
    label, values = listed if listed else (None, {**_defaults(kind), "module": module})
    if teeth is not None:
        values["teeth"] = teeth
    values["pressure_angle"] = pa
    values.update(extra or {})
    if bore and "bore_diameter" in values:
        if label and not isclose(values["bore_diameter"], bore, abs_tol=TOL):
            label = None  # re-bored: no longer the listed part
        values["bore_diameter"] = bore
        root = module * ((teeth or 0) - 2.5) if teeth else None
        if "hub_diameter" in values:
            values["hub_diameter"] = max(values["hub_diameter"], round(bore * 1.8 + 2, 1))
            if root and values["hub_diameter"] >= root:
                values["hub_height"] = 0
                values["hub_diameter"] = max(round(root * .8, 1), bore + 1) if root * .8 > bore + 1 else values["hub_diameter"]
        if root and bore > root - 2 * module:
            return None
    if not _buildable(kind, values):
        return None
    return label, values


def _ratio(a: float, b: float) -> str:
    r = b / a
    return f"{r:.3g} : 1"


def mates_for(g: dict, bore: float | None) -> list[dict]:
    m, pa, z, kind = g["module"], g["pressure_angle"], g["teeth"], g["kind"]
    items = []

    def add(fam, teeth, why, extra=None, centre=None, standard_label=None):
        made = _gear_values(fam, m, teeth, pa, bore, extra)
        if not made:
            return
        listed, values = made
        spec = components.CATALOG[fam]
        t = values.get("teeth")
        label = listed or (f"m {m:g} · {int(t)}T" if t else f"m {m:g}")
        if bore and not listed and "bore_diameter" in values:
            label += f" · {size_label(bore)} bore"
        item = dict(kind=fam, title=spec["title"], label=label, values=values, standard=bool(listed), role="gear", reason=why)
        if centre is not None:
            item["centre_distance_mm"] = round(centre, 3)
        items.append(item)

    if kind in SPUR_LIKE or kind in ("gear_helical", "gear_herringbone", "gear_cluster"):
        fam = kind if kind in ("gear_helical", "gear_herringbone") else "gear_spur"
        extra = {"helix_angle": -(g["helix_angle"] or 0)} if fam != "gear_spur" else None
        hand = " · opposite helix hand" if extra else ""
        options = []
        for mult, name in ((1, "1 : 1"), (2, "2 : 1 reduction"), (.5, "1 : 2 step-up"), (3, "3 : 1 reduction")):
            t = round(z * mult)
            if 8 <= t <= 200 and t not in [o[0] for o in options]:
                options.append((t, name))
        for t, name in options:
            add(fam, t, f"meshes with {g['name']} · {name} · centre {m * (z + t) / 2:g} mm{hand}", extra, m * (z + t) / 2)
        if fam == "gear_spur":
            add("gear_rack", None, f"rack for {g['name']} · {m * 3.14159265:.3g} mm per tooth", {"pressure_angle": pa})
            ring = max(3 * z, z + 12)
            if ring <= 300:
                add("gear_internal", ring, f"ring gear around {g['name']} · {_ratio(z, ring)} · centre {m * (ring - z) / 2:g} mm",
                    {"diameter": round(m * ring + max(8, 6 * m), 1)}, m * (ring - z) / 2)
    elif kind in ("gear_bevel", "gear_spiral_bevel"):
        if g["mate_teeth"]:
            add(kind, int(g["mate_teeth"]), f"bevel mate for {g['name']} · {_ratio(z, g['mate_teeth'])} · 90° shafts", {"mate_teeth": z})
    elif kind == "gear_miter":
        add("gear_miter", int(z), f"miter mate for {g['name']} · 1 : 1 · 90° shafts")
    elif kind == "gear_worm":
        for t in (20, 30, 40, 60):
            add("gear_worm_wheel", t, f"wheel for {g['name']} · {t / max(g['starts'], 1):g} : 1 · 90° shafts",
                {"starts": g["starts"], "worm_pitch_diameter": g["pitch_diameter"] or 12})
    elif kind == "gear_worm_wheel":
        add("gear_worm", None, f"worm for {g['name']} · {(z or 30) / max(g['starts'], 1):g} : 1",
            {"starts": g["starts"], "pitch_diameter": g["worm_pitch_diameter"] or 12})
    elif kind == "gear_rack":
        for t in (12, 20, 30):
            add("gear_spur", t, f"pinion for {g['name']} · {m * t * 3.14159265:.3g} mm per turn")
    elif kind == "gear_internal":
        for div in (3, 4):
            t = round(z / div)
            if t >= 10:
                add("gear_spur", t, f"pinion inside {g['name']} · {_ratio(t, z)} · centre {m * (z - t) / 2:g} mm", None, m * (z - t) / 2)
    return items[:MAX_ITEMS]


def compatible(parts: list[ProjectPart]) -> dict:
    shafts = shafts_in(parts)
    gears = gears_in(parts)
    groups = []
    main_bore = shafts[0]["diameter_mm"] if shafts else None
    for g in gears:
        items = mates_for(g, main_bore or g["bore"])
        if items:
            groups.append(dict(title=f"Meshes with {g['name']} (m {g['module']:g}" + (f", {int(g['teeth'])}T" if g["teeth"] else "") + ")",
                               role="gear", target_id=g["id"], items=items))
    for s in shafts:
        items = accessories(s["diameter_mm"])
        # A bore with no shaft yet: offer the shaft itself.
        if s["how"] == "bore":
            for kind in ("precision_rod", "d_shaft"):
                listed = [(l, v) for l, v in components.CATALOG[kind].get("sizes", []) if isclose(v.get("diameter", -1), s["diameter_mm"], abs_tol=TOL)]
                label, values = listed[0] if listed else (s["label"] + " × 100 mm", {**_defaults(kind), "diameter": s["diameter_mm"], "height": 100})
                if _buildable(kind, values):
                    items.insert(0, dict(kind=kind, title=components.CATALOG[kind]["title"], label=label, values=values, standard=bool(listed),
                                         role="shaft", reason="shaft for the bore of " + s["source"]))
        # Gears bored to this shaft: the project's own module(s) first, else module 1.
        modules = sorted({round(g["module"], 4) for g in gears}) or [1.0]
        for m in modules[:2]:
            for t in (12, 20, 30, 40):
                made = _gear_values("gear_spur", m, t, 20, s["diameter_mm"])
                if made:
                    listed, values = made
                    items.append(dict(kind="gear_spur", title="Spur gear", label=f"m {m:g} · {t}T · {size_label(s['diameter_mm'])} bore",
                                      values=values, standard=False, role="gear", reason=f"{size_label(s['diameter_mm'])} bore"))
        # Couplers joining a motor shaft to this shaft.
        for other in shafts:
            if other is s or other["how"] != "motor shaft" or s["how"] == "motor shaft":
                continue
            values = {"bore_diameter": other["diameter_mm"], "inner_diameter": s["diameter_mm"],
                      "diameter": max(20, round(max(other["diameter_mm"], s["diameter_mm"]) * 1.8 + 6))}
            if _buildable("shaft_coupler", values):
                items.insert(0, dict(kind="shaft_coupler", title="Shaft coupler", label=f"{size_label(other['diameter_mm'])} to {size_label(s['diameter_mm'])}",
                                     values=values, standard=False, role="coupler", reason=f"joins {other['source']} to {s['source']}"))
        if items:
            groups.append(dict(title=f"On the {s['label']} shaft ({s['how']} of {s['source']})" if s["how"] != "shaft" else f"On the {s['label']} shaft ({s['source']})",
                               role="shaft", target_id=s["source_id"], diameter_mm=s["diameter_mm"], items=items[:MAX_ITEMS * 2]))
    return dict(shafts=shafts, gears=[{k: g[k] for k in ("id", "name", "kind", "module", "teeth", "pressure_angle")} for g in gears], groups=groups,
                note="Sizes marked bored to are listed parts re-bored to your shaft; nothing here checks supplier stock.")


@router.post("/compatible")
def compatible_route(req: CompatibleRequest):
    try:
        return compatible(req.parts)
    except (ValueError, KeyError) as exc:
        raise HTTPException(422, str(exc)) from exc
