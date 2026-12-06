"""Bounded engineering previews on actual triangle geometry in meters.

FEA: voxel-conforming linear tetrahedra, isotropic small-strain elasticity.
CFD: D3Q19 BGK lattice Boltzmann, external flow, periodic transverse boundaries.
Neither coarse mesh is a substitute for a converged engineering study.
"""
from __future__ import annotations

import warnings
from typing import Literal

import numpy as np
from pydantic import BaseModel, ConfigDict, Field, model_validator
from scipy import sparse
from scipy.sparse.linalg import MatrixRankWarning, spsolve
from scipy.spatial import cKDTree


class MeshInput(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    vertices: list[float] = Field(min_length=12, max_length=180000)
    triangles: list[int] = Field(min_length=12, max_length=360000)

    @model_validator(mode="after")
    def valid_mesh(self):
        if len(self.vertices) % 3 or len(self.triangles) % 3:
            raise ValueError("Vertices and triangle indices must be triples")
        if min(self.triangles) < 0 or max(self.triangles) >= len(self.vertices) // 3:
            raise ValueError("Triangle index outside the vertex array")
        points = np.asarray(self.vertices).reshape(-1, 3)
        if not np.isfinite(points).all() or np.any(np.ptp(points, axis=0) < 1e-6):
            raise ValueError("Provide finite, three-dimensional geometry in meters")
        if np.ptp(points, axis=0).max() > 10:
            raise ValueError("Preview geometry is limited to a 10 meter extent")
        return self


class Plane(BaseModel):
    model_config = ConfigDict(allow_inf_nan=False)
    point: list[float] = Field(min_length=3, max_length=3)
    normal: list[float] = Field(min_length=3, max_length=3)


# Typical handbook values (MatWeb-class datasheets). Printed plastics vary with
# orientation and settings; the yield values are for safety-factor previews only.
MATERIALS = {
    "PLA": dict(young_pa=3.5e9, poisson=0.36, yield_pa=50e6, density_kg_m3=1240),
    "PETG": dict(young_pa=2.1e9, poisson=0.38, yield_pa=48e6, density_kg_m3=1270),
    "ABS": dict(young_pa=2.2e9, poisson=0.35, yield_pa=40e6, density_kg_m3=1050),
    "Nylon PA12": dict(young_pa=1.7e9, poisson=0.39, yield_pa=45e6, density_kg_m3=1010),
    "Aluminium 6061-T6": dict(young_pa=68.9e9, poisson=0.33, yield_pa=276e6, density_kg_m3=2700),
    "Mild steel": dict(young_pa=200e9, poisson=0.29, yield_pa=250e6, density_kg_m3=7850),
    "Stainless 304": dict(young_pa=193e9, poisson=0.29, yield_pa=215e6, density_kg_m3=8000),
}


class AnalysisRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    kind: Literal["fea", "cfd"]
    mesh: MeshInput
    revision: int = 0
    # Cells along the longest side; 0 = automatic (finest grid within the time budget).
    resolution: int = Field(0, ge=0, le=96)
    young_pa: float = Field(3e9, ge=1e3, le=1e13)
    poisson: float = Field(0.35, ge=0, lt=0.49)
    # Optional named material (sets E, Poisson and yield unless given explicitly).
    material: str | None = None
    yield_pa: float | None = Field(None, gt=0, le=1e11)

    @model_validator(mode="after")
    def apply_material(self):
        if 0 < self.resolution < 4:
            raise ValueError("resolution is 0 (auto) or at least 4 cells")
        if self.material:
            if self.material not in MATERIALS:
                raise ValueError("Unknown material; choose one of " + ", ".join(MATERIALS))
            spec = MATERIALS[self.material]
            given = self.model_fields_set
            if "young_pa" not in given:
                self.young_pa = spec["young_pa"]
            if "poisson" not in given:
                self.poisson = spec["poisson"]
            if "yield_pa" not in given:
                self.yield_pa = spec["yield_pa"]
        return self
    force_n: list[float] = Field(default_factory=lambda: [0, -1, 0], min_length=3, max_length=3)
    support: Plane | None = None
    load: Plane | None = None
    density_kg_m3: float = Field(1.225, gt=0, le=20000)
    viscosity_m2_s: float = Field(1.5e-5, ge=1e-8, le=1)
    speed_m_s: float = Field(0.02, gt=0, le=100)
    iterations: int = Field(1000, ge=50, le=4000)  # CFD stops early once the drag settles


def mesh_arrays(mesh: MeshInput):
    points = np.array(mesh.vertices, dtype=float).reshape(-1, 3)
    # Weld imported/flat-shaded faces before checking closure.
    points, inverse = np.unique(np.round(points, 9), axis=0, return_inverse=True)
    faces = inverse[np.asarray(mesh.triangles).reshape(-1, 3)]
    valid = np.linalg.norm(np.cross(points[faces[:, 1]] - points[faces[:, 0]],
                                    points[faces[:, 2]] - points[faces[:, 0]]), axis=1) > 1e-15
    faces = faces[valid]
    edges = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), axis=1)
    _, counts = np.unique(edges, axis=0, return_counts=True)
    if not len(faces) or np.any(counts != 2):
        raise ValueError("Analysis needs a closed watertight mesh; repair open/non-manifold geometry first")
    return points, faces


