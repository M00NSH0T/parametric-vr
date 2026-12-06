"""2-D engineering drawings (SVG) of stored CAD models.

GET /cad/models/{model_id}/drawing rebuilds the exact solid (STEP through the sandboxed
executor), then projects it with OpenCascade hidden-line removal in a second subprocess
(crash and timeout isolation, the same reason model code runs out of process) and lays out
one A3 sheet: front, top and right views in third-angle projection, aligned, plus an
isometric view. Visible edges are solid, hidden edges dashed. Each orthographic view carries
dimension lines for its two overall extents, the isometric view and the title block carry
width x depth x height, and circular holes get diameter callouts.
"""
from __future__ import annotations

import datetime as _dt
import json
import logging
import math
import re
import subprocess
import sys
import tempfile
from pathlib import Path
from urllib.parse import quote
from xml.sax.saxutils import escape

from build123d import GeomType, PositionMode, Vector
from fastapi import APIRouter, HTTPException
from fastapi.responses import Response

from . import store
from .executor import ExecutionError, _subprocess_env, run_model_code

log = logging.getLogger("parametric-vr.drawings")
router = APIRouter(prefix="/cad", tags=["CAD drawings"])

BACKEND_DIR = Path(__file__).resolve().parent.parent
DRAW_TIMEOUT_S = 120

# Sheet (mm, SVG user units = mm, y down). A3 landscape with a 10 mm border.
SHEET_W, SHEET_H = 420.0, 297.0
BORDER = 10.0
TITLE_W, TITLE_H = 180.0, 40.0
PAD = 22.0  # room around each view for dimensions and its caption
DIM_OFFSET = 8.0
ARROW_L, ARROW_W = 2.5, 0.45
SCALES = (20, 10, 5, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01, 0.005, 0.002, 0.001)

# Viewing direction (from the part toward the viewer) and the sheet's up direction, in the
# CAD frame (Z up, X width, Y depth). Third angle: top above front, right view to its right.
VIEWS = {
    "front": ((0, -1, 0), (0, 0, 1)),
    "top": ((0, 0, 1), (0, 1, 0)),
    "right": ((1, 0, 0), (0, 0, 1)),
    "isometric": ((1, -1, 1), (0, 0, 1)),
}
CAPTIONS = {"front": "FRONT", "top": "TOP", "right": "RIGHT", "isometric": "ISOMETRIC"}


# ---------------------------------------------------------------- geometry helpers

def _fmt(value: float) -> str:
    text = f"{value:.2f}".rstrip("0").rstrip(".")
    return "0" if text in ("-0", "") else text


def _frame(direction, up) -> tuple[Vector, Vector, Vector]:
    """Projector axes as OpenCascade's HLR builds them (gp_Ax2 with a Y direction)."""
    d = Vector(*direction).normalized()
    x = Vector(*up).cross(d).normalized()
    return d, x, d.cross(x)


def _polyline(edge, step: float) -> list[tuple[float, float]]:
    """2-D points of a projected edge: exact for lines, sampled for curves."""
    if edge.geom_type == GeomType.LINE:
        ts = (0.0, 1.0)
    else:
        n = max(16, min(160, math.ceil(edge.length / step)))
        ts = [i / n for i in range(n + 1)]
    return [(p.X, p.Y) for p in (edge.position_at(t, PositionMode.PARAMETER) for t in ts)]


def _project(shape, center: Vector, direction, up, reach: float, step: float):
    d, x_axis, y_axis = _frame(direction, up)
    visible, hidden = shape.project_to_viewport(center + d * reach, up, center)
    lines = {"visible": [], "hidden": []}
    for key, edges in (("visible", visible), ("hidden", hidden)):
        for edge in edges:
            if edge.length > 1e-9:
                lines[key].append(_polyline(edge, step))
    return lines, x_axis, y_axis


