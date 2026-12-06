"""Engineering-analysis benchmarks against closed-form and handbook references.

Each test states its reference, its tolerance and why. Where the solver at the
settings the app ships (resolution 0 = automatic grid; explicit grids 8 and 16 from
the panel) misses a reference by a wide margin, the test is xfail(strict=True) with
the measured numbers in the reason: a fix then shows up as XPASS and the marker has
to be revisited, instead of the tolerance being loosened until it means nothing.

History (2026-12): the first audit found linear tetrahedra locking (cantilever -72 %
at grid 8), a plain-bar headline stress that was a clamp-corner artefact, a CFD body
that leaked mass and an inlet that was not a velocity inlet. Incompatible-mode bricks,
nodal-averaged stresses, an automatic grid, half-way bounce-back, a velocity inlet with
a sponge-damped pressure outlet and a larger flow domain fixed those; the markers below
record what is still off.

Units: the analysis API takes meters, newtons and pascals; mm in names below are
converted before the request is built.
"""
from __future__ import annotations

import csv
import math
from functools import lru_cache

import numpy as np
import pytest

from app.analysis import AnalysisRequest, MeshInput, solve_cfd, solve_fea

API_MAX_RESOLUTION = 96  # AnalysisRequest.resolution le=96
AUTO = 0                 # AnalysisRequest and EngineeringPanel default: finest grid in the time budget
COARSE, MEDIUM = 8, 16   # explicit grids the panel offers

AL6061 = dict(young_pa=68.9e9, poisson=0.33)  # MatWeb 6061-T6
PLA = dict(young_pa=3.5e9, poisson=0.36)


def box_mesh(size_m, offset=(0, 0, 0)) -> MeshInput:
    points = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [1, 1, 0],
                       [0, 0, 1], [1, 0, 1], [0, 1, 1], [1, 1, 1]], dtype=float) * size_m + offset
    triangles = [[0, 2, 3], [0, 3, 1], [4, 5, 7], [4, 7, 6], [0, 1, 5], [0, 5, 4],
                 [2, 6, 7], [2, 7, 3], [0, 4, 6], [0, 6, 2], [1, 3, 7], [1, 7, 5]]
    return MeshInput(vertices=points.ravel().tolist(), triangles=np.array(triangles).ravel().tolist())


def fea_request(mesh: MeshInput, resolution: int, **settings) -> AnalysisRequest:
    values = dict(kind="fea", mesh=mesh, resolution=resolution, revision=0, support=None, load=None)
    values.update(settings)
    if resolution <= API_MAX_RESOLUTION:
        return AnalysisRequest(**values)
    # Beyond the API cap only to measure the solver's own convergence; the app cannot request this.
    return AnalysisRequest.model_construct(**values)


# ---------------------------------------------------------------- cantilever
# 100 x 10 x 10 mm, root fully fixed (default support = min X), 100 N tip load in -Y
# spread as uniform traction on the max-X face (default load face).
L, B, H, P = 0.100, 0.010, 0.010, 100.0
I_SECTION = B * H**3 / 12
ROOT_STRESS = P * L * (H / 2) / I_SECTION  # Mc/I = 60 MPa


def euler_bernoulli(young):
    return P * L**3 / (3 * young * I_SECTION)


def timoshenko(young, poisson):
    shear = young / (2 * (1 + poisson))
    return euler_bernoulli(young) + P * L / (5 / 6 * shear * B * H)


@lru_cache(maxsize=None)
def cantilever(resolution: int, material: str):
    props = AL6061 if material == "al6061" else PLA
    result = solve_fea(fea_request(box_mesh((L, B, H)), resolution, force_n=[0, -P, 0], **props))
    nodes = np.array(result["nodes"]).reshape(-1, 3)
    displacement = np.array(result["displacements"]).reshape(-1, 3)
    tip = nodes[:, 0] > L - 1e-9
    centroids = np.array(result["positions"]).reshape(-1, 3)
    stress = np.array(result["stress"]).reshape(-1, 6)
    # Bending-stress factor k: least-squares fit of element sigma_xx to beam theory
    # sigma_xx = P (L - x)(y - h/2) / I over the middle 40 % of the span (k = 1 is exact).
    middle = (centroids[:, 0] > 0.3 * L) & (centroids[:, 0] < 0.7 * L)
    basis = P * (L - centroids[middle, 0]) * (centroids[middle, 1] - H / 2) / I_SECTION
    k = float(basis @ stress[middle, 0] / (basis @ basis))
    return dict(tip=float(-displacement[tip, 1].mean()), k=k, result=result)


