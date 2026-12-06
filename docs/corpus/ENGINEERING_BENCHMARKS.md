# Engineering analysis benchmarks

Updated 2026-12-06. **Owner request (2026-12-06):** "While you're testing, ensure you try the finite element analysis and physics modeling. Sanity check the results against real work bench marks." This page records the reference problems used, the numbers the solvers produced before and after the fixes they prompted, and what is still off. Every FEA and CFD row is an automated test in `backend/tests/test_engineering_benchmarks.py`. The solver code is `backend/app/analysis.py`. The Unity PhysX rows under [Physics](#physics-multibody) are live editor runs, not automated tests.

**Status:** FEA/CFD: implementation evidence from automated backend runs (37 passed, 3 documented expected failures). These tolerances are assistant-chosen engineering-preview targets, not owner-approved acceptance criteria (FEA-07, CFD-06 remain open for owner decision). Unity PhysX mechanisms: verified runtime results from a live editor session later on 2026-12-06, after the display returned. No tolerance is agreed for them, so errors are reported rather than passed or failed.

## FEA: what was wrong and what changed

The first audit found the stress preview unusable for sizing. Linear tetrahedra on a coarse voxel grid locked in bending: a 100 x 10 x 10 mm aluminium cantilever came out 72 % too stiff on the default grid. The headline "max von Mises" on a plain bar was a clamp-corner artefact, and a 10 mm hole vanished below one cell without a warning. Changes:

- Eight-node bricks with Wilson-Taylor incompatible modes, statically condensed; they represent bending exactly with two cells through the thickness. Vectorised assembly.
- Nodal-averaged stresses. The headline leaves out a zone of 2 % of the part size around the clamped face, where a fully fixed support is mathematically singular; that peak is still reported as `peak_stress_at_support_pa`.
- Automatic grid (`resolution` 0, the new default): the finest grid whose estimated solid cell count fits about 8,000 cells, a few seconds per solve.
- Named materials (PLA, PETG, ABS, Nylon PA12, Aluminium 6061-T6, mild steel, stainless 304) set E, Poisson and yield, so results include a safety factor.
- Warnings for volume error over 10 % and for a loaded face that is under 3 cells across; results report `cells_across_load`.

## FEA results

| Case | Reference | Old solver | Now | Test tolerance |
|---|---|---|---|---|
| Cantilever Al 100 x 10 x 10 mm, 100 N tip, grid 8 | Euler-Bernoulli 0.581 mm, 60 MPa root | 0.165 mm (-72 %), 21 MPa | 0.564 mm (-2.8 %), 56.3 MPa | 10 % |
| Same, grid 16 | same | 0.263 mm (-55 %) | 0.574 mm (-1.2 %), 59.3 MPa | 10 % |
| Same, automatic grid (90) | same | n/a | 0.581 mm (+0.1 %), 56.8 MPa | 10 % |
| Same, grids 40/60/80, Richardson extrapolation | Timoshenko 0.585 mm | not convergent to 3 % | 0.580 mm extrapolated; bending-stress factor k 1.000 | 3 % |
| Axial bar Al 100 x 10 x 10 mm, 1 kN | PL/AE 14.51 um, P/A 10 MPa | headline +17 % (corner artefact) | tip -1.2 %; mid-span stress exact; headline +9 to +13 % | P/A <= headline <= 1.15 P/A |
| Plate 80 x 40 x 2 mm with 10 mm hole, automatic grid (80) | Peterson net-section Kt 2.42 | hole vanished on the default grid | Kt 2.29 (-5 %) | 15 % |
| Same, grids 48-80 | Kt 2.42 | n/a | 1.94-2.80 (-20 % to +16 %): stair-stepped hole | 21 %; stated as +/-20 % in results |
| Air-motor crank pin: 400 kPa on a 20 mm piston = 125.7 N at the tip of a 4 mm x 10 mm pin, Al | 32FL/(pi d^3) = 200 MPa nominal, SF 1.38 | n/a | 217 MPa, SF 1.27 (sharp root adds real concentration) | nominal to 1.35x nominal |
| Same on grid 24 (2 cells across the pin) | same | n/a | 176 MPa, SF 1.57 (optimistic) and a loaded-face warning | warning required |
| Drone arm: PLA 120 x 12 x 6 mm, 12 N motor thrust | 9.14 mm, 20.0 MPa, SF 2.5 | n/a | 9.06 mm, 19.1 MPa, SF 2.61 | 3 % deflection, 10 % stress |

Still off (strict expected failures): an explicitly chosen coarse grid of 8 or 16 cells misses the plate hole (0.85 and 1.68 x net stress). The hole changes the volume by only 2.5 %, under the 10 % warning. The automatic grid avoids this.

## CFD: what was wrong and what changed

The lattice-Boltzmann preview leaked mass through the body: flux fell to 0.92 of the inflow across a sphere because solid voxels re-emitted rest populations. The inlet fixed density rather than velocity, so the delivered free stream sagged to 0.95. The domain was a 4-cell margin, so refining the grid shrank the physical domain and the drag diverged (Cd 4.9 to 7.7 against a reference of 2.19). The "air / viscous" preset used water's dynamic viscosity as if it were kinematic, a fluid 1000x too thick. Changes:

- Half-way link bounce-back, with drag from momentum exchange (`drag_n`, `drag_coefficient`, `frontal_area_m2`).
- Velocity inlet, fixed-pressure outlet, and a density sponge over the far wake that absorbs the standing pressure wave between them.
- Domain 1 body length upstream, 2 downstream, 1 to each periodic side. Automatic grid 8; lattice speed cap 0.1.
- Convergence judged on drag averaged over full acoustic periods; the run stops early once three periods agree within 1 %. Fields are averaged over the last period.
- A blockage warning when the body fills over 5 % of the cross-section. The Unity preset is now water at 998 kg/m^3, 1.0e-6 m^2/s.

## CFD results (sphere, Re 26.7)

| Check | Reference | Old solver | Now | Test |
|---|---|---|---|---|
| Mass flux along the domain | constant | 0.951 to 0.923 of U A | within 0.9 % (grid 8), 0.3 % (grid 12) | spread < 1.5 % |
| Delivered inflow | speed setting | 0.95-0.98 | 1.00-1.01 | within 1.5 % |
| Momentum-exchange drag vs control-volume momentum balance | agreement | n/a | 3.35 vs 3.32 (measured before the sponge, which invalidates the downstream plane) | not automated |
| Drag coefficient | Schiller-Naumann 2.19 (isolated sphere) | 4.9 (grid 8), 7.7 (grid 16), diverging | 3.32 (grid 8), 3.19 (grid 12), converging | between 1x and 1.6x reference, plus blockage warning |
| Run length | | fixed iteration count, rarely converged | settles in 555 steps (12.5 s) at grid 8 | converged flag |

Still off (strict expected failure): the isolated-sphere drag is +52 % at grid 8. At this Reynolds number the 9 % blockage between periodic sides biases drag upward; Hasimoto's periodic-array correction is about 1.8x in Stokes flow at this spacing. An isolated answer needs about 8 diameters of side spacing, roughly 10x the cells, which is too slow for an interactive preview. Results say so in `warnings` and the limitations text.

## Physics (multibody)

- MuJoCo hinge testbed: the static load balance (fixture force equals radial load plus axial load plus hub/wing weight; fixture moment equals the applied moments, gravity along -Z) passes within 1-2 %.
### Unity PhysX mechanisms (live, 2026-12-06)

**Status:** verified runtime results, assistant work. Live PhysX in the Unity editor (desktop Play mode, Main scene), not the XR Simulator or a Quest. Assistant scripts built each scene from library parts through the AI bridge, set mates and drives, and read motion from 250 Hz recordings and test-drive reports. Tidied copies, one per mechanism, are kept in `backend/live_benchmarks/` (see [How to rerun](#how-to-rerun)). The numbers below come from the original session scripts. A rerun of all six tidied scripts in the editor later the same day reproduced them, with the differences given in the rows. One correction came out of it: the drone open-loop row. Settings after the fixes these runs prompted (the pendulum and first motor runs predate some of them): mechanism step 2 ms (500 Hz) while simulating, body spin cap 400 rad/s, Unity body damping 0, solver iterations 16/8, TGS solver unchanged. Masses come from geometry and assumed densities. Ratings are assumptions: servo 0.1 s/60° (catalog "typical" value; 0.12 s/60° default when a part has none) and propeller max thrust from an assumed C_T 0.15.

Air-motor expectation (steady state, flywheel ripple ignored): a double-acting cylinder with an ideally timed valve does work F · 4R per revolution, so F · 4R = T · 2π. The app's averaged law gives F = pA (1 − v̄ / 2 m/s), and rpm = 60 v̄ / (4R). This checks PhysX against the app's own lumped pneumatic law (the 2 m/s free piston speed is a model assumption), not against a measured air motor. "Slider-crank rms" is the rms difference between the recorded piston position and the exact slider-crank position for the recorded crank angle.

| Case | Setup | Expected | Measured | Error | Known cause / limit |
|---|---|---|---|---|---|
| Compound pendulum | 10 × 10 × 200 mm bar on a revolute, pivot 95 mm from its centre of mass, released at 9.75° | T = 2π √(I_pivot / m g d) · (1 + θ0²/16) = 0.7251 s | 0.7247 s | −0.05 % | Amplitude fell 9.75° → 9.21° in 5 s from Unity's default 0.05 angular damping; damping is now 0. Rerun with damping 0: 0.7251 s against 0.7252 s (−0.01 %), amplitude 10.02° → 9.98° over 7.2 s. |
| Motor speed tracking | Rotary motor drive on a bar, 300 rpm target | 300 rpm | 300 rpm | 0.0 % | Before: a higher target on an offset bar saturated at 552 rpm under the old 80 rad/s spin cap (now 400). Checks tracking only: drives are ideal speed control under a torque cap, not DC torque-speed curves. Rerun: 300, 600 and 1000 rpm all exact, spread 0.0 rpm. |
| Air motor, no flywheel | Library air cylinder, piston, 60 mm rod, crank disc; 400 kPa, no load | 2500 rpm | 2308 rpm; slider-crank rms 1.3 mm | −7.7 % | Before: at 100 Hz with the 80 rad/s cap and an instantaneous pneumatic law it blew apart. Braked at 0.24–0.48 N·m it stopped at a dead centre, as a real single cylinder without a flywheel would. |
| Air-motor dyno, 400 kPa, 0.48 N·m | 20 mm bore, 24 mm stroke, 100 mm rod, flywheel crank disc 120 × 16 mm (488 g). Brake: rotary motor drive at 0 rpm with effort = brake torque (Coulomb brake) | 1250 rpm | 1200 rpm (ripple 1183–1217); rms 0.31 mm | −4.0 % | Original assistant explanation, now unconfirmed (see the no-load row): joint compliance. Recorded stroke 24.8–24.9 mm against 24, so mean piston speed matches the law (1.0 m/s) but rpm reads low. |
| Air-motor dyno, 400 kPa, 0.24 N·m | same | 1875 rpm | 1800 rpm; rms 0.63 mm | −4.0 % | same |
| Air-motor dyno, 200 kPa, 0.24 N·m | same | 1250 rpm | 1193 rpm; rms 0.28 mm | −4.5 % | same |
| Air-motor dyno, 400 kPa, no load | same | 2500 rpm | 2400 rpm; rms 1.10 mm | −4.0 % | same. Rerun of all four dyno cases: identical speeds (1200 / 1800 / 1193 / 2400 rpm), rms 0.31 / 0.63 / 0.29 / 1.10 mm, recorded stroke 24.9 / 25.7 / 24.8 / 26.9 mm. The error is exactly −4.0 % at three loads even though the stroke stretch differs (largest with no load), so joint compliance does not obviously explain it. The cause is unconfirmed. |
| Car straight speed | Pass 1: 4WD, four TT motors (Adafruit 3777) fixed under a 100 × 160 × 5 mm plate, 65 mm library wheels auto-mated on the shafts. Pass 2: rear-drive car. Test drive throttle 1 = 120 rpm | v = 2π r n = 0.408 m/s | 0.403 m/s in both passes | −1.2 % | Cause not isolated. |
| Car turning radius | Pass 2: rear TT drive, inverted micro servo (Adafruit 1143) under the nose, steering axle on its spline, front wheels on the stubs; wheelbase L 65.4 mm read from the scene | R = L / tan δ, δ = measured servo angle: 0.125 m at steer 1 (δ 27.6°; 30° commanded, deflected under load); 0.280 m at steer 0.5 (δ 13.2°) | 0.146 m; 0.308 m (the app's own geometric `turn_radius_m`: 0.121 / 0.271 m) | +17 %; +10 % | Understeer at only 0.11 g lateral: PhysX contact friction with no tyre slip model, and anchor creep on rolling convex wheels. Not fixed; real tyres would be within a few % (assistant estimate). Before the electronic differential, equal rear wheel speeds acted as a locked axle: 1.89 m against 0.21 m. Rerun: straight 0.403 m/s; δ 28.0° and 13.4°, radius 0.146 m against 0.123 m (+19 %) and 0.306 m against 0.274 m (+12 %). |
| Skid steer | 4WD car, no servo | Qualitative: steer alone spins in place; throttle with steer arcs toward the stick | Steer alone: 137 °/s, centre moved 4 cm in 3 s. Throttle 1 + steer 0.5: arcs right at 39 °/s | n/a | No quantitative reference. Rerun: 139 °/s (3.8 cm in 3.1 s); 38.7 °/s right. |
| Servo step response | Adafruit 1143 servo anchored, crank disc as horn auto-mated on the spline; steps to +30°, −45°, 0° | Settled angle = target; 90 % time at the rated 600 °/s: 0.043 / 0.112 / 0.066 s | Settled +30.00 / −45.00 / 0.00°. Before: 90 % of the 30° step in 0.46 s, peak 150–180 °/s (fixed 180 °/s cap, gain 5/s). After: peak 600 °/s; 0.056 / 0.116 / 0.076 s; no overshoot | Angle 0.00°; timing +4 to +13 ms (before: 5–10× slow) | The 20 ms position-loop tail adds about 10–20 ms. Rerun: 0.060 / 0.116 / 0.076 s against 0.045 / 0.113 / 0.068 s from the recorded start angles; settled angles exact. |
| Drone hover (altitude hold) | 150 × 150 × 4 mm plate, 4S 1500 mAh LiPo (180 g), FC stack, four 2207 motors (33 g) with 5-inch props (4 g); auto mates fixed × 6, revolute × 4. Part-sum mass 449.5 g, app mesh mass 447.5 g; 8.2 N max thrust per rotor (T/W 7.4); thrust proportional to throttle | Thrust = weight; collective = W / ΣTmax = 0.1344 (part-sum mass) | Thrust 4.390 N, weight 4.390 N; collective 0.1339; altitude error 0.0 mm | 0.0 %; −0.4 % | −0.4 % is mesh against nominal mass. Before: the first flight flipped and drifted 4 m, because the flight controller used the frame plate's own CoM and inertia (inertia about 6× low, CoM about 9 mm off). |
| Drone pitch | Same craft, pitch stick 0.5 (10° command), altitude hold | a = g tan θ = 1.731 m/s² | Tilt 10.01°; 1.729 m/s²; vertical 0.000 | −0.1 % | Rerun: tilt 10.00°, 1.727 against 1.729 m/s² (−0.1 %); hover thrust and collective unchanged (0.0 %, −0.4 %). |
| Drone open loop | All four rotors at 1.25× the part-sum hover throttle, set while paused, no stabilisation, all four spinning the same way | a = (ΣT − m g) / m = 2.508 m/s² with the app mass | 2.510 m/s²; tilt < 0.3° over 3 s. Rerun: 2.506 against 2.506 m/s², tilt 0.35° → 0.13° | +0.1 %; rerun 0.0 % | **Correction (rerun):** the original run held level only because every rotor happened to spin the same way (the script read the rotor directions after the test flight had zeroed them). The craft's angular momentum then held it like a gyroscope, and the unbalanced drag torque made it yaw. With the usual opposite diagonal pairs nothing holds the attitude: it tipped from 4° to 67° in 3 s, from a constant torque equal to a centre of mass about 0.03 mm off the rotor centre. A real quad without stabilisation does the same. The script now spins all four the same way for this check and documents why. Setting rotors one at a time while running (about 2 s per AI call) also flips the craft, because one corner thrusts alone. |

Plausibility (assistant estimate): T/W 7.4 is in the usual range for 5-inch freestyle quads. Hover at 13 % of maximum thrust corresponds to about 37 % stick if real thrust goes as throttle squared.

Still off: the air motor reads about 4 % slow (cause unconfirmed; see its rows), and the car turns 10–19 % wide without a tyre model. Motors are ideal speed-controlled (stiff) joints, so loaded speed does not droop as a DC motor's would. The 500 Hz step runs only while simulating, and its Quest frame cost is unmeasured: Meta guidance ties the physics step to the frame rate.

## How to rerun

```powershell
cd backend; .\.venv\Scripts\python.exe -m pytest tests/test_engineering_benchmarks.py -q -rxX
```

About 80 s. A strict expected failure that starts passing fails the run, so improvements must update the recorded numbers instead of silently loosening a tolerance.

The Unity PhysX rows need a running workbench (desktop editor in Play mode, or the Quest for the scripts that read snapshots only) connected to the backend. Each script rebuilds its scene, after deleting every part in the workspace, which it does only when given `--clear`:

```powershell
backend\.venv\Scripts\python.exe backend\live_benchmarks\car_steered.py --clear
```

Scripts: `pendulum_motor.py`, `air_motor.py`, `car_4wd.py`, `car_steered.py`, `drone.py`, `servo_step.py`. Each prints expected against measured and saves JSON to `backend/output/live_benchmarks/`. Prerequisites and options are in [the scripts' README](../../backend/live_benchmarks/README.md).