def _holes(shape) -> list[dict]:
    """Concave cylindrical surfaces closing at least 3/4 of a turn, grouped by axis line."""
    from OCP.BRepTools import BRepTools

    groups: dict[tuple, dict] = {}
    for face in shape.faces().filter_by(GeomType.CYLINDER):
        try:
            umin, umax, vmin, vmax = BRepTools.UVBounds_s(face.wrapped)
            radius = face.radius
            axis = face.axis_of_rotation
            point = face.position_at(0.5, 0.5)
            normal = face.normal_at(point)
        except Exception:  # odd trims: skip the callout, never the drawing
            continue
        d = axis.direction.normalized()
        foot = axis.position + d * (point - axis.position).dot(d)
        if normal.dot(point - foot) >= 0:
            continue  # convex: a boss or rounded edge, not a hole
        if next((c for c in (d.X, d.Y, d.Z) if abs(c) > 1e-6), 1) < 0:
            d = -d  # one sign per axis line
            vmin, vmax = -vmax, -vmin
        base = axis.position - d * axis.position.dot(d)  # axis point nearest the origin
        key =(round(radius, 3), round(d.X, 3), round(d.Y, 3), round(d.Z, 3),
               round(base.X, 2), round(base.Y, 2), round(base.Z, 2))
        offset = axis.position.dot(d)  # surface v runs along the axis from axis.position
        group =groups.setdefault(key, dict(diameter=2 * radius, direction=d, point=base,
                                            angle=0.0, lo=math.inf, hi=-math.inf))
        group["angle"] += abs(umax - umin)
        group["lo"] = min(group["lo"], offset + vmin)
        group["hi"] = max(group["hi"], offset + vmax)
    return [g for g in groups.values() if g["angle"] >= 1.5 * math.pi]


def _hole_callouts(holes: list[dict], bounds) -> list[dict]:
    """One callout per diameter, axis direction and depth: count, then THRU when the bore
    spans the part along an axis-aligned direction, DEPTH for a shorter axis-aligned bore."""
    callouts: dict[tuple, dict] = {}
    for hole in holes:
        d = hole["direction"]
        extent = None
        for axis_vec, lo, hi in (((1, 0, 0), bounds.min.X, bounds.max.X), ((0, 1, 0), bounds.min.Y, bounds.max.Y),
                                 ((0, 0, 1), bounds.min.Z, bounds.max.Z)):
            if abs(abs(d.dot(Vector(*axis_vec))) - 1) < 1e-6:
                extent = hi - lo
        length = hole["hi"] - hole["lo"]
        suffix = "" if extent is None else " THRU" if length >= extent - 0.01 else f" DEPTH {_fmt(length)}"
        key = (round(hole["diameter"], 2), round(d.X, 3), round(d.Y, 3), round(d.Z, 3), suffix)
        entry = callouts.setdefault(key, dict(diameter=hole["diameter"], direction=d, points=[], suffix=suffix))
        entry["points"].append(hole["point"] + d * ((hole["lo"] + hole["hi"]) / 2))
    out = []
    for entry in callouts.values():
        count = len(entry["points"])
        text = (f"{count}× " if count > 1 else "") + f"⌀{_fmt(entry['diameter'])}" + entry["suffix"]
        out.append(dict(entry, text=text))
    return out


# ---------------------------------------------------------------- SVG helpers

def _a(value: float) -> str:
    return f"{value:.3f}".rstrip("0").rstrip(".")


def _line(x0, y0, x1, y1) -> str:
    return f'<line x1="{_a(x0)}" y1="{_a(y0)}" x2="{_a(x1)}" y2="{_a(y1)}"/>'


def _text(x, y, text, size=3.0, anchor="start", weight=None, rotate=None, css=None) -> str:
    attrs = f'x="{_a(x)}" y="{_a(y)}" font-size="{_a(size)}" text-anchor="{anchor}" fill="#000" stroke="none"'
    if weight:
        attrs += f' font-weight="{weight}"'
    if rotate is not None:
        attrs += f' transform="rotate({_a(rotate)} {_a(x)} {_a(y)})"'
    if css:
        attrs += f' class="{css}"'
    return f"<text {attrs}>{escape(text)}</text>"


def _arrow(tip_x, tip_y, dx, dy) -> str:
    """Filled arrowhead with its tip at (tip_x, tip_y) pointing along (dx, dy)."""
    bx, by = tip_x - dx * ARROW_L, tip_y - dy * ARROW_L
    px, py = -dy * ARROW_W, dx * ARROW_W
    return (f'<polygon points="{_a(tip_x)},{_a(tip_y)} {_a(bx + px)},{_a(by + py)} '
            f'{_a(bx - px)},{_a(by - py)}"/>')


