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


class AnalysisRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    kind: Literal["fea", "cfd"]
    mesh: MeshInput
    revision: int = 0
    resolution: int = Field(8, ge=4, le=18)
    young_pa: float = Field(3e9, ge=1e3, le=1e13)
    poisson: float = Field(0.35, ge=0, lt=0.49)
    force_n: list[float] = Field(default_factory=lambda: [0, -1, 0], min_length=3, max_length=3)
    support: Plane | None = None
    load: Plane | None = None
    density_kg_m3: float = Field(1.225, gt=0, le=20000)
    viscosity_m2_s: float = Field(1.5e-5, ge=1e-8, le=1)
    speed_m_s: float = Field(0.02, gt=0, le=100)
    iterations: int = Field(400, ge=50, le=2000)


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


def voxel_grid(mesh, resolution, padding=0, fit=False):
    vertices, faces = mesh_arrays(mesh)
    lo, hi = vertices.min(axis=0), vertices.max(axis=0)
    dx = float((hi - lo).max() / resolution)
    lo = lo - padding * dx
    counts = np.maximum(2, np.ceil((hi - lo) / dx).astype(int) + padding)
    spacing = (hi - lo) / counts if fit else np.full(3, dx)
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


def solve_fea(req: AnalysisRequest):
    lo, spacing, _, solid = voxel_grid(req.mesh, req.resolution, fit=True)
    dx = float(max(spacing))
    node_map, nodes, elements = {}, [], []
    # Six compatible tetrahedra around each voxel's 000--111 diagonal.
    pattern = [(0, 1, 3, 7), (0, 3, 2, 7), (0, 2, 6, 7),
               (0, 6, 4, 7), (0, 4, 5, 7), (0, 5, 1, 7)]
    offsets = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [1, 1, 0],
                        [0, 0, 1], [1, 0, 1], [0, 1, 1], [1, 1, 1]])
    for cell in np.argwhere(solid):
        ids = []
        for coord in cell + offsets:
            key = tuple(coord)
            if key not in node_map:
                node_map[key] = len(nodes)
                nodes.append(lo + coord * spacing)
            ids.append(node_map[key])
        elements.extend([[ids[i] for i in tetra] for tetra in pattern])
    nodes, elements = np.array(nodes), np.array(elements)
    material = elasticity_matrix(req.young_pa, req.poisson)
    rows, cols, values, strain_matrices = [], [], [], []
    for element in elements:
        k, b, _ = element_matrix(nodes[element], material)
        dofs = (element[:, None] * 3 + np.arange(3)).ravel()
        rows.extend(np.repeat(dofs, 12)); cols.extend(np.tile(dofs, 12)); values.extend(k.ravel())
        strain_matrices.append(b)
    size = nodes.size
    stiffness = sparse.coo_matrix((values, (rows, cols)), shape=(size, size)).tocsr()

    def boundary(plane, high):
        if plane is None:
            target = nodes[:, 0].max() if high else nodes[:, 0].min()
            return np.flatnonzero(np.abs(nodes[:, 0] - target) < dx * 0.1)
        normal = np.asarray(plane.normal, dtype=float)
        if np.linalg.norm(normal) < 1e-8:
            raise ValueError("Boundary plane needs a nonzero normal")
        distance = np.abs((nodes - plane.point) @ (normal / np.linalg.norm(normal)))
        return np.flatnonzero(distance < dx * 0.55)

    fixed, loaded = boundary(req.support, False), boundary(req.load, True)
    loaded = np.setdiff1d(loaded, fixed)
    if len(fixed) < 3 or np.linalg.matrix_rank(nodes[fixed] - nodes[fixed].mean(axis=0)) < 2:
        raise ValueError("Support must cover at least three non-collinear mesh nodes")
    if not len(loaded) or np.linalg.norm(req.force_n) == 0:
        raise ValueError("Choose a nonzero force and a load face separate from the support")
    force = np.zeros((len(nodes), 3))
    # Uniform traction on the selected boundary, distributed by tributary area.
    boundary_faces = np.concatenate([elements[:, [0, 1, 2]], elements[:, [0, 1, 3]],
                                      elements[:, [0, 2, 3]], elements[:, [1, 2, 3]]])
    boundary_faces, incidence = np.unique(np.sort(boundary_faces, axis=1), axis=0, return_counts=True)
    boundary_faces = boundary_faces[(incidence == 1) & np.all(np.isin(boundary_faces, loaded), axis=1)]
    weights = np.zeros(len(nodes))
    for face in boundary_faces:
        area = np.linalg.norm(np.cross(nodes[face[1]] - nodes[face[0]], nodes[face[2]] - nodes[face[0]])) / 2
        weights[face] += area / 3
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
    strain, stress = [], []
    for element, b in zip(elements, strain_matrices):
        eps = b @ displacement.reshape(-1, 3)[element].ravel()
        strain.append(eps); stress.append(material @ eps)
    stress, strain = np.array(stress), np.array(strain)
    sx, sy, sz, txy, tyz, tzx = stress.T
    vm = np.sqrt(((sx - sy)**2 + (sy - sz)**2 + (sz - sx)**2) / 2 + 3 * (txy**2 + tyz**2 + tzx**2))
    maximum = float(np.linalg.norm(displacement.reshape(-1, 3), axis=1).max())
    return dict(kind="fea", revision=req.revision, status="completed", method="linear tetrahedral voxel preview",
                positions=nodes[elements].mean(axis=1).ravel().tolist(), scalars=vm.tolist(), scalar_unit="Pa",
                stress=stress.ravel().tolist(), strain=strain.ravel().tolist(),
                nodes=nodes.ravel().tolist(), displacements=displacement.tolist(),
                max_displacement_m=maximum, max_stress_pa=float(vm.max()),
                reaction_n=residual.reshape(-1, 3)[fixed].sum(axis=0).tolist(),
                relative_residual=float(np.linalg.norm(residual[free]) / max(np.linalg.norm(force), 1e-30)),
                mesh_spacing_m=dx, elements=len(elements),
                limitations="Small-strain isotropic linear statics; voxel boundaries; run mesh convergence. No nonlinear contact or failure prediction.")


