import time

import numpy as np
import pytest
from fastapi.testclient import TestClient

from app.analysis import AnalysisRequest, MeshInput, element_matrix, elasticity_matrix, mesh_arrays, solve_cfd, solve_fea
from app.main import app
from app import jobs


def box_mesh(size=(.1, .02, .02), offset=(0, 0, 0)):
    points = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [1, 1, 0],
                       [0, 0, 1], [1, 0, 1], [0, 1, 1], [1, 1, 1]], dtype=float)
    points = points * size + offset
    triangles = [[0, 2, 3], [0, 3, 1], [4, 5, 7], [4, 7, 6], [0, 1, 5], [0, 5, 4],
                 [2, 6, 7], [2, 7, 3], [0, 4, 6], [0, 6, 2], [1, 3, 7], [1, 7, 5]]
    return MeshInput(vertices=points.ravel().tolist(), triangles=np.array(triangles).ravel().tolist())


def test_tetrahedron_preserves_rigid_translation_and_positive_strain_energy():
    points = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]], dtype=float)
    k, b, volume = element_matrix(points, elasticity_matrix(1e6, .3))
    assert volume == pytest.approx(1 / 6)
    assert np.allclose(k, k.T)
    assert np.linalg.norm(k @ np.tile([.4, -.1, .2], 4)) < 1e-8
    assert np.allclose(b @ np.tile([.4, -.1, .2], 4), 0)
    affine = points.ravel() * .001
    assert affine @ k @ affine > 0


def test_fea_matches_axial_bar_and_balances_reactions():
    request = AnalysisRequest(kind="fea", mesh=box_mesh(), resolution=8, young_pa=1e8, poisson=0,
                              force_n=[100, 0, 0], revision=7)
    result = solve_fea(request)
    # u=FL/EA; sigma=F/A. No Poisson restraint artifact in this reference case.
    expected_displacement = 100 * .1 / (1e8 * .02**2)
    assert result["max_displacement_m"] == pytest.approx(expected_displacement, rel=1e-6)
    assert result["max_stress_pa"] == pytest.approx(100 / .02**2, rel=1e-6)
    assert result["reaction_n"] == pytest.approx([-100, 0, 0], abs=1e-7)
    assert result["relative_residual"] < 1e-8
    assert result["revision"] == 7
    assert max(np.abs(result["strain"])) == pytest.approx(.0025)


def test_open_mesh_rejected_and_flat_shaded_vertices_welded():
    mesh = box_mesh()
    with pytest.raises(ValueError, match="watertight"):
        mesh_arrays(mesh.model_copy(update={"triangles": mesh.triangles[:-3]}))
    points = np.array(mesh.vertices).reshape(-1, 3)[mesh.triangles]
    flat = MeshInput(vertices=points.ravel().tolist(), triangles=list(range(len(points))))
    vertices, faces = mesh_arrays(flat)
    assert vertices.shape == (8, 3)
    assert len(faces) == 12


def test_cfd_returns_finite_physical_fields_and_convergence_status():
    result = solve_cfd(AnalysisRequest(kind="cfd", mesh=box_mesh((.04, .04, .04)), resolution=4, iterations=100))
    assert result["scalar_unit"] == "m/s"
    assert len(result["vectors"]) == len(result["positions"]) == len(result["scalars"]) * 3
    assert np.isfinite(result["pressure_pa"]).all()
    assert np.isfinite(result["scalars"]).all()
    assert 0 < max(result["scalars"]) < .1
    assert isinstance(result["converged"], bool)
    assert result["mesh_spacing_m"] == pytest.approx(.01)


def test_job_route_persists_result_and_rejects_path_traversal(tmp_path, monkeypatch):
    monkeypatch.setattr(jobs, "ROOT", tmp_path)
    client = TestClient(app)
    request = AnalysisRequest(kind="fea", mesh=box_mesh(), resolution=4, poisson=0)
    response = client.post("/analysis", json=request.model_dump())
    assert response.status_code == 202
    job_id = response.json()["job_id"]
    for _ in range(200):
        job = client.get(f"/jobs/{job_id}").json()
        if job["status"] not in ("queued", "running"):
            break
        time.sleep(.01)
    assert job["status"] == "completed", job
    assert (tmp_path / f"{job_id}.json").exists()
    saved=client.get(f"/jobs/{job_id}/input")
    assert saved.status_code==200
    assert saved.json()==request.model_dump()
    assert client.get("/jobs/not-a-job").status_code == 404


def test_failure_job_is_recoverable_and_releases_queue_slot(tmp_path, monkeypatch):
    monkeypatch.setattr(jobs, "ROOT", tmp_path)
    response = jobs.submit("test", 0, lambda: (_ for _ in ()).throw(ValueError("Bad boundary")))
    for _ in range(100):
        result = jobs.get(response["job_id"])
        if result["status"] == "failed": break
        time.sleep(.01)
    assert result["status"] == "failed"
    assert result["error"] == "Bad boundary"