def _dim_h(x0, x1, y_edge, y_line, value) -> list[str]:
    sign = 1 if y_line > y_edge else -1
    out = [_line(x0, y_edge + sign, x0, y_line + sign * 1.5), _line(x1, y_edge + sign, x1, y_line + sign * 1.5),
           _line(x0, y_line, x1, y_line), _arrow(x0, y_line, -1, 0), _arrow(x1, y_line, 1, 0)]
    out.append(_text((x0 + x1) / 2, y_line - 1.0, _fmt(value), anchor="middle", css="dim"))
    return out


def _dim_v(y0, y1, x_edge, x_line, value) -> list[str]:
    sign = 1 if x_line > x_edge else -1
    out = [_line(x_edge + sign, y0, x_line + sign * 1.5, y0), _line(x_edge + sign, y1, x_line + sign * 1.5, y1),
           _line(x_line, y0, x_line, y1), _arrow(x_line, y0, 0, -1), _arrow(x_line, y1, 0, 1)]
    out.append(_text(x_line - 1.0, (y0 + y1) / 2, _fmt(value), anchor="middle", rotate=-90, css="dim"))
    return out


def _path(points, to_sheet) -> str:
    pts = [to_sheet(u, v) for u, v in points]
    d = "M" + " L".join(f"{_a(x)} {_a(y)}" for x, y in pts)
    return f'<path d="{d}"/>'


def _clean_name(name: str, limit: int = 50) -> str:
    text = re.sub(r"\s+", " ", re.sub(r"[\x00-\x1f\x7f]+", " ", str(name or ""))).strip() or "Part"
    return text if len(text) <= limit else text[:limit - 1].rstrip() + "…"


def _scale_label(scale: float) -> str:
    if scale >= 1:
        return f"{_fmt(scale)}:1"
    return f"1:{_fmt(1 / scale)}"


# ---------------------------------------------------------------- sheet