def richardson(coarse, fine, h_coarse, h_fine, order=2):
    return fine + (fine - coarse) / ((h_coarse / h_fine) ** order - 1)


@pytest.mark.parametrize("material", ["al6061", "pla"])
def test_cantilever_converges_to_beam_theory_under_refinement(material):
    """Solver correctness: the error must shrink with h and the h->0 extrapolation must land
    on beam theory. Tolerance 3 %: Euler-Bernoulli vs Timoshenko differ by 0.8 % here, the
    3-D clamp adds ~1 %, Richardson ~1 %. Measured: tip 0.5783 / 0.5792 / 0.5795 mm at
    40 / 60 / 80 (Timoshenko 0.5852), k 1.0000."""
    props = AL6061 if material == "al6061" else PLA
    reference = timoshenko(props["young_pa"], props["poisson"])
    runs = {res: cantilever(res, material) for res in (40, 60, 80)}
    errors = [abs(runs[res]["tip"] / reference - 1) for res in (40, 60, 80)]
    assert errors[0] > errors[1] > errors[2], errors
    h = {res: runs[res]["result"]["mesh_spacing_m"] for res in runs}
    tip0 = richardson(runs[60]["tip"], runs[80]["tip"], h[60], h[80])
    k0 = richardson(runs[60]["k"], runs[80]["k"], h[60], h[80])
    assert tip0 == pytest.approx(reference, rel=0.03)
    assert k0 == pytest.approx(1.0, rel=0.03)
    for res in runs:
        assert runs[res]["result"]["reaction_n"] == pytest.approx([0, P, 0], abs=1e-6)


@pytest.mark.parametrize("material", ["al6061", "pla"])
def test_cantilever_reactions_balance_at_every_shipped_resolution(material):
    for res in (AUTO, COARSE, MEDIUM):
        result = cantilever(res, material)["result"]
        assert result["reaction_n"] == pytest.approx([0, P, 0], abs=1e-6)
        assert result["relative_residual"] < 1e-8


@pytest.mark.parametrize("resolution,material", [(AUTO, "al6061"), (COARSE, "al6061"), (MEDIUM, "al6061"), (AUTO, "pla")])
def test_cantilever_within_10_percent_at_shipped_resolution(resolution, material):
    """10 %: the least a user should be able to rely on for a sizing preview. Two bricks through
    the 10 mm depth are enough because incompatible modes represent bending exactly (the old
    linear tets were -72 % here). Measured Al: grid 8 tip -2.8 % / max 56.3 MPa, grid 16 -1.2 % /
    59.3 MPa, auto (90) +0.1 % / 56.8 MPa. Without the 2 % support zone the clamp-edge singularity
    pushed the auto-grid headline to 67.9 MPa and kept rising with refinement."""
    props = AL6061 if material == "al6061" else PLA
    run = cantilever(resolution, material)
    assert run["tip"] == pytest.approx(euler_bernoulli(props["young_pa"]), rel=0.10)
    assert run["result"]["max_stress_pa"] == pytest.approx(ROOT_STRESS, rel=0.10)
    assert run["k"] == pytest.approx(1.0, abs=0.01)
    assert run["result"]["auto_resolution"] == (resolution == AUTO)
    assert "safety_factor" not in run["result"]  # no material named and no yield given


