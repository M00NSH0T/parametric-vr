"""Check the behavior of the unconstrained hub against its contact geometry."""
import csv
import math

import pytest

from app.hinge_sim import HingeConfig, model_xml, run

mujoco = pytest.importorskip("mujoco")


def test_hinge_has_a_free_body_and_a_clear_bore():
    model = mujoco.MjModel.from_xml_string(model_xml(HingeConfig()))
    data = mujoco.MjData(model)
    assert model.njnt == 1
    assert model.jnt_type[0] == mujoco.mjtJoint.mjJNT_FREE
    assert model.neq == 0
    mujoco.mj_forward(model, data)
    assert data.ncon == 0


def test_radial_load_reaches_pin_after_taking_up_clearance(tmp_path):
    config = HingeConfig(duration_s=0.15, drive_torque_nm=0, tip_axial_load_n=0,
                         friction=0)
    results = run(config, tmp_path)
    half_gap = results["diametral_clearance_mm"] / 2
    assert results["max_radial_offset_mm"] == pytest.approx(half_gap, abs=0.007)
    assert results["max_contact_penetration_mm"] < 0.01
    with (tmp_path / "motion.csv").open(newline="") as file:
        settled = [row for row in csv.DictReader(file) if float(row["time_s"]) > 0.12]
    force_x = sum(float(row["pin_fx_n"]) for row in settled) / len(settled)
    assert force_x == pytest.approx(config.radial_load_n, abs=0.03)
    axial_force = math.fsum(abs(float(row["pin_fz_n"])) for row in settled) / len(settled)
    assert axial_force < 1e-5