def render_drawing(shape, name: str = "Part", *, params: list[dict] | None = None,
                   model_id: str | None = None, today: str | None = None) -> str:
    """SVG sheet (A3 landscape, mm) of a build123d shape. Raises ValueError if empty."""
    bounds = shape.bounding_box()
    width, depth, height = bounds.size.X, bounds.size.Y, bounds.size.Z
    largest = max(width, depth, height)
    if not math.isfinite(largest) or largest <= 1e-6:
        raise ValueError("The part has no measurable geometry to draw.")
    center = bounds.center()
    step = largest / 300

    projected = {}
    for key, (direction, up) in VIEWS.items():
        lines, x_axis, y_axis = _project(shape, center, direction, up, 10 * largest + 100, step)
        if not lines["visible"] and not lines["hidden"]:
            raise ValueError("Hidden-line projection produced no edges.")
        if key == "isometric":
            us = [u for poly in lines["visible"] + lines["hidden"] for u, _ in poly]
            vs = [v for poly in lines["visible"] + lines["hidden"] for _, v in poly]
            box = (min(us), max(us), min(vs), max(vs))
        else:  # exact extents from the solid, so aligned views share them exactly
            corners = [Vector(x, y, z) - center for x in (bounds.min.X, bounds.max.X)
                       for y in (bounds.min.Y, bounds.max.Y) for z in (bounds.min.Z, bounds.max.Z)]
            us = [c.dot(x_axis) for c in corners]
            vs = [c.dot(y_axis) for c in corners]
            box = (min(us), max(us), min(vs), max(vs))
        projected[key] = dict(lines=lines, x_axis=x_axis, y_axis=y_axis, box=box)

    iso_w = projected["isometric"]["box"][1] - projected["isometric"]["box"][0]
    iso_h = projected["isometric"]["box"][3] - projected["isometric"]["box"][2]

    # Largest standard scale that fits the 2 x 2 grid above the title-block strip.
    area_x, area_y = BORDER, BORDER
    area_w, area_h = SHEET_W - 2 * BORDER, SHEET_H - 2 * BORDER - TITLE_H
    col2, row1 = max(depth, iso_w), max(depth, iso_h)
    fit = min((area_w - 4 * PAD) / (width + col2), (area_h - 4 * PAD) / (row1 + height))
    scale = next((s for s in SCALES if s <= fit * (1 + 1e-9)), fit)
    c1, c2, r1, r2 = width * scale, col2 * scale, row1 * scale, height * scale
    gx = area_x + (area_w - (c1 + c2 + 4 * PAD)) / 2
    gy = area_y + (area_h - (r1 + r2 + 4 * PAD)) / 2
    rects = {  # left, top, width, height on the sheet
        "front": (gx + PAD, gy + 3 * PAD + r1, c1, r2),
        "top": (gx + PAD, gy + PAD + r1 - depth * scale, c1, depth * scale),
        "right": (gx + 3 * PAD + c1, gy + 3 * PAD + r1, depth * scale, r2),
        "isometric": (gx + 3 * PAD + c1 + (c2 - iso_w * scale) / 2, gy + PAD + (r1 - iso_h * scale) / 2,
                      iso_w * scale, iso_h * scale),
    }

    holes = _holes(shape)
    callouts = _hole_callouts(holes, bounds)
    size_text = f"{_fmt(width)} × {_fmt(depth)} × {_fmt(height)} mm"
    extents = {"front": ("W", width, "H", height), "top": ("W", width, "D", depth), "right": ("D", depth, "H", height)}

    body: list[str] = []
    for key, view in projected.items():
        left, top, w, h = rects[key]
        u0, u1, v0, v1 = view["box"]

        def to_sheet(u, v, left=left, top=top, u0=u0, v1=v1):
            return left + (u - u0) * scale, top + (v1 - v) * scale

        group = [f'<g id="view-{key}" class="view" data-view="{key}">']
        group.append('<g class="hidden" fill="none" stroke="#000" stroke-width="0.25" stroke-dasharray="2.5 1.2">')
        group += [_path(p, to_sheet) for p in view["lines"]["hidden"]]
        group.append("</g>")
        group.append('<g class="visible" fill="none" stroke="#000" stroke-width="0.5">')
        group += [_path(p, to_sheet) for p in view["lines"]["visible"]]
        group.append("</g>")

        dims: list[str] = []
        caption_y = top + h + 7
        if key == "front":
            dims += _dim_h(left, left + w, top + h, top + h + DIM_OFFSET, width)
            dims += _dim_v(top, top + h, left, left - DIM_OFFSET, height)
            caption_y = top + h + DIM_OFFSET + 8
        elif key == "top":
            dims += _dim_h(left, left + w, top, top - DIM_OFFSET, width)
            dims += _dim_v(top, top + h, left, left - DIM_OFFSET, depth)
        elif key == "right":
            dims += _dim_h(left, left + w, top + h, top + h + DIM_OFFSET, depth)
            dims += _dim_v(top, top + h, left + w, left + w + DIM_OFFSET, height)
            caption_y = top + h + DIM_OFFSET + 8

        # Hole callouts on the first orthographic view that looks down the hole axis.
        if key != "isometric":
            d_view = Vector(*VIEWS[key][0]).normalized()
            for callout in callouts:
                if callout.get("placed") or abs(abs(callout["direction"].dot(d_view)) - 1) > 1e-3:
                    continue
                callout["placed"] = key
                p = callout["points"][0] - center
                cx, cy = to_sheet(p.dot(view["x_axis"]), p.dot(view["y_axis"]))
                r = callout["diameter"] / 2 * scale
                sx, sy = cx + r * 0.7071, cy - r * 0.7071
                ex, ey = sx + 7, sy - 7
                dims += [_line(sx, sy, ex, ey), _line(ex, ey, ex + 3, ey), _arrow(sx, sy, -0.7071, 0.7071),
                         _text(ex + 4, ey + 1, callout["text"], size=2.8, css="hole-callout")]

        if dims:
            group.append('<g class="dimensions" fill="#000" stroke="#000" stroke-width="0.18">')
            group += dims
            group.append("</g>")
        if key == "isometric":
            extent_text = f"W × D × H  {size_text}"
        else:
            a, av, b, bv = extents[key]
            extent_text = f"{a} {_fmt(av)} × {b} {_fmt(bv)} mm"
        group.append('<g class="caption" fill="#000" stroke="none">')
        group.append(_text(left + w / 2, caption_y, CAPTIONS[key], size=3.5, anchor="middle", weight="bold"))
        group.append(_text(left + w / 2, caption_y + 4, extent_text, size=2.5, anchor="middle", css="overall"))
        group.append("</g></g>")
        body.append("\n".join(group))

    # Title block (bottom right) and notes (bottom left).
    tx, ty = SHEET_W - BORDER - TITLE_W, SHEET_H - BORDER - TITLE_H
    date_text = today or _dt.date.today().isoformat()
    title = [f'<g id="title-block" fill="none" stroke="#000" stroke-width="0.35">',
             f'<rect x="{_a(tx)}" y="{_a(ty)}" width="{_a(TITLE_W)}" height="{_a(TITLE_H)}"/>',
             _line(tx, ty + 14, tx + TITLE_W, ty + 14), _line(tx, ty + 27, tx + TITLE_W, ty + 27),
             _line(tx + 80, ty + 14, tx + 80, ty + TITLE_H), _line(tx + 130, ty + 14, tx + 130, ty + TITLE_H),
             '<g fill="#000" stroke="none">',
             _text(tx + 2, ty + 3.5, "PART", size=2),
             _text(tx + 2, ty + 10.5, _clean_name(name), size=5, weight="bold", css="part-name")]
    cells = [(tx, ty + 14, "SIZE (W × D × H)", size_text), (tx + 80, ty + 14, "UNITS", "mm"),
             (tx + 130, ty + 14, "SCALE", _scale_label(scale)), (tx, ty + 27, "DATE", date_text),
             (tx + 80, ty + 27, "PROJECTION", "THIRD ANGLE"), (tx + 130, ty + 27, "SHEET", "A3  1/1")]
    for x, y, label, value in cells:
        title.append(_text(x + 2, y + 3.5, label, size=2))
        title.append(_text(x + 2, y + 10, value, size=3.2, css="title-value"))
    title.append("</g>")
    # Third-angle symbol: cone side view on the left, end view (two circles) on the right.
    sx, sy = tx + 119, ty + 33.5
    title += [f'<polygon points="{_a(sx - 9)},{_a(sy - 2)} {_a(sx - 3)},{_a(sy - 3.5)} '
              f'{_a(sx - 3)},{_a(sy + 3.5)} {_a(sx - 9)},{_a(sy + 2)}" stroke-width="0.25"/>',
              f'<circle cx="{_a(sx + 4)}" cy="{_a(sy)}" r="3.5" stroke-width="0.25"/>',
              f'<circle cx="{_a(sx + 4)}" cy="{_a(sy)}" r="2" stroke-width="0.25"/>', "</g>"]

    notes = ["ALL DIMENSIONS IN MILLIMETRES. DO NOT SCALE THE DRAWING.",
             "HIDDEN EDGES DASHED. THIRD-ANGLE PROJECTION. OVERALL " + size_text + " (W × D × H)."]
    if callouts:
        notes.append(_clean_name("HOLES: " + "; ".join(c["text"] for c in callouts) + ".", 120))
    listed = []
    for p in (params or [])[:12]:
        if isinstance(p, dict) and isinstance(p.get("value"), (int, float)) and not isinstance(p.get("value"), bool):
            listed.append(f"{p.get('name')} {_fmt(float(p['value']))}" + (f" {p['unit']}" if p.get("unit") else ""))
    if listed:
        more = " …" if len(params) > 12 else ""
        notes.append(_clean_name("PARAMETERS: " + ", ".join(listed) + more, 120))
    if model_id:
        notes.append(f"SOURCE: ParametricVR model {model_id}")
    note_block = ['<g id="notes" fill="#000" stroke="none">', _text(BORDER + 4, ty + 5, "NOTES", size=3, weight="bold")]
    for i, note in enumerate(notes):
        note_block.append(_text(BORDER + 4, ty + 10 + i * 5, f"{i + 1}. {note}", size=2.5))
    note_block.append("</g>")

    title_text = escape(_clean_name(name)) + " — drawing"
    return "\n".join([
        '<?xml version="1.0" encoding="UTF-8"?>',
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{_a(SHEET_W)}mm" height="{_a(SHEET_H)}mm" '
        f'viewBox="0 0 {_a(SHEET_W)} {_a(SHEET_H)}" font-family="Arial, Helvetica, sans-serif" '
        'stroke-linecap="round" stroke-linejoin="round">',
        f"<title>{title_text}</title>",
        f'<rect width="{_a(SHEET_W)}" height="{_a(SHEET_H)}" fill="#fff"/>',
        f'<rect id="border" x="{_a(BORDER)}" y="{_a(BORDER)}" width="{_a(SHEET_W - 2 * BORDER)}" '
        f'height="{_a(SHEET_H - 2 * BORDER)}" fill="none" stroke="#000" stroke-width="0.5"/>',
        *body, *title, *note_block, "</svg>", ""])