def test_named_material_sets_properties_and_safety_factor():
    result = solve_fea(fea_request(box_mesh((L, B, H)), COARSE, force_n=[0, -P, 0], material="Aluminium 6061-T6"))
    assert result["material"] == "Aluminium 6061-T6" and result["yield_pa"] == 276e6
    assert result["safety_factor"] == pytest.approx(276e6 / result["max_stress_pa"])
    assert 4.0 < result["safety_factor"] < 5.5  # 276 / ~60 MPa
    with pytest.raises(ValueError):
        AnalysisRequest(kind="fea", mesh=box_mesh((L, B, H)), material="Unobtainium")


# ---------------------------------------------------------------- axial bar
BAR_L, BAR_A, BAR_P = 0.100, 1e-4, 1000.0


@lru_cache(maxsize=None)
def bar(resolution: int):
    result = solve_fea(fea_request(box_mesh((BAR_L, .01, .01)), resolution, force_n=[BAR_P, 0, 0], **AL6061))
    nodes = np.array(result["nodes"]).reshape(-1, 3)
    displacement = np.array(result["displacements"]).reshape(-1, 3)
    centroids = np.array(result["positions"]).reshape(-1, 3)
    stress = np.array(result["stress"]).reshape(-1, 6)
    middle = np.abs(centroids[:, 0] - BAR_L / 2) < 0.2 * BAR_L
    return dict(tip=float(displacement[nodes[:, 0] > BAR_L - 1e-9, 0].mean()),
                mid_sxx=float(stress[middle, 0].mean()), result=result)


@pytest.mark.parametrize("resolution", [COARSE, MEDIUM, AUTO])
def test_axial_bar_with_poisson_matches_pl_over_ae(resolution):
    """delta = PL/AE, sigma = P/A with nu = 0.33 (the existing test uses nu = 0).
    Tolerance 2.5 % on mean tip displacement: the fully fixed root also blocks Poisson
    contraction, which stiffens the bar by ~2 % at grid 8 and ~1 % at grid 18.
    Mid-length mean stress and reactions are equilibrium quantities: 0.5 % / 1e-6."""
    run = bar(resolution)
    assert run["tip"] == pytest.approx(BAR_P * BAR_L / (BAR_A * AL6061["young_pa"]), rel=0.025)
    assert run["mid_sxx"] == pytest.approx(BAR_P / BAR_A, rel=0.005)
    assert run["result"]["reaction_n"] == pytest.approx([-BAR_P, 0, 0], abs=1e-6)


@pytest.mark.parametrize("resolution", [COARSE, MEDIUM, 40])
def test_axial_bar_headline_max_stress_is_conservative_p_over_a(resolution):
    """A bonded (fully fixed) end really does block Poisson contraction and raise stress next to
    it, so the headline is allowed above P/A but never below it (a safety factor must not be
    optimistic), and must not run away with refinement. Raw corner extrapolation used to give
    +17 %; nodal averaging and leaving out only the clamped face itself: +13 / +10 / +9 % at
    8 / 16 / 40."""
    result = bar(resolution)["result"]
    assert BAR_P / BAR_A <= result["max_stress_pa"] <= 1.15 * BAR_P / BAR_A
    assert result["peak_stress_at_support_pa"] >= result["max_stress_pa"]


# ---------------------------------------------------------------- plate with hole
PLATE_L, PLATE_W, PLATE_T, HOLE_D, PLATE_P = 80.0, 40.0, 2.0, 10.0, 1000.0  # mm, N
SIGMA_NET = PLATE_P / ((PLATE_W - HOLE_D) * PLATE_T * 1e-6)
_r = HOLE_D / PLATE_W
KT_NET = 3.00 - 3.13 * _r + 3.66 * _r**2 - 1.53 * _r**3  # Peterson (Howland); Heywood 2+(1-r)^3 agrees: 2.42


@lru_cache(maxsize=None)
def plate_mesh() -> MeshInput:
    build123d = pytest.importorskip("build123d")
    part = build123d.Box(PLATE_L, PLATE_W, PLATE_T) - build123d.Cylinder(HOLE_D / 2, PLATE_T * 2)
    vertices, triangles = part.tessellate(0.01, 0.1)
    points = np.array([[v.X, v.Y, v.Z] for v in vertices]) + [PLATE_L / 2, PLATE_W / 2, PLATE_T / 2]
    return MeshInput(vertices=(points / 1000).ravel().tolist(), triangles=np.array(triangles).ravel().tolist())


