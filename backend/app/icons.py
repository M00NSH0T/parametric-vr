"""Picture icons for the parts-library menus (owner request: "the menus should be more
graphical. Gear icon for gears. Too many words").

Each family's icon is its default part, drawn isometrically in its own colours: the GLB the
sandbox exports is flat-shaded with a painter's algorithm in PIL, so no GPU or extra package
is needed. Icons are cached in ``app/data/library_icons/<kind>.png``;
``tools/render_icons.py`` fills the cache and ``GET /components/{kind}/icon`` renders a
missing one on demand.
"""
from __future__ import annotations

import io
from math import cos, radians, sin
from pathlib import Path

import numpy as np
import trimesh
from PIL import Image, ImageDraw

ICON_DIR = Path(__file__).resolve().parent / "data" / "library_icons"
SIZE = 128
ICON_LENGTH = 60  # mm of long stock shown in an icon
GREY = np.array([175, 178, 184], dtype=float)


def _triangles(glb: bytes):
    """World-space triangles (n, 3, 3) and their RGB colours (n, 3) from a binary glTF."""
    scene = trimesh.load(io.BytesIO(glb), file_type="glb", force="scene")
    tris, colours = [], []
    for node in scene.graph.nodes_geometry:
        transform, name = scene.graph[node]
        mesh = scene.geometry[name]
        if not isinstance(mesh, trimesh.Trimesh) or not len(mesh.faces):
            continue
        verts = trimesh.transform_points(mesh.vertices, transform)
        colour = GREY
        material = getattr(mesh.visual, "material", None)
        factor = getattr(material, "baseColorFactor", None)
        if factor is not None:
            colour = np.asarray(factor, dtype=float)[:3]
            if colour.max() <= 1.0:
                colour = colour * 255
        elif getattr(mesh.visual, "kind", None) == "face":
            colour = np.asarray(mesh.visual.face_colors, dtype=float)[:, :3]
        tris.append(verts[mesh.faces])
        colours.append(np.broadcast_to(colour, (len(mesh.faces), 3)))
    if not tris:
        raise ValueError("The model has no triangles to draw")
    return np.concatenate(tris), np.concatenate(colours)


def render(glb: bytes, size: int = SIZE, yaw: float = 35, pitch: float = 28, supersample: int = 3) -> bytes:
    """PNG bytes of the model seen from the front-right and above, on a transparent background."""
    tris, colours = _triangles(glb)
    # glTF is Y-up. Turn the part about Y, then tilt it toward the viewer, who looks down -Z.
    cy, sy, cp, sp = cos(radians(yaw)), sin(radians(yaw)), cos(radians(pitch)), sin(radians(pitch))
    turn = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    tilt = np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]])
    view = tris @ (tilt @ turn).T
    normals = np.cross(view[:, 1] - view[:, 0], view[:, 2] - view[:, 0])
    length = np.linalg.norm(normals, axis=1)
    keep = (length > 1e-12) & (normals[:, 2] > 0)  # facing the viewer
    if not keep.any():
        keep = length > 1e-12
    view, colours, normals = view[keep], colours[keep], normals[keep] / length[keep, None]
    light = np.array([-.35, .75, .56])
    light /= np.linalg.norm(light)
    shade = .62 + .55 * np.clip(normals @ light, 0, 1)
    # The menus sit on a dark panel: lift black-oxide and black-anodised finishes so their form reads.
    lifted = 46 + colours * (209 / 255)
    fill = np.clip(lifted * shade[:, None], 0, 255).astype(np.uint8)
    order = np.argsort(view[:, :, 2].mean(axis=1))  # far first
    lo, hi = view[:, :, :2].reshape(-1, 2).min(axis=0), view[:, :, :2].reshape(-1, 2).max(axis=0)
    span = max(hi - lo) or 1.0
    canvas = size * supersample
    scale = canvas * .86 / span
    offset = (canvas - (hi - lo) * scale) / 2
    image = Image.new("RGBA", (canvas, canvas), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    for i in order:
        xy = (view[i, :, :2] - lo) * scale + offset
        points = [(float(x), float(canvas - y)) for x, y in xy]
        colour = tuple(int(c) for c in fill[i]) + (255,)
        draw.polygon(points, fill=colour, outline=colour)
    image = image.resize((size, size), Image.LANCZOS)
    out = io.BytesIO()
    image.save(out, format="PNG", optimize=True)
    return out.getvalue()


def cached(kind: str) -> Path:
    return ICON_DIR / f"{kind}.png"


def icon_for(kind: str, refresh: bool = False) -> bytes:
    """The family's icon, building its default part and drawing it when not cached."""
    path = cached(kind)
    if path.exists() and not refresh:
        return path.read_bytes()
    from .components import CATALOG, source
    from .executor import ExecutionError, run_model_code
    # Rails, tube, pipe and lead screws come 300-500 mm long and would draw as a hairline:
    # draw a short offcut instead, falling back to the default size if that is refused.
    short = {name: ICON_LENGTH for name, label, default, *_ in CATALOG[kind]["params"]
             if label == "Length" and default > 2 * ICON_LENGTH}
    try:
        glb = run_model_code(source(kind, short)[0], None).glb
    except (ValueError, ExecutionError):
        if not short:
            raise
        glb = run_model_code(source(kind, {})[0], None).glb
    png = render(glb)
    ICON_DIR.mkdir(parents=True, exist_ok=True)
    path.write_bytes(png)
    return png