def inside(points, vertices, faces):
    """Odd/even ray crossings with duplicate face-edge hits coalesced."""
    tri = vertices[faces]
    direction = np.array([1., 0.000173, 0.000317])
    e1, e2 = tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]
    h = np.cross(direction, e2)
    det = np.einsum("ij,ij->i", e1, h)
    eligible = np.abs(det) > 1e-15
    e1, e2, h, origin, det = e1[eligible], e2[eligible], h[eligible], tri[eligible, 0], det[eligible]
    result = []
    for point in points:
        s = point - origin
        u = np.einsum("ij,ij->i", s, h) / det
        q = np.cross(s, e1)
        v = q @ direction / det
        distance = np.einsum("ij,ij->i", e2, q) / det
        hits = distance[(u >= -1e-10) & (v >= -1e-10) & (u + v <= 1 + 1e-10) & (distance > 1e-10)]
        result.append(len(np.unique(np.round(hits, 9))) % 2 == 1)
    return np.array(result)


FEA_AUTO_CELLS = 8000      # estimated solid cells for an automatic stress grid (a few seconds)
FEA_MAX_BOX_CELLS = 60000  # refuse before voxelising rather than run for minutes
CFD_AUTO_RESOLUTION = 8
LATTICE_SPEED_CAP = 0.1
CFD_MAX_CELLS = 250000
# Flow domain around the body, in body lengths: upstream, downstream, each side.
CFD_UPSTREAM, CFD_DOWNSTREAM, CFD_SIDE = 1.0, 2.0, 1.0


def grid_cells(extent, resolution, padding=((0, 0, 0), (0, 0, 0))):
    dx = float(np.max(extent) / resolution)
    pad = np.asarray(padding)
    return dx, np.maximum(2, np.ceil(np.asarray(extent) / dx - 1e-9).astype(int) + pad[0] + pad[1])


def auto_resolution(mesh):
    """Finest grid whose estimated solid cell count stays inside the automatic budget. Solid
    cells (not bounding-box cells) cost solve time, so sparse parts such as a disc with a crank
    pin get a finer grid: on box cells the 4 mm pin was 2.4 cells across and read 12 % low."""
    vertices, _ = mesh_arrays(mesh)
    extent = np.ptp(vertices, axis=0)
    fraction = float(np.clip(mesh_volume(mesh) / max(float(np.prod(extent)), 1e-30), 0.05, 1))
    for resolution in range(96, 4, -1):
        box = float(np.prod(grid_cells(extent, resolution)[1]))
        if box * fraction <= FEA_AUTO_CELLS and box <= FEA_MAX_BOX_CELLS:
            return resolution
    return 4


def cfd_padding(resolution):
    return ((int(np.ceil(CFD_UPSTREAM * resolution)), int(np.ceil(CFD_SIDE * resolution)), int(np.ceil(CFD_SIDE * resolution))),
            (int(np.ceil(CFD_DOWNSTREAM * resolution)), int(np.ceil(CFD_SIDE * resolution)), int(np.ceil(CFD_SIDE * resolution))))