@lru_cache(maxsize=None)
def plate(resolution: int):
    result = solve_fea(fea_request(plate_mesh(), resolution, force_n=[PLATE_P, 0, 0], **AL6061))
    return result["max_stress_pa"] / SIGMA_NET, result


def test_plate_hole_reference_value():
    assert KT_NET == pytest.approx(2 + (1 - _r)**3, abs=0.01)
    assert KT_NET == pytest.approx(2.42, abs=0.01)


@pytest.mark.parametrize("resolution", [64, 80])
def test_plate_hole_kt_on_refined_grid(resolution):
    """Peterson net-section Kt 2.42 for d/W 0.25. Tolerance 15 %: measured 2.22 (grid 64) and
    2.29 (grid 80) x sigma_net from nodal-averaged stresses."""
    kt, result = plate(resolution)
    assert kt == pytest.approx(KT_NET, rel=0.15)
    assert result["reaction_n"] == pytest.approx([-PLATE_P, 0, 0], abs=1e-6)


def test_plate_hole_kt_scatter_is_within_the_stated_20_percent():
    """A stair-stepped voxel hole does not converge monotonically: 1.98 / 1.94 / 2.80 / 2.22 /
    2.04 / 2.29 at grids 48 / 56 / 60 / 64 / 72 / 80 (-20 % .. +16 %). The result limitations
    tell the user curved-feature peaks are good to about +/-20 %; this keeps that claim honest."""
    kts = [plate(res)[0] for res in (48, 56, 60, 64, 72, 80)]
    assert all(abs(kt / KT_NET - 1) <= 0.21 for kt in kts), kts
    assert "20 %" in plate(64)[1]["limitations"]


def test_plate_hole_kt_with_the_automatic_grid():
    """The default request picks grid 80 for this 80 x 40 x 2 mm plate (solid-cell budget),
    putting 10 cells across the 10 mm hole: Kt 2.29 (-5 %). A plate edge two cells thick must
    not trigger the small-loaded-feature warning."""
    kt, result = plate(AUTO)
    assert result["resolution"] >= 48
    assert kt == pytest.approx(KT_NET, rel=0.15)
    assert not result["warnings"]


@pytest.mark.parametrize("resolution", [
    pytest.param(COARSE, marks=pytest.mark.xfail(strict=True, reason=(
        "Explicit grid 8 (dx 10 mm): no voxel centre falls in the 10 mm hole, so the hole silently "
        "vanishes (volume only 2.5 % off, under the 10 % warning); 0.85 x sigma_net vs Kt 2.42."))),
    pytest.param(MEDIUM, marks=pytest.mark.xfail(strict=True, reason=(
        "Explicit grid 16 (dx 5 mm, 2 cells across the hole): 1.68 x sigma_net vs 2.42 (-31 %)."))),
])
def test_plate_hole_kt_at_coarse_explicit_grids(resolution):
    kt, _ = plate(resolution)
    assert kt == pytest.approx(KT_NET, rel=0.15)


