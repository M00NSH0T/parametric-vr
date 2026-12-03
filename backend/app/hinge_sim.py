"""Contact-driven wing hinge test stand. Run with python -m app.hinge_sim."""
from __future__ import annotations

import argparse
import csv
import json
import math
import time
from pathlib import Path
from xml.etree import ElementTree as ET

from pydantic import BaseModel, ConfigDict, Field, model_validator


class HingeConfig(BaseModel):
    """Geometry in mm. Simulation, materials, and result files use SI units."""

    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)

    pin_diameter_mm: float = Field(6.35, ge=1, le=20)
    bore_diameter_mm: float = Field(6.477, ge=1, le=25)
    hub_outer_diameter_mm: float = Field(14, ge=3, le=40)
    hub_width_mm: float = Field(6, ge=2, le=20)
    axial_clearance_mm: float = Field(0.2, ge=0.05, le=2)
    wing_length_mm: float = Field(65, ge=15, le=250)
    wing_width_mm: float = Field(8, ge=2, le=20)
    wing_thickness_mm: float = Field(2, ge=0.5, le=8)
    hub_density_kg_m3: float = Field(1250, ge=100, le=20000)
    wing_density_kg_m3: float = Field(1250, ge=100, le=20000)
    friction: float = Field(0.2, ge=0, le=1)
    radial_load_n: float = Field(0.6, ge=0, le=5)
    tip_axial_load_n: float = Field(0.015, ge=-0.25, le=0.25)
    stroke_half_angle_deg: float = Field(30, ge=1, le=80)
    drive_torque_nm: float = Field(0.004, ge=0, le=0.05)
    drive_frequency_hz: float = Field(0.8, ge=0.1, le=5)
    duration_s: float = Field(1.5, ge=0.1, le=10)

    @model_validator(mode="after")
    def validate_fit(self):
        if self.bore_diameter_mm - self.pin_diameter_mm < 0.02:
            raise ValueError("Use at least 0.02 mm diametral clearance for this test stand.")
        if self.hub_outer_diameter_mm - self.bore_diameter_mm < 1:
            raise ValueError("Hub wall thickness must be at least 0.5 mm.")
        if self.wing_thickness_mm > self.hub_width_mm:
            raise ValueError("Wing thickness cannot exceed hub width.")
        return self


DT = 0.000025
BORE_SEGMENTS = 64
COLLAR_THICKNESS = 0.002
POSE_FIELDS = ("x_m", "y_m", "z_m", "qw", "qx", "qy", "qz")
POINT_FIELDS = ("x_m", "y_m", "z_m")
FORCE_FIELDS = ("fx_n", "fy_n", "fz_n")
MOMENT_FIELDS = ("mx_nm", "my_nm", "mz_nm")


def _vector(values) -> str:
    return " ".join(f"{value:.12g}" for value in values)


def _wing_start(config: HingeConfig) -> float:
    hub_radius = config.hub_outer_diameter_mm / 2000
    chord_half_width = min(config.wing_width_mm / 2000, hub_radius * 0.8)
    return math.sqrt(hub_radius**2 - chord_half_width**2)