def voxel_grid(mesh, resolution, padding=0, fit=False, max_cells=None):
    """Cell-centred voxels. padding is cells on every side, or ((low x,y,z), (high x,y,z))."""
    vertices, faces = mesh_arrays(mesh)
    lo, hi = vertices.min(axis=0), vertices.max(axis=0)
    pad = np.broadcast_to(np.asarray(padding, dtype=int), (2, 3))
    dx, counts = grid_cells(hi - lo, resolution, pad)
    if max_cells and np.prod(counts) > max_cells:
        raise ValueError(f"Grid {resolution} needs {int(np.prod(counts))} cells (limit {max_cells}); lower the resolution or use auto")
    lo = lo - pad[0] * dx
    spacing = (hi - lo + pad[1] * dx) / counts if fit else np.full(3, dx)
    axes = [lo[i] + (np.arange(counts[i]) + 0.5) * spacing[i] for i in range(3)]
    centers = np.stack(np.meshgrid(*axes, indexing="ij"), axis=-1)
    solid = inside(centers.reshape(-1, 3), vertices, faces).reshape(tuple(counts))
    if not solid.any():
        raise ValueError("No solid resolved at this grid size; increase resolution or use a thicker part")
    return lo, spacing if fit else dx, centers, solid


def elasticity_matrix(young, poisson):
    lam = young * poisson / ((1 + poisson) * (1 - 2 * poisson))
    mu = young / (2 * (1 + poisson))
    matrix = np.zeros((6, 6))
    matrix[:3, :3] = lam
    matrix[:3, :3] += np.eye(3) * 2 * mu
    matrix[3:, 3:] = np.eye(3) * mu
    return matrix


def element_matrix(points, material):
    coefficients = np.linalg.inv(np.column_stack([np.ones(4), points]))
    gradient = coefficients[1:].T
    volume = abs(np.linalg.det(points[1:] - points[0])) / 6
    b = np.zeros((6, 12))
    for i, (x, y, z) in enumerate(gradient):
        j = i * 3
        b[:, j:j + 3] = [[x, 0, 0], [0, y, 0], [0, 0, z], [y, x, 0], [0, z, y], [z, 0, x]]
    return volume * b.T @ material @ b, b, volume


VOXEL_OFFSETS = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [1, 1, 0],
                          [0, 0, 1], [1, 0, 1], [0, 1, 1], [1, 1, 1]])
MAX_FEA_VOXELS = 12000


def _gradient_block(g):
    """6x3 strain-displacement block for a scalar field with gradient g (Voigt: xx yy zz xy yz zx)."""
    x, y, z = g
    return np.array([[x, 0, 0], [0, y, 0], [0, 0, z], [y, x, 0], [0, z, y], [z, 0, x]])


def hex_incompatible_element(size, material):
    """Eight-node brick with Wilson-Taylor incompatible modes, statically condensed.

    Linear tetrahedra (and plain trilinear bricks) lock in bending when a slender part
    has only a few cells through its thickness: a 100x10x10 mm cantilever on the default
    grid came out ~70 % too stiff. The nine internal bubble modes (1-xi^2 per axis and
    component) let a rectangular brick represent pure bending exactly, so results are
    usable with two cells through the thickness. Every voxel has the same size, so the
    24x24 matrix is computed once. Returns (K, corner stress operators (8,6,24),
    centre strain operator (6,24)).
    """
    h = np.asarray(size, dtype=float) / 2
    det = float(np.prod(h))
    corners = 2.0 * VOXEL_OFFSETS - 1

    def b_compatible(xi):
        b = np.zeros((6, 24))
        for i, c in enumerate(corners):
            g = np.array([c[0] * (1 + xi[1] * c[1]) * (1 + xi[2] * c[2]),
                          c[1] * (1 + xi[0] * c[0]) * (1 + xi[2] * c[2]),
                          c[2] * (1 + xi[0] * c[0]) * (1 + xi[1] * c[1])]) / 8 / h
            b[:, 3 * i:3 * i + 3] = _gradient_block(g)
        return b

    def b_incompatible(xi):
        b = np.zeros((6, 9))
        for m in range(3):
            g = np.zeros(3)
            g[m] = -2 * xi[m] / h[m]
            b[:, 3 * m:3 * m + 3] = _gradient_block(g)
        return b

    kcc, kci, kii = np.zeros((24, 24)), np.zeros((24, 9)), np.zeros((9, 9))
    gauss = 1 / np.sqrt(3)
    for xi in corners * gauss:
        bc, bi = b_compatible(xi), b_incompatible(xi)
        kcc += bc.T @ material @ bc * det
        kci += bc.T @ material @ bi * det
        kii += bi.T @ material @ bi * det
    recover = -np.linalg.solve(kii, kci.T)  # internal modes from corner displacements
    stiffness = kcc + kci @ recover
    stress_ops = np.array([material @ (b_compatible(c) + b_incompatible(c) @ recover) for c in corners])
    return stiffness, stress_ops, b_compatible(np.zeros(3))