# ---------------------------------------------------------------- mechanism parts (hand calcs)
def test_air_motor_crank_pin_under_piston_force():
    """Default crank disc (40 x 6 mm, 4 mm pin 10 mm long at 12 mm throw), aluminium, driven by
    400 kPa (shop air) on the default 20 mm piston: F = pA = 125.7 N at the pin tip. Beam theory
    at the pin root: 32FL/(pi d^3) = 200 MPa, safety factor 1.38 on 276 MPa. The sharp root adds
    a real concentration, so the FEA must not read below nominal: 217 MPa (SF 1.27) on the
    automatic grid 40. Grid 24 put 2 cells across the pin, read 176 MPa (unsafe SF 1.57) and now
    warns."""
    build123d = pytest.importorskip("build123d")
    from build123d import Align, Cylinder, Pos
    low = (Align.CENTER, Align.CENTER, Align.MIN)
    part = Cylinder(20, 6, align=low) - Cylinder(2.5, 6, align=low) + Pos(12, 0, 6) * Cylinder(2, 10, align=low)
    vertices, triangles = part.tessellate(0.01, 0.1)
    mesh = MeshInput(vertices=(np.array([[v.X, v.Y, v.Z] for v in vertices]) / 1000).ravel().tolist(),
                     triangles=np.array(triangles).ravel().tolist())
    force = 400e3 * math.pi * 0.010**2
    nominal = 32 * force * 0.010 / (math.pi * 0.004**3)

    def run(resolution):
        return solve_fea(fea_request(mesh, resolution, material="Aluminium 6061-T6", force_n=[force, 0, 0],
                                     support={"point": [0, 0, 0], "normal": [0, 0, -1]},
                                     load={"point": [0.012, 0, 0.016], "normal": [0, 0, 1]}))
    auto = run(AUTO)
    assert auto["cells_across_load"] >= 3 and not auto["warnings"]
    assert nominal <= auto["max_stress_pa"] <= 1.35 * nominal
    assert 1.0 < auto["safety_factor"] <= 276e6 / nominal
    coarse = run(24)
    assert any("loaded face" in note for note in coarse["warnings"])


def test_drone_arm_under_motor_thrust():
    """5-inch quad arm as a PLA bar 120 x 12 x 6 mm, 12 N thrust (2207 motor, 5" prop, full
    throttle) at the tip: Euler-Bernoulli 9.14 mm / 20.0 MPa, safety factor 2.5 on 50 MPa.
    Measured 9.06 mm / 19.1 MPa / 2.61 on the automatic grid (the headline is taken 2.4 mm out
    from the clamp, where the moment is 2 % lower)."""
    thrust, length, width, depth = 12.0, 0.120, 0.012, 0.006
    inertia = width * depth**3 / 12
    result = solve_fea(fea_request(box_mesh((length, depth, width)), AUTO, material="PLA", force_n=[0, thrust, 0]))
    nodes = np.array(result["nodes"]).reshape(-1, 3)
    tip = np.array(result["displacements"]).reshape(-1, 3)[nodes[:, 0] > length - 1e-9, 1].mean()
    assert tip == pytest.approx(thrust * length**3 / (3 * PLA["young_pa"] * inertia), rel=0.03)
    stress = thrust * length * (depth / 2) / inertia
    assert result["max_stress_pa"] == pytest.approx(stress, rel=0.10)
    assert result["safety_factor"] == pytest.approx(50e6 / stress, rel=0.10)


# ---------------------------------------------------------------- material/fluid defaults
def test_default_material_and_fluid_properties_are_handbook_plausible():
    """SI units, not MPa/GPa or g/cm^3. 3 GPa / nu 0.35 is a generic FDM plastic (PLA 3.5,
    ABS 2.2, PETG 2.0 GPa); air at 15-20 C: 1.225 kg/m^3, nu 1.46-1.52e-5 m^2/s."""
    defaults = AnalysisRequest(kind="fea", mesh=box_mesh((.01, .01, .01)))
    assert 1.5e9 <= defaults.young_pa <= 4e9
    assert 0.3 <= defaults.poisson <= 0.4
    assert defaults.density_kg_m3 == pytest.approx(1.225, rel=0.01)
    assert 1.4e-5 <= defaults.viscosity_m2_s <= 1.6e-5
    from app.hinge_sim import HingeConfig
    config = HingeConfig()
    assert 1200 <= config.hub_density_kg_m3 <= 1300  # PLA 1240 kg/m^3
    assert 1200 <= config.wing_density_kg_m3 <= 1300


# ---------------------------------------------------------------- CFD (sphere, Re 26.7)
SPHERE_D, AIR_RHO, AIR_NU, SPEED = 0.020, 1.225, 1.5e-5, 0.02