def model_xml(config: HingeConfig) -> str:
    """Build a free hub around a fixed pin with contact rings for axial retention."""
    pin_radius = config.pin_diameter_mm / 2000
    bore_radius = config.bore_diameter_mm / 2000
    hub_radius = config.hub_outer_diameter_mm / 2000
    half_width = config.hub_width_mm / 2000
    inner_collar_face = half_width + config.axial_clearance_mm / 2000

    root = ET.Element("mujoco", model="dragonfly wing hinge")
    ET.SubElement(root, "compiler", angle="radian", inertiafromgeom="true")
    ET.SubElement(root, "option", timestep=str(DT), integrator="implicitfast",
                  cone="elliptic", iterations="80")
    defaults = ET.SubElement(root, "default")
    ET.SubElement(defaults, "geom", condim="3" if config.friction else "1",
                  friction=_vector((config.friction, 0, 0)),
                  solref="0.0001 1", solimp="0.99 0.999 0.00005")
    assets = ET.SubElement(root, "asset")
    world = ET.SubElement(root, "worldbody")
    ET.SubElement(world, "light", pos="0 0 0.2")
    ET.SubElement(world, "geom", name="pin", type="cylinder", contype="1", conaffinity="0",
                  size=_vector((pin_radius, inner_collar_face + COLLAR_THICKNESS)),
                  rgba="0.58 0.62 0.69 1")
    for name, sign in (("lower_collar", -1), ("upper_collar", 1)):
        ET.SubElement(world, "geom", name=name, type="cylinder", contype="1", conaffinity="0",
                      pos=_vector((0, 0, sign * (inner_collar_face + COLLAR_THICKNESS / 2))),
                      size=_vector((hub_radius, COLLAR_THICKNESS / 2)),
                      rgba="0.58 0.62 0.69 0.5")

    hub = ET.SubElement(world, "body", name="wing_hub")
    ET.SubElement(hub, "freejoint")
    # Circumscribed inner faces preserve the specified clearance at each flat.
    half_angle = math.pi / BORE_SEGMENTS
    inner_vertex_radius = bore_radius / math.cos(half_angle)
    for index in range(BORE_SEGMENTS):
        start = index * 2 * half_angle
        end = start + 2 * half_angle
        xy = [
            (radius * math.cos(angle), radius * math.sin(angle))
            for radius, angle in ((inner_vertex_radius, start), (hub_radius, start),
                                  (hub_radius, end), (inner_vertex_radius, end))
        ]
        name = f"hub_sector_{index}"
        ET.SubElement(assets, "mesh", name=name,
                      vertex=_vector(v for z in (-half_width, half_width) for x, y in xy
                                     for v in (x, y, z)))
        ET.SubElement(hub, "geom", name=name, type="mesh", mesh=name, contype="0",
                      conaffinity="1", density=str(config.hub_density_kg_m3), rgba="0.12 0.56 0.74 1")

    wing_length = config.wing_length_mm / 1000
    wing_width = config.wing_width_mm / 1000
    # Join at a chord of the hub. The rectangular wing is a mass proxy.
    start_x = _wing_start(config)
    ET.SubElement(hub, "geom", name="wing", type="box", contype="0", conaffinity="0",
                  pos=_vector((start_x + wing_length / 2, 0, 0)),
                  size=_vector((wing_length / 2, wing_width / 2, config.wing_thickness_mm / 2000)),
                  density=str(config.wing_density_kg_m3), rgba="0.43 0.81 0.83 1")
    ET.SubElement(hub, "site", name="wing_tip", pos=_vector((start_x + wing_length, 0, 0)),
                  size="0.001", rgba="0.95 0.54 0.22 1")
    ET.indent(root)
    return ET.tostring(root, encoding="unicode")


