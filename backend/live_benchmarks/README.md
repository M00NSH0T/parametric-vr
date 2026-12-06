# Live PhysX benchmarks

These scripts build reference mechanisms in a running Unity workbench through the backend's AI bridge (MCP). They run them and print measured against expected values. They reproduce the "Unity PhysX mechanisms" table in [engineering benchmarks](../../docs/corpus/ENGINEERING_BENCHMARKS.md#unity-physx-mechanisms-live-2026-12-06).

They are not pytest tests: they need a live workbench, take minutes, and PhysX results vary slightly from run to run. No tolerance has been agreed, so they report errors instead of passing or failing. The automated FEA/CFD benchmarks are in `backend/tests/test_engineering_benchmarks.py`.

## Before you run

1. Start the backend: `cd backend; .\run.ps1 -Port 8001`.
2. Play `Assets/Scenes/Main.unity` in the Unity editor, or run the app on the Quest, pointed at that backend.
3. Connect exactly one workbench. With more than one, set `PVR_RUNTIME_ID`. For another server, set `PVR_BACKEND_URL` (default `http://127.0.0.1:8001`).
4. Each script builds its own scene and deletes every part in the workspace first. It refuses to do that unless you pass `--clear`, so save your work.

Run from the repository root with the backend's Python:

```powershell
backend\.venv\Scripts\python.exe backend\live_benchmarks\car_steered.py --clear
```

Each run prints a line per check and saves the checks and raw numbers to `backend/output/live_benchmarks/<name>-<time>.json`. That folder is git-ignored.

## The scripts

| Script | Mechanism | Compares against | Needs editor |
|---|---|---|---|
| `pendulum_motor.py` | 10 × 10 × 200 mm bar on a revolute; then a rotary motor drive | Compound pendulum period with amplitude correction; 300 / 600 / 1000 rpm targets | yes |
| `air_motor.py` | Library air cylinder, piston, rod and crank disc (flywheel by default) on a brake | Steady speed from F · 4R = T · 2π with the app's pneumatic law; exact slider-crank kinematics. Options: `KPA:BRAKE_NM` cases, `--seconds`, `--no-flywheel` | yes |
| `car_4wd.py` | Four TT motors and wheels under a plate, Test drive | Straight speed 2πrn; skid steer (qualitative) | no |
| `car_steered.py` | Rear TT drive, servo steering axle, camera, UNO, 2S pack, Test drive | Straight speed 2πrn; turning radius L / tan δ; saves two camera frames | no |
| `drone.py` | Quad from library frame, FC stack, LiPo, motors and props, Test drive / fly | Open-loop climb (ΣT − mg) / m; hover thrust = weight; collective = W / ΣTmax; g tan θ in pitch | no |
| `servo_step.py` | Anchored micro servo with a crank-disc horn | Settled angle; 90 % step time at the catalog's rated speed | yes |

"Needs editor" means the script reads the 250 Hz motion CSV. Unity writes that file on the machine running the workbench (`%USERPROFILE%\AppData\LocalLow\ParametricVR\Parametric VR\exports`), so those scripts work only against the desktop editor. The others read the workbench's snapshots, which arrive about once a second. Camera frames from `car_steered.py` are also saved on the workbench machine.

Each run takes one to four minutes, mostly waiting for the workbench: every AI command takes about 2 s to be acknowledged.

## Reading the results

Masses come from the parts' geometry and assumed densities. Motor, servo and propeller ratings are assumed typical values, not supplier data. Known differences from the expected values (air motor about 4 % slow, turns 10–17 % wide without a tyre model) are explained in the benchmarks page. If a change moves a result, update that page with the new numbers.