# ---------------------------------------------------------------- API

def _parse_values(raw: str | None) -> dict[str, float]:
    if raw is None or not raw.strip():
        return {}
    try:
        data = json.loads(raw)
    except ValueError as exc:
        raise HTTPException(400, "values must be a JSON object of parameter name to number") from exc
    if not isinstance(data, dict) or len(data) > 200:
        raise HTTPException(400, "values must be a JSON object of parameter name to number")
    out = {}
    for key, value in data.items():
        if (not isinstance(key, str) or len(key) > 80 or isinstance(value, bool)
                or not isinstance(value, (int, float)) or not math.isfinite(value)):
            raise HTTPException(400, f"values[{str(key)[:40]!r}] must be a finite number")
        out[key] = float(value)
    return out


def _attachment(name: str) -> str:
    clean = re.sub(r"[\x00-\x1f\x7f]+", " ", name).strip() or "model"
    ascii_name = re.sub(r"[^A-Za-z0-9 ._()-]+", "_", clean).strip(" ._") or "model"
    return (f'attachment; filename="{ascii_name[:80]}_drawing.svg"; '
            f"filename*=UTF-8''{quote(clean + '_drawing.svg', safe='')}")


def _render_isolated(step_path: Path, svg_path: Path, job: dict) -> str:
    job_path = step_path.parent / "drawing_job.json"
    job_path.write_text(json.dumps(dict(job, step_path=str(step_path), svg_path=str(svg_path))), encoding="utf-8")
    try:
        proc = subprocess.run([sys.executable, "-m", "app.drawings", str(job_path)],
                              capture_output=True, text=True, encoding="utf-8", errors="replace",
                              timeout=DRAW_TIMEOUT_S, env=_subprocess_env(), cwd=BACKEND_DIR)
    except subprocess.TimeoutExpired as exc:
        raise HTTPException(422, f"Drawing projection exceeded {DRAW_TIMEOUT_S} s; simplify the part") from exc
    if proc.returncode != 0 or not svg_path.is_file():
        tail = (proc.stderr or proc.stdout or "").strip().splitlines()
        log.warning("Drawing failed: %s", (proc.stderr or "")[-2000:])
        reason = tail[-1][-200:] if tail else f"exit {proc.returncode}"
        raise HTTPException(422, "Drawing could not be generated: " + reason)
    return svg_path.read_text(encoding="utf-8")