def sphere_mesh() -> MeshInput:
    trimesh = pytest.importorskip("trimesh")
    sphere = trimesh.creation.icosphere(subdivisions=3, radius=SPHERE_D / 2)
    sphere.apply_translation([SPHERE_D / 2] * 3)
    return MeshInput(vertices=sphere.vertices.ravel().tolist(), triangles=sphere.faces.ravel().tolist())


@lru_cache(maxsize=None)
def sphere_flow(resolution: int):
    result = solve_cfd(AnalysisRequest(kind="cfd", mesh=sphere_mesh(), resolution=resolution, speed_m_s=SPEED,
                                       viscosity_m2_s=AIR_NU, density_kg_m3=AIR_RHO, iterations=2000))
    dx = result["mesh_spacing_m"]
    positions = np.array(result["positions"]).reshape(-1, 3)
    velocity = np.array(result["vectors"]).reshape(-1, 3)
    pressure = np.array(result["pressure_pa"])
    # Output is every second cell in each axis; each sample stands for a 2 x 2 cell patch of
    # its x plane (exact for the even transverse cell counts used here).
    lattice_speed = result["lattice_speed"]
    rho = 1 + 3 * pressure / (AIR_RHO * (SPEED / lattice_speed) ** 2)  # lattice density from p
    xs = np.unique(np.round(positions[:, 0], 12))
    ys = np.unique(np.round(positions[:, 1], 12))
    area = (len(ys) * 2 * dx) ** 2
    planes = [np.abs(positions[:, 0] - x) < dx * 1e-3 for x in xs]
    flux = np.array([(rho[s] * velocity[s, 0]).sum() * (2 * dx) ** 2 for s in planes]) / (SPEED * area)
    momentum = np.array([(pressure[s] + AIR_RHO * velocity[s, 0] ** 2).sum() * (2 * dx) ** 2 for s in planes])
    # Independent check of the solver's momentum-exchange drag: control volume between the first
    # interior sampled plane and the start of the outlet sponge (the sponge removes momentum).
    sponge_start = 3 * len(planes) // 4 - 1
    drag = momentum[1] - momentum[sponge_start]
    cd_planes = drag / (0.5 * AIR_RHO * SPEED**2 * math.pi / 4 * SPHERE_D**2)
    inlet = velocity[planes[0], 0].mean() / SPEED
    return dict(result=result, flux=flux, cd=result["drag_coefficient"], cd_planes=cd_planes, inlet=inlet)


def schiller_naumann(reynolds):
    return 24 / reynolds * (1 + 0.15 * reynolds**0.687)


CFD_GRIDS = (8, 10)  # 8 is the automatic CFD grid


def test_cfd_reynolds_inlet_and_limits_are_reported():
    run = sphere_flow(CFD_GRIDS[0])
    result = run["result"]
    assert result["reynolds"] == pytest.approx(SPEED * SPHERE_D / AIR_NU, rel=1e-6)
    assert run["inlet"] == pytest.approx(1.0, abs=1e-6)
    assert result["converged"] and result["iterations"] < 2000  # stops once the drag settles
    assert np.isfinite(result["pressure_pa"]).all()
    assert "laminar" in result["limitations"].lower() and "periodic" in result["limitations"].lower()


@pytest.mark.parametrize("resolution", CFD_GRIDS)
def test_cfd_mass_flux_is_conserved_through_the_body(resolution):
    """Was 0.951 -> 0.923 of U*A across the sphere (solid voxels re-emitted rest populations).
    Half-way bounce-back plus a sponge that damps the inlet/outlet standing wave: within 1.5 %
    (measured spread 0.9 % at grid 8, 0.3 % at grid 12)."""
    flux = sphere_flow(resolution)["flux"][1:]
    assert flux.max() - flux.min() < 0.015


@pytest.mark.parametrize("resolution", CFD_GRIDS)
def test_cfd_delivered_inflow_matches_speed_setting(resolution):
    """Was 0.95-0.98: the inlet fixed rho = 1, so back pressure cut the inflow. Now a velocity inlet."""
    assert sphere_flow(resolution)["flux"][1] == pytest.approx(1.0, abs=0.015)