def solve_cfd(req: AnalysisRequest):
    lo, dx, centers, solid = voxel_grid(req.mesh, req.resolution, padding=4)
    # Cubic lattice, flow in +X; opposite populations bounce on solid voxels.
    c = np.array([[0, 0, 0], [1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1],
                  [1, 1, 0], [-1, -1, 0], [1, -1, 0], [-1, 1, 0], [1, 0, 1], [-1, 0, -1],
                  [1, 0, -1], [-1, 0, 1], [0, 1, 1], [0, -1, -1], [0, 1, -1], [0, -1, 1]])
    weights = np.array([1/3] + [1/18]*6 + [1/36]*12)
    opposite = [int(np.flatnonzero(np.all(c == -v, axis=1))[0]) for v in c]
    lattice_speed = min(0.04, req.speed_m_s * dx / req.viscosity_m2_s / 6)
    dt = lattice_speed * dx / req.speed_m_s
    tau = 0.5 + 3 * req.viscosity_m2_s * dt / dx**2
    if tau < 0.505 or lattice_speed < 1e-7:
        raise ValueError("Flow is unresolved on this grid; lower speed, increase viscosity, or refine resolution")

    def equilibrium(rho, velocity):
        cu = np.einsum("qa,...a->q...", c, velocity)
        return weights[:, None, None, None] * rho * (1 + 3*cu + 4.5*cu**2 - 1.5*np.sum(velocity**2, axis=-1))

    velocity = np.zeros((*solid.shape, 3)); velocity[..., 0] = lattice_speed; velocity[solid] = 0
    f = equilibrium(np.ones(solid.shape), velocity)
    previous = velocity.copy(); change = 1.; converged = False
    for iteration in range(req.iterations):
        rho = f.sum(axis=0)
        velocity = np.einsum("q...,qa->...a", f, c) / rho[..., None]
        velocity[solid] = 0
        post = f - (f - equilibrium(rho, velocity)) / tau
        streamed = np.empty_like(f)
        for i, direction in enumerate(c):
            streamed[i] = np.roll(post[i], tuple(direction), axis=(0, 1, 2))
        for i in range(19):
            streamed[i][solid] = post[opposite[i]][solid]
        inlet_u = np.zeros_like(velocity[:1]); inlet_u[..., 0] = lattice_speed
        streamed[:, :1] = equilibrium(np.ones_like(rho[:1]), inlet_u)
        streamed[:, -1] = streamed[:, -2]  # zero-gradient outflow
        f = streamed
        if not np.isfinite(f).all() or rho.min() < 0.2 or rho.max() > 5:
            raise ValueError("Flow solve diverged; revise speed, viscosity, or grid")
        if iteration % 50 == 49:
            change = float(np.linalg.norm(velocity - previous) / max(np.linalg.norm(velocity), 1e-20))
            previous = velocity.copy()
            if change < 1e-4:
                converged = True
                break
    rho = f.sum(axis=0)
    velocity = np.einsum("q...,qa->...a", f, c) / rho[..., None] * dx / dt
    velocity[solid] = 0
    pressure = (rho - 1) * req.density_kg_m3 * (dx / dt)**2 / 3
    sample = np.zeros_like(solid); sample[::2, ::2, ::2] = True; sample &= ~solid
    return dict(kind="cfd", revision=req.revision, status="completed", method="D3Q19 voxel external-flow preview",
                positions=centers[sample].ravel().tolist(), scalars=np.linalg.norm(velocity[sample], axis=1).tolist(),
                vectors=velocity[sample].ravel().tolist(), pressure_pa=pressure[sample].tolist(), scalar_unit="m/s",
                converged=converged, relative_change=change, iterations=iteration+1, simulated_time_s=(iteration+1)*dt,
                mesh_spacing_m=dx, reynolds=req.speed_m_s * np.ptp(np.asarray(req.mesh.vertices).reshape(-1, 3), axis=0).max() / req.viscosity_m2_s,
                limitations="Low-Mach laminar external flow in +X; periodic transverse boundaries, voxel no-slip surfaces. Convergence and domain/grid sensitivity required; no turbulence or fluid-structure coupling.")