def run(config: HingeConfig, output: Path, *, view: bool = False) -> dict:
    import mujoco
    import numpy as np

    xml = model_xml(config)
    model = mujoco.MjModel.from_xml_string(xml)
    data = mujoco.MjData(model)
    mujoco.mj_forward(model, data)
    body = model.body("wing_hub").id
    wing_tip = model.site("wing_tip").id
    pin_id = model.geom("pin").id
    origin = np.zeros(3)
    wrench = np.zeros(6)
    tip_force = np.array([0., 0., config.tip_axial_load_n])
    drive = np.zeros(3)
    radial_force = np.zeros(3)
    frequency = 2 * math.pi * config.drive_frequency_hz
    half_stroke = math.radians(config.stroke_half_angle_deg)
    peak_contact_load = 0.
    max_penetration = 0.
    max_radial_shift = 0.
    peak_drive_torque = 0.
    min_angle = max_angle = 0.
    contacts_seen = 0
    frames = []
    steps = round(config.duration_s / DT)
    frame_stride = round(0.01 / DT)
    output.mkdir(parents=True, exist_ok=True)
    (output / "hinge.xml").write_text(xml, encoding="utf-8")
    with ((output / "motion.csv").open("w", newline="", encoding="utf-8") as motion_file,
          (output / "contacts.csv").open("w", newline="", encoding="utf-8") as contact_file):
        motion = csv.writer(motion_file)
        contacts = csv.writer(contact_file)
        motion.writerow(("time_s", *POSE_FIELDS, "target_angle_deg", "wing_angle_deg",
                         "drive_torque_nm", "contacts",
                         *(f"radial_{name}" for name in FORCE_FIELDS),
                         *(f"tip_{name}" for name in (*POINT_FIELDS, *FORCE_FIELDS)),
                         *(f"pin_{name}" for name in (*FORCE_FIELDS, *MOMENT_FIELDS)),
                         *(f"fixture_{name}" for name in (*FORCE_FIELDS, *MOMENT_FIELDS))))
        contacts.writerow(("time_s", "fixture_geom", "moving_geom", *POINT_FIELDS,
                           *FORCE_FIELDS, "normal_force_n", "penetration_m"))
        for step in range(steps):
            t = data.time
            rotation = data.qpos[3:7].copy()
            position = data.qpos[:3].copy()
            if view and step % frame_stride == 0:
                frames.append(data.qpos.copy())
            mujoco.mj_step1(model, data)
            orientation = data.xmat[body].reshape(3, 3)
            yaw = math.atan2(orientation[1, 0], orientation[0, 0])
            yaw_error = half_stroke * math.sin(frequency * t) - yaw
            target_speed = half_stroke * frequency * math.cos(frequency * t)
            yaw_speed = orientation[2] @ data.qvel[3:6]
            torque = 0.012 * math.remainder(yaw_error, 2 * math.pi) + 0.0005 * (target_speed - yaw_speed)
            drive[2] = min(config.drive_torque_nm, max(-config.drive_torque_nm, torque))
            radial_force[0] = config.radial_load_n * min(t / 0.05, 1.)
            data.qfrc_applied[:] = 0.
            mujoco.mj_applyFT(model, data, radial_force,
                              drive, position, body, data.qfrc_applied)
            tip_position = data.site_xpos[wing_tip].copy()
            mujoco.mj_applyFT(model, data, tip_force, origin, tip_position,
                              body, data.qfrc_applied)
            mujoco.mj_step2(model, data)
            if not np.isfinite(data.qpos).all() or abs(data.time - (step + 1) * DT) > DT / 2:
                raise RuntimeError("The simulation became unstable. Reduce the applied loads.")

            pin_force = np.zeros(3)
            pin_moment = np.zeros(3)
            fixture_force = np.zeros(3)
            fixture_moment = np.zeros(3)
            active = 0
            for index, contact in enumerate(data.contact):
                mujoco.mj_contactForce(model, data, index, wrench)
                if wrench[0] <= 0:
                    continue
                first, second = map(int, contact.geom)
                fixed_first = model.geom_bodyid[first] == 0
                fixed, moving = (first, second) if fixed_first else (second, first)
                contact_position = contact.pos
                # MuJoCo gives the force on geom 2 in the contact frame.
                world_force = contact.frame.reshape(3, 3).T @ wrench[:3]
                force_on_fixture = -world_force if fixed_first else world_force
                moment = np.cross(contact_position, force_on_fixture)
                if fixed == pin_id:
                    pin_force += force_on_fixture
                    pin_moment += moment
                fixture_force += force_on_fixture
                fixture_moment += moment
                penetration = max(0., -contact.dist)
                contacts.writerow((t, model.geom(fixed).name, model.geom(moving).name,
                                   *contact_position, *force_on_fixture, wrench[0], penetration))
                max_penetration = max(max_penetration, penetration)
                active += 1

            motion.writerow((t, *position, *rotation,
                             config.stroke_half_angle_deg * math.sin(frequency * t),
                             math.degrees(yaw), drive[2], active,
                             *radial_force, *tip_position, *tip_force,
                             *pin_force, *pin_moment, *fixture_force, *fixture_moment))
            peak_contact_load = max(peak_contact_load, float(np.linalg.norm(fixture_force)))
            max_radial_shift = max(max_radial_shift, float(np.linalg.norm(position[:2])))
            contacts_seen += active
            peak_drive_torque = max(peak_drive_torque, abs(drive[2]))
            min_angle = min(min_angle, yaw)
            max_angle = max(max_angle, yaw)

    clearance = config.bore_diameter_mm - config.pin_diameter_mm
    summary = {
        "inputs": config.model_dump(),
        "diametral_clearance_mm": clearance,
        "bore_facet_deviation_mm": config.bore_diameter_mm / 2 * (1 / math.cos(math.pi / BORE_SEGMENTS) - 1),
        "max_contact_penetration_mm": max_penetration * 1000,
        "penetration_fraction_of_radial_clearance": max_penetration * 2000 / clearance,
        "max_radial_offset_mm": max_radial_shift * 1000,
        "peak_fixture_force_n": peak_contact_load,
        "peak_drive_torque_nm": peak_drive_torque,
        "wing_angle_range_deg": [math.degrees(min_angle), math.degrees(max_angle)],
        "loaded_contact_samples": contacts_seen,
        "elapsed_simulation_s": steps * DT,
        "step_s": DT,
    }
    (output / "summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    if view:
        _replay(model, frames)
    return summary


def export_step_geometry(config: HingeConfig, output: Path) -> None:
    """Export nominal round solids in the fixture coordinates for CAD/meshing."""
    from build123d import Box, Cylinder, Pos, export_step

    hub_radius = config.hub_outer_diameter_mm / 2
    inner_collar_face = (config.hub_width_mm + config.axial_clearance_mm) / 2
    collar_thickness = COLLAR_THICKNESS * 1000
    wing_start_mm = _wing_start(config) * 1000
    bore = Cylinder(config.bore_diameter_mm / 2, config.hub_width_mm + 2)
    hub = Cylinder(hub_radius, config.hub_width_mm) - bore
    wing = Pos(wing_start_mm + config.wing_length_mm / 2, 0, 0) * Box(
        config.wing_length_mm, config.wing_width_mm, config.wing_thickness_mm
    )
    hub = (hub + wing) - bore
    pin = Cylinder(config.pin_diameter_mm / 2, 2 * (inner_collar_face + collar_thickness))
    collar = Cylinder(hub_radius, collar_thickness)
    collar_center = inner_collar_face + collar_thickness / 2
    for name, solid in (
        ("wing_hub", hub), ("pin", pin),
        ("lower_collar", Pos(0, 0, -collar_center) * collar),
        ("upper_collar", Pos(0, 0, collar_center) * collar),
    ):
        if not export_step(solid, output / f"{name}.step"):
            raise RuntimeError(f"Could not export {name}.step")


def _replay(model, frames) -> None:
    import mujoco
    from mujoco import viewer

    data = mujoco.MjData(model)
    with viewer.launch_passive(model, data, show_left_ui=False, show_right_ui=False) as handle:
        with handle.lock():
            handle.cam.lookat[:] = (0.015, 0., 0.)
            handle.cam.distance = 0.16
            handle.cam.elevation = -35
            handle.cam.azimuth = 125
        while handle.is_running():
            for frame in frames:
                if not handle.is_running():
                    return
                with handle.lock():
                    data.qpos[:] = frame
                    mujoco.mj_forward(model, data)
                handle.sync()
                time.sleep(0.01)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", type=Path, help="JSON overrides for the defaults")
    parser.add_argument("--friction", type=float, help="Override the contact friction coefficient")
    parser.add_argument("--output", type=Path, default=Path("output/hinge"))
    parser.add_argument("--step", action="store_true", help="Export nominal CAD solids to STEP")
    parser.add_argument("--view", action="store_true", help="Replay the simulated motion in MuJoCo")
    args = parser.parse_args()
    try:
        values = json.loads(args.config.read_text(encoding="utf-8")) if args.config else {}
        if not isinstance(values, dict):
            raise ValueError("The simulation config must be a JSON object.")
        if args.friction is not None:
            values["friction"] = args.friction
        config = HingeConfig.model_validate(values)
        summary = run(config, args.output, view=args.view)
        if args.step:
            export_step_geometry(config, args.output)
    except (ValueError, RuntimeError, OSError, ImportError) as exc:
        parser.exit(1, f"{exc}\n")
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