@router.get("/models/{model_id}/drawing", response_class=Response)
def model_drawing(model_id: str, values: str | None = None, format: str = "svg") -> Response:
    """Three aligned third-angle views plus an isometric view, as an A3 SVG sheet."""
    if format != "svg":
        raise HTTPException(400, "format must be 'svg'")
    loaded = store.load(model_id)
    if loaded is None:
        raise HTTPException(404, "Unknown exact CAD model")
    name, code, params = loaded
    current = {p["name"]: p["value"] for p in params}
    current.update(_parse_values(values))
    with tempfile.TemporaryDirectory(prefix="pvr_drawing_") as tmp:
        step_path = Path(tmp) / "model.step"
        try:
            result = run_model_code(code, current, export_step=step_path)
        except (ExecutionError, subprocess.TimeoutExpired) as exc:
            raise HTTPException(422, "Stored model could not be rebuilt with these values") from exc
        if not step_path.is_file():
            raise HTTPException(422, "The model produced no exact solid to draw")
        svg = _render_isolated(step_path, Path(tmp) / "drawing.svg", dict(
            name=name, params=result.params, model_id=model_id, date=_dt.date.today().isoformat()))
    return Response(content=svg.encode("utf-8"), media_type="image/svg+xml",
                    headers={"Content-Disposition": _attachment(name)})


def _main(job_path: str) -> int:
    """Subprocess entry: STEP in, SVG out (python -m app.drawings job.json)."""
    from build123d import import_step

    job = json.loads(Path(job_path).read_text(encoding="utf-8"))
    shape = import_step(job["step_path"])
    svg = render_drawing(shape, job.get("name") or "Part", params=job.get("params"),
                         model_id=job.get("model_id"), today=job.get("date"))
    Path(job["svg_path"]).write_text(svg, encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(_main(sys.argv[1]))
