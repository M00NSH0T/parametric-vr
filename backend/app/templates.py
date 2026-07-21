"""Canned parametric templates.

These serve two purposes:
 1. AI-free fallback: prompts like "3/4 inch socket wrench" work with no API key.
 2. Few-shot examples embedded in the LLM prompt so generated code follows
    the same PARAMS/build contract.
"""
from __future__ import annotations

import re

SOCKET_WRENCH = '''
from build123d import *

# All linear dimensions in mm unless the unit says otherwise.
PARAMS = [
    {"name": "drive_size",      "label": "Drive size",      "value": 0.75, "unit": "in", "min": 0.125, "max": 1.5, "step": 0.125},
    {"name": "handle_length",   "label": "Handle length",   "value": 250,  "unit": "mm", "min": 80,  "max": 600},
    {"name": "handle_diameter", "label": "Handle diameter", "value": 22,   "unit": "mm", "min": 10,  "max": 40},
    {"name": "head_height",     "label": "Head height",     "value": 14,   "unit": "mm", "min": 8,   "max": 40},
]

def build(p):
    drive_mm = p["drive_size"] * 25.4
    head_d = max(drive_mm * 2.0, p["handle_diameter"] * 1.4)
    head_h = max(p["head_height"], drive_mm * 0.8)

    # ratchet head
    head = Cylinder(head_d / 2, head_h)
    # square drive peg on top
    peg_h = drive_mm * 0.9
    peg = Pos(0, 0, head_h / 2 + peg_h / 2) * Box(drive_mm, drive_mm, peg_h)
    # neck + handle along +X
    neck_len = head_d * 0.6
    neck = Pos(head_d / 2 + neck_len / 2 - 2, 0, 0) * Rot(0, 90, 0) * Cylinder(p["handle_diameter"] * 0.35, neck_len)
    handle_start = head_d / 2 + neck_len - 4
    handle = Pos(handle_start + p["handle_length"] / 2, 0, 0) * Rot(0, 90, 0) * \\
        Cylinder(p["handle_diameter"] / 2, p["handle_length"])
    # rounded butt end
    butt = Pos(handle_start + p["handle_length"], 0, 0) * Sphere(p["handle_diameter"] / 2)
    return head + peg + neck + handle + butt
'''

WASHER = '''
from build123d import *

PARAMS = [
    {"name": "outer_diameter", "label": "Outer diameter", "value": 20,  "unit": "mm", "min": 3, "max": 200},
    {"name": "inner_diameter", "label": "Inner diameter", "value": 10.5,"unit": "mm", "min": 1, "max": 195},
    {"name": "thickness",      "label": "Thickness",      "value": 2,   "unit": "mm", "min": 0.3, "max": 20},
]

def build(p):
    outer = Cylinder(p["outer_diameter"] / 2, p["thickness"])
    hole = Cylinder(min(p["inner_diameter"], p["outer_diameter"] - 0.5) / 2, p["thickness"] + 2)
    return outer - hole
'''

HEX_BOLT = '''
from build123d import *
from math import cos, pi

PARAMS = [
    {"name": "thread_diameter", "label": "Thread diameter", "value": 8,  "unit": "mm", "min": 2, "max": 48},
    {"name": "length",          "label": "Shank length",    "value": 40, "unit": "mm", "min": 5, "max": 300},
    {"name": "head_across_flats","label": "Head across flats","value": 13,"unit": "mm", "min": 4, "max": 75},
    {"name": "head_height",     "label": "Head height",     "value": 5.3,"unit": "mm", "min": 1.5, "max": 40},
]

def build(p):
    circum_r = p["head_across_flats"] / (2 * cos(pi / 6))
    head = extrude(RegularPolygon(circum_r, 6), amount=p["head_height"])
    shank = Pos(0, 0, -p["length"] / 2) * Cylinder(p["thread_diameter"] / 2, p["length"])
    # small chamfer-ish tip
    tip = Pos(0, 0, -p["length"]) * Cone(p["thread_diameter"] / 2, p["thread_diameter"] * 0.35, 2)
    return head + shank + tip
'''

WINE_GLASS = '''
from build123d import *

PARAMS = [
    {"name": "total_height",   "label": "Total height",   "value": 200, "unit": "mm", "min": 80,  "max": 400},
    {"name": "base_diameter",  "label": "Base diameter",  "value": 75,  "unit": "mm", "min": 30,  "max": 150},
    {"name": "stem_diameter",  "label": "Stem diameter",  "value": 8,   "unit": "mm", "min": 3,   "max": 30},
    {"name": "stem_height",    "label": "Stem height",    "value": 90,  "unit": "mm", "min": 20,  "max": 250},
    {"name": "bowl_diameter",  "label": "Bowl diameter",  "value": 85,  "unit": "mm", "min": 30,  "max": 160},
    {"name": "wall_thickness", "label": "Wall thickness", "value": 1.5, "unit": "mm", "min": 0.7, "max": 6},
]

def build(p):
    base_r = p["base_diameter"] / 2
    stem_r = p["stem_diameter"] / 2
    bowl_r = p["bowl_diameter"] / 2
    base_h = max(3.0, p["total_height"] * 0.02)
    bowl_h = max(20.0, p["total_height"] - p["stem_height"] - base_h)
    bowl_z = base_h + p["stem_height"]

    outline = Polyline(
        (0.1, 0),
        (base_r, 0),
        (base_r * 0.95, base_h),
        (stem_r, base_h + p["stem_height"] * 0.3),
        (stem_r, bowl_z),
        (bowl_r, bowl_z + bowl_h * 0.35),
        (bowl_r * 0.8, bowl_z + bowl_h),
        (bowl_r * 0.8 - p["wall_thickness"], bowl_z + bowl_h),
        (bowl_r - p["wall_thickness"], bowl_z + bowl_h * 0.35),
        (0.1, bowl_z + bowl_h * 0.1),
        (0.1, 0),
    )
    face = make_face(Plane.XZ * outline)
    return revolve(face, Axis.Z)
'''

_TEMPLATES: list[tuple[re.Pattern, str, str]] = [
    (re.compile(r"socket|wrench|ratchet", re.I), "socket wrench", SOCKET_WRENCH),
    (re.compile(r"washer", re.I), "washer", WASHER),
    (re.compile(r"bolt|screw", re.I), "hex bolt", HEX_BOLT),
    (re.compile(r"wine\s*glass|goblet", re.I), "wine glass", WINE_GLASS),
]

# fraction/decimal like "3/4 inch", "0.5 in", '1/2"'
_INCH_RE = re.compile(r"(\d+\s*/\s*\d+|\d*\.?\d+)\s*(?:inch|inches|in\b|\")", re.I)


def match_template(prompt: str) -> tuple[str, str] | None:
    """Return (name, code) for a canned template matching the prompt, else None."""
    for pattern, name, code in _TEMPLATES:
        if pattern.search(prompt):
            return name, code
    return None


def extract_inches(prompt: str) -> float | None:
    m = _INCH_RE.search(prompt)
    if not m:
        return None
    raw = m.group(1).replace(" ", "")
    if "/" in raw:
        num, den = raw.split("/")
        return float(num) / float(den)
    return float(raw)


def few_shot_examples() -> str:
    return f"Example 1 — socket wrench:\n{SOCKET_WRENCH}\n\nExample 2 — wine glass:\n{WINE_GLASS}"