def von_mises(stress):
    sx, sy, sz, txy, tyz, tzx = np.moveaxis(stress, -1, 0)
    return np.sqrt(((sx - sy)**2 + (sy - sz)**2 + (sz - sx)**2) / 2 + 3 * (txy**2 + tyz**2 + tzx**2))


def compact(**values):
    """Result dict without None entries: Unity's JsonUtility cannot hold null in a float field,
    so an unavailable value (no yield given, no frontal area) is left out instead."""
    return {key: value for key, value in values.items() if value is not None}


def mesh_volume(mesh):
    points, faces = mesh_arrays(mesh)
    tri = points[faces]
    return abs(np.einsum("ij,ij->i", tri[:, 0], np.cross(tri[:, 1], tri[:, 2])).sum() / 6)


def solve_fea(req: AnalysisRequest):
    resolution = req.resolution or auto_resolution(req.mesh)
    lo, spacing, _, solid = voxel_grid(req.mesh, resolution, fit=True, max_cells=FEA_MAX_BOX_CELLS)
    spacing = np.asarray(spacing, dtype=float)
    dx = float(max(spacing))
    cells = np.argwhere(solid)
    if len(cells) > MAX_FEA_VOXELS:
        raise ValueError(f"{len(cells)} solid cells exceed the {MAX_FEA_VOXELS} preview limit; lower the grid resolution")
    corner_coords = (cells[:, None, :] + VOXEL_OFFSETS[None]).reshape(-1, 3)
    unique, connectivity = np.unique(corner_coords, axis=0, return_inverse=True)
    connectivity = connectivity.reshape(-1, 8)
    nodes = lo + unique * spacing
    material = elasticity_matrix(req.young_pa, req.poisson)
    k_element, stress_ops, strain_op = hex_incompatible_element(spacing, material)
    dofs = (connectivity[:, :, None] * 3 + np.arange(3)).reshape(-1, 24)
    rows = np.repeat(dofs, 24, axis=1).ravel()
    cols = np.tile(dofs, (1, 24)).ravel()
    values = np.tile(k_element.ravel(), len(cells))
    size = nodes.size
    stiffness = sparse.coo_matrix((values, (rows, cols)), shape=(size, size)).tocsr()
    elements = connectivity

    def boundary(plane, high):
        if plane is None:
            target = nodes[:, 0].max() if high else nodes[:, 0].min()
            return np.flatnonzero(np.abs(nodes[:, 0] - target) < dx * 0.1)
        normal = np.asarray(plane.normal, dtype=float)
        if np.linalg.norm(normal) < 1e-8:
            raise ValueError("Boundary plane needs a nonzero normal")
        unit = normal / np.linalg.norm(normal)
        distance = np.abs((nodes - plane.point) @ unit)
        # Cells can be flat (thin plates): use the cell size along the normal so a
        # face pick does not reach through the whole thickness.
        return np.flatnonzero(distance < 0.55 * float(np.abs(unit) @ spacing))

    fixed, loaded = boundary(req.support, False), boundary(req.load, True)
    loaded = np.setdiff1d(loaded, fixed)
    if len(fixed) < 3 or np.linalg.matrix_rank(nodes[fixed] - nodes[fixed].mean(axis=0)) < 2:
        raise ValueError("Support must cover at least three non-collinear mesh nodes")
    if not len(loaded) or np.linalg.norm(req.force_n) == 0:
        raise ValueError("Choose a nonzero force and a load face separate from the support")
    # Uniform traction on the selected boundary, distributed by tributary area.
    quads = {0: [0, 2, 4, 6], 1: [1, 3, 5, 7], 2: [0, 1, 4, 5], 3: [2, 3, 6, 7], 4: [0, 1, 2, 3], 5: [4, 5, 6, 7]}
    area_of = [spacing[1] * spacing[2]] * 2 + [spacing[0] * spacing[2]] * 2 + [spacing[0] * spacing[1]] * 2
    faces = np.concatenate([elements[:, quads[f]] for f in range(6)])
    face_area = np.repeat(area_of, len(elements))
    keys, first, incidence = np.unique(np.sort(faces, axis=1), axis=0, return_index=True, return_counts=True)
    outer = first[incidence == 1]
    selected = outer[np.all(np.isin(faces[outer], loaded), axis=1)]
    weights = np.zeros(len(nodes))
    np.add.at(weights, faces[selected].ravel(), np.repeat(face_area[selected] / 4, 4))
    if weights.sum() <= 0:
        raise ValueError("Load selection must include a resolved boundary surface; refine or reselect the face")
    force = weights[:, None] / weights.sum() * np.asarray(req.force_n)
    force = force.ravel()
    fixed_dofs = (fixed[:, None] * 3 + np.arange(3)).ravel()
    free = np.setdiff1d(np.arange(size), fixed_dofs)
    displacement = np.zeros(size)
    with warnings.catch_warnings():
        warnings.simplefilter("error", MatrixRankWarning)
        try:
            displacement[free] = spsolve(stiffness[free][:, free], force[free])
        except MatrixRankWarning as exc:
            raise ValueError("Unsupported/disconnected geometry; add supports or refine the mesh") from exc
    if not np.isfinite(displacement).all():
        raise ValueError("Singular analysis; review connectivity and supports")
    residual = stiffness @ displacement - force
    u = displacement[dofs]  # (cells, 24)
    corner_stress = np.einsum("kij,nj->nki", stress_ops, u)  # (cells, 8 corners, 6)
    corner_vm = von_mises(corner_stress)
    strain = u @ strain_op.T  # centre strain (cells, 6)
    stress = strain @ material.T
    vm = corner_vm.mean(axis=1)
    # Nodal averaging (as commercial post-processors do by default): raw corner
    # extrapolation overshoots at voxel stair-steps, so peaks come from the stress
    # tensor averaged over every cell sharing a node.
    nodal = np.zeros((len(nodes), 6))
    np.add.at(nodal, elements.ravel(), corner_stress.reshape(-1, 6))
    nodal /= np.bincount(elements.ravel(), minlength=len(nodes))[:, None]
    nodal_vm = von_mises(nodal)
    # A fully fixed face also stops Poisson contraction, which concentrates stress
    # in the first cell layer; report the peak away from the supports separately.
    # The edges of a fully bonded face are singular (the value grows without bound as the grid is
    # refined: cantilever 61.6 / 63.6 / 65.8 / 67.9 MPa at grids 40-92 vs 60 MPa), so the headline
    # leaves out a fixed physical zone of 2 % of the part size around the clamped face. At coarse
    # grids that zone holds only the face's own nodes, which keeps the first interior layer in.
    zone = 0.02 * float(np.ptp(nodes, axis=0).max())
    distance, _ = cKDTree(nodes[fixed]).query(nodes, distance_upper_bound=zone * 1.0001)
    near_support = distance <= zone
    near_support[fixed] = True
    peak = float(nodal_vm.max())
    peak_away = float(nodal_vm[~near_support].max()) if (~near_support).any() else peak
    maximum = float(np.linalg.norm(displacement.reshape(-1, 3), axis=1).max())
    # Thin walls and small holes vanish below one cell: compare resolved volume.
    true_volume = mesh_volume(req.mesh)
    voxel_volume = len(cells) * float(np.prod(spacing))
    volume_error = (voxel_volume - true_volume) / true_volume
    thinnest = int(min(solid.shape))
    notes = []
    if abs(volume_error) > .1:
        notes.append(f"Resolved volume differs from the part by {volume_error*100:+.0f} %: features under one cell "
                     f"({dx*1000:.2g} mm) are missing or filled; raise the grid.")
    if thinnest < 2:
        notes.append("Fewer than two cells across the thinnest direction; results are not reliable.")
    # A small loaded feature (a pin, a tab) needs several cells across or its stress reads low.
    # Use the larger in-plane extent: a plate edge is legitimately two cells thick.
    load_normal = np.asarray(req.load.normal, dtype=float) if req.load else np.array([1., 0, 0])
    n = load_normal / np.linalg.norm(load_normal)
    u = np.cross(n, [0, 0, 1.] if abs(n[2]) < .9 else [1., 0, 0]); u /= np.linalg.norm(u)
    v = np.cross(n, u)
    load_points = nodes[np.unique(faces[selected].ravel())]
    cells_across_load = float(max(np.ptp(load_points @ u) / (np.abs(u) @ spacing),
                                  np.ptp(load_points @ v) / (np.abs(v) @ spacing)))
    if cells_across_load < 3:
        notes.append(f"The loaded face is only {cells_across_load:.0f} cell(s) across, so stress in that feature reads low; "
                     "raise the grid until the result stops changing.")
    yield_pa = req.yield_pa
    safety = yield_pa / peak_away if yield_pa and peak_away > 0 else None
    return compact(kind="fea", revision=req.revision, status="completed", method="incompatible-mode hexahedral voxel preview",
                positions=nodes[elements].mean(axis=1).ravel().tolist(), scalars=vm.tolist(), scalar_unit="Pa",
                stress=stress.ravel().tolist(), strain=strain.ravel().tolist(),
                nodes=nodes.ravel().tolist(), displacements=displacement.tolist(),
                max_displacement_m=maximum, max_stress_pa=peak_away, peak_stress_at_support_pa=peak,
                safety_factor=safety, yield_pa=yield_pa, material=req.material,
                reaction_n=residual.reshape(-1, 3)[fixed].sum(axis=0).tolist(),
                relative_residual=float(np.linalg.norm(residual[free]) / max(np.linalg.norm(force), 1e-30)),
                mesh_spacing_m=dx, resolution=resolution, auto_resolution=req.resolution == 0, elements=len(elements),
                cells_across_thinnest=thinnest, cells_across_load=cells_across_load, volume_error=volume_error, warnings=notes,
                limitations="Small-strain isotropic linear statics on a voxel approximation of the part; check that refining the grid "
                            "changes results little. Stresses are nodal-averaged; max stress leaves out a zone of 2 % of the part size "
                            "around the clamped face, where a fully fixed support is singular (that peak is reported separately).Curved holes and fillets are stair-stepped, "
                            "so their peak stress is only good to about +/-20 %: compare designs, do not certify a notch factor. "
                            "No contact, buckling, fatigue or plasticity." + ("" if not notes else " " + " ".join(notes)))