@pytest.mark.parametrize("resolution", CFD_GRIDS)
def test_cfd_sphere_drag_is_bounded_and_flags_confinement(resolution):
    """Momentum-exchange drag sits above the isolated-sphere value by the amount a 9 % blockage
    between periodic sides explains (Hasimoto's periodic-array correction is ~1.8x in Stokes flow
    at this spacing, less at Re 27), and the result says so. (Earlier, without the outlet sponge,
    the control-volume momentum balance agreed with it to 1 %: 3.32 vs 3.35.)"""
    run = sphere_flow(resolution)
    reference = schiller_naumann(run["result"]["reynolds"])
    assert reference < run["cd"] < 1.6 * reference
    assert run["result"]["blockage"] == pytest.approx(0.09, abs=0.015)
    assert any("blocks" in note for note in run["result"]["warnings"])


@pytest.mark.xfail(strict=True, reason=(
    "Cd 3.32 (grid 8) vs Schiller-Naumann 2.19 at Re 26.7 (+52 %); 3.19 at grid 12. The flow domain is "
    "1 body length upstream, 2 downstream and 1 to each periodic side (9 % blockage) to stay interactive; "
    "an isolated-sphere answer needs ~8 D side spacing (about 10x the cells)."))
def test_cfd_sphere_drag_matches_isolated_schiller_naumann():
    run = sphere_flow(CFD_GRIDS[0])
    assert run["cd"] == pytest.approx(schiller_naumann(run["result"]["reynolds"]), rel=0.25)


# ---------------------------------------------------------------- hinge contact model
def test_hinge_contacts_carry_applied_loads_and_weight(tmp_path):
    """Static hand calc with drive off: total force on the fixture equals radial load + tip
    axial load + hub/wing weight (MuJoCo's default gravity is -Z, along the pin), and the
    fixture moment about the origin equals the applied moments. Tolerance 2 % of the axial
    net load / moment: contact softness (solref 0.1 ms) and averaging over the last 30 ms."""
    mujoco = pytest.importorskip("mujoco")
    from app.hinge_sim import HingeConfig, _wing_start, model_xml, run

    config = HingeConfig(duration_s=0.15, drive_torque_nm=0, friction=0)
    model = mujoco.MjModel.from_xml_string(model_xml(config))
    assert list(model.opt.gravity) == pytest.approx([0, 0, -9.81])
    hub_volume = math.pi * ((config.hub_outer_diameter_mm / 2) ** 2 - (config.bore_diameter_mm / 2) ** 2) \
        * config.hub_width_mm * 1e-9
    wing_volume = config.wing_length_mm * config.wing_width_mm * config.wing_thickness_mm * 1e-9
    wing_mass = wing_volume * config.wing_density_kg_m3
    mass = hub_volume * config.hub_density_kg_m3 + wing_mass
    assert model.body_mass[model.body("wing_hub").id] == pytest.approx(mass, rel=0.005)
    weight = mass * 9.81
    wing_start = _wing_start(config)
    com_x = wing_mass * (wing_start + config.wing_length_mm / 2000) / mass
    tip_x = wing_start + config.wing_length_mm / 1000

    run(config, tmp_path)
    with (tmp_path / "motion.csv").open(newline="") as file:
        rows = [row for row in csv.DictReader(file) if float(row["time_s"]) > 0.12]

    def mean(key):
        return math.fsum(float(row[key]) for row in rows) / len(rows)

    force = [mean(f"fixture_f{axis}_n") for axis in "xyz"]
    moment_y = mean("fixture_my_nm")
    axial = config.tip_axial_load_n - weight
    assert force[0] == pytest.approx(config.radial_load_n, rel=0.01)
    assert force[2] == pytest.approx(axial, abs=0.02 * abs(axial))
    offset = (mean("x_m"), mean("z_m"))
    expected_my = -(tip_x + offset[0]) * config.tip_axial_load_n + (com_x + offset[0]) * weight \
        + offset[1] * config.radial_load_n
    assert moment_y == pytest.approx(expected_my, rel=0.02)