def solve_cfd(req: AnalysisRequest):
    resolution = req.resolution or CFD_AUTO_RESOLUTION
    # Room for the flow to approach and leave: the old 4-cell margin put the inlet half a
    # body length upstream and shrank the domain as the grid was refined.
    lo, dx, centers, solid = voxel_grid(req.mesh, resolution, padding=cfd_padding(resolution), max_cells=CFD_MAX_CELLS)
    # Cubic lattice, flow in +X; half-way bounce-back on the links into solid voxels.
    c = np.array([[0, 0, 0], [1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1],
                  [1, 1, 0], [-1, -1, 0], [1, -1, 0], [-1, 1, 0], [1, 0, 1], [-1, 0, -1],
                  [1, 0, -1], [-1, 0, 1], [0, 1, 1], [0, -1, -1], [0, 1, -1], [0, -1, 1]])
    weights = np.array([1/3] + [1/18]*6 + [1/36]*12)
    opposite = [int(np.flatnonzero(np.all(c == -v, axis=1))[0]) for v in c]
    # Lattice Mach about 0.17 at the cap: ~3 % compressibility error, but steady low-Re
    # flow settles 2.5x sooner than at 0.04 and stays stable at higher Reynolds numbers.
    lattice_speed = min(LATTICE_SPEED_CAP, req.speed_m_s * dx / req.viscosity_m2_s / 6)
    dt = lattice_speed * dx / req.speed_m_s
    tau = 0.5 + 3 * req.viscosity_m2_s * dt / dx**2
    if tau < 0.505 or lattice_speed < 1e-7:
        raise ValueError("Flow is unresolved on this grid; lower speed, increase viscosity, or refine resolution")

    def equilibrium(rho, velocity):
        cu = np.einsum("qa,...a->q...", c, velocity)
        return weights[:, None, None, None] * rho * (1 + 3*cu + 4.5*cu**2 - 1.5*np.sum(velocity**2, axis=-1))

    fluid = ~solid
    # wall[i]: fluid cells whose upstream neighbour along c_i is solid. After streaming, the
    # population arriving there is replaced by the one that left towards the wall (half-way
    # bounce-back), so the body reflects exactly what reaches it and conserves mass.
    wall = [np.roll(solid, tuple(direction), axis=(0, 1, 2)) & fluid for direction in c]
    inlet_u = np.zeros((1, *solid.shape[1:], 3)); inlet_u[..., 0] = lattice_speed
    velocity = np.zeros((*solid.shape, 3)); velocity[..., 0] = lattice_speed; velocity[solid] = 0
    f = equilibrium(np.ones(solid.shape), velocity)
    rest = equilibrium(np.ones(solid.shape), np.zeros_like(velocity))
    previous = velocity.copy(); change = 1.; converged = False
    force_history = []
    # Velocity inlet and pressure outlet both reflect sound, so a weak standing wave rides on
    # the steady flow: judge convergence on the drag averaged over 50-step windows and report
    # fields averaged over the last window.
    # Velocity inlet + pressure outlet make a quarter-wave resonator (period 4 L / c_s): each
    # window is half a period and results average the last two windows (one full period).
    window = max(25, int(np.ceil(2 * solid.shape[0] * np.sqrt(3))))
    sums, averaged, last_window, drag_windows = None, None, None, []
    # Sponge over the last half of the wake: pull density (pressure) towards the outlet value
    # without touching velocity, so reflected sound dies instead of sloshing for thousands of steps.
    sponge_cells = max(2, solid.shape[0] - (int(np.ceil((CFD_UPSTREAM + 1 + CFD_DOWNSTREAM / 2) * resolution))))
    ramp = (0.3 * np.linspace(0, 1, sponge_cells) ** 2)[None, :, None, None]
    for iteration in range(req.iterations):
        rho = f.sum(axis=0)
        velocity = np.einsum("q...,qa->...a", f, c) / rho[..., None]
        velocity[solid] = 0
        sums = (rho.copy(), velocity.copy()) if sums is None else (sums[0] + rho, sums[1] + velocity)
        target = equilibrium(rho, velocity)
        post = f - (f - target) / tau
        tail_u = velocity[-sponge_cells:]
        post[:, -sponge_cells:] -= ramp * (target[:, -sponge_cells:] - equilibrium(np.ones(tail_u.shape[:-1]), tail_u))
        streamed = np.empty_like(f)
        for i, direction in enumerate(c):
            streamed[i] = np.roll(post[i], tuple(direction), axis=(0, 1, 2))
        # Momentum exchange: each bounced population hands 2 f c to the body.
        force = np.zeros(3)
        for i in range(1, 19):
            reflected = post[opposite[i]][wall[i]]
            streamed[i][wall[i]] = reflected
            force += 2 * reflected.sum() * c[opposite[i]]
            streamed[i][solid] = rest[i][solid]
        force_history.append(force)
        # Velocity inlet (density taken from the first interior plane) and a fixed-pressure outlet.
        streamed[:, :1] = equilibrium(streamed[:, 1:2].sum(axis=0), inlet_u)
        outlet_rho = np.ones_like(rho[-1:])
        outlet_u = np.einsum("q...,qa->...a", streamed[:, -2:-1], c) / streamed[:, -2:-1].sum(axis=0)[..., None]
        streamed[:, -1:] = equilibrium(outlet_rho, outlet_u)
        f = streamed
        if not np.isfinite(f).all() or rho.min() < 0.2 or rho.max() > 5:
            raise ValueError("Flow solve diverged; revise speed, viscosity, or grid")
        if iteration % window == window - 1:
            current = (sums[0] / window, sums[1] / window)
            sums = None
            averaged = current if last_window is None else ((current[0] + last_window[0]) / 2, (current[1] + last_window[1]) / 2)
            last_window = current
            change = float(np.linalg.norm(averaged[1] - previous) / max(np.linalg.norm(averaged[1]), 1e-20))
            previous = averaged[1]
            drag_windows.append(np.mean(force_history[-window:], axis=0)[0])
            periods = [(a + b) / 2 for a, b in zip(drag_windows[1:], drag_windows[2:])]  # skip start-up window
            if len(periods) >= 3:
                recent = periods[-3:]
                spread = (max(recent) - min(recent)) / max(abs(recent[-1]), 1e-30)
                # The far field keeps creeping viscously for many more steps, but the drag
                # (what the user reads) has settled once three period averages agree within 1 %.
                if spread < 0.01:
                    converged = True
                    break
    if averaged is None:
        rho = f.sum(axis=0)
        averaged = (rho, np.einsum("q...,qa->...a", f, c) / rho[..., None])
    rho = averaged[0]
    velocity = averaged[1] * dx / dt
    velocity[solid] = 0
    pressure = (rho - 1) * req.density_kg_m3 * (dx / dt)**2 / 3
    # Lattice force -> newtons: mass unit rho dx^3, acceleration dx / dt^2. Averaged over the
    # last fifth of the run to smooth start-up waves.
    complete = len(drag_windows) * window
    recent_force = force_history[max(0, complete - 2 * window):complete] or force_history
    force_n = np.mean(recent_force, axis=0) * req.density_kg_m3 * dx**4 / dt**2
    shadow = solid.any(axis=0)
    frontal_area = float(shadow.sum()) * dx * dx
    blockage = float(shadow.mean())
    dynamic = 0.5 * req.density_kg_m3 * req.speed_m_s**2
    drag_coefficient = float(force_n[0] / (dynamic * frontal_area)) if frontal_area > 0 else None
    notes = []
    if blockage > 0.05:
        notes.append(f"The body blocks {blockage*100:.0f} % of the flow cross-section and the sides are periodic, so drag "
                     "reads high (a row of copies, not one part in open air); compare designs at the same grid.")
    if not converged:
        notes.append("Flow did not settle within the iteration limit; raise iterations before trusting forces.")
    sample = np.zeros_like(solid); sample[::2, ::2, ::2] = True; sample &= ~solid
    return compact(kind="cfd", revision=req.revision, status="completed", method="D3Q19 voxel external-flow preview",
                positions=centers[sample].ravel().tolist(), scalars=np.linalg.norm(velocity[sample], axis=1).tolist(),
                vectors=velocity[sample].ravel().tolist(), pressure_pa=pressure[sample].tolist(), scalar_unit="m/s",
                converged=converged, relative_change=change, iterations=iteration+1, simulated_time_s=(iteration+1)*dt,
                mesh_spacing_m=dx, resolution=resolution, lattice_speed=lattice_speed,
                reynolds=req.speed_m_s * np.ptp(np.asarray(req.mesh.vertices).reshape(-1, 3), axis=0).max() / req.viscosity_m2_s,
                force_n=force_n.tolist(), drag_n=float(force_n[0]), frontal_area_m2=frontal_area,
                drag_history_n=[float(d) * req.density_kg_m3 * dx**4 / dt**2 for d in drag_windows],
                drag_coefficient=drag_coefficient, blockage=blockage, warnings=notes,
                limitations="Low-Mach laminar external flow in +X; periodic transverse boundaries, voxel no-slip surfaces. "
                            "Drag comes from momentum exchange at the voxel surface. Convergence and domain/grid sensitivity "
                            "required; no turbulence or fluid-structure coupling." + ("" if not notes else " " + " ".join(notes)))
