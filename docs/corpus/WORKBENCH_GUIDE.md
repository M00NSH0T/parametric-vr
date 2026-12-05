# Workbench guide

## Start and connect

1. In `backend/`, run `uv sync --python 3.12 --extra dev --extra simulation --locked`, then `./run.ps1`. The normal backend port is **8000**. The validation suite's temporary loopback port is 8123.
2. Open `unity-app/` in Unity 6000.0.66f2 and play `Assets/Scenes/Main.unity`, or install the built Quest APK. Keep the Quest and Athena on the same reachable LAN.
3. In the app select **Backend URL**, enter Athena's actual LAN address including `:8000`, and press Enter. **Ping server** checks connectivity. The keyboard includes punctuation for URLs and signed numeric input. The address persists across launches.

The delivery policy permits HTTP to this machine's observed LAN address, `192.168.1.236`, the project's original `192.168.1.100` placeholder and loopback hosts only. Use `http://192.168.1.236:8000` when the backend runs on this machine with its current address. If Athena's address changes, use HTTPS or update the exact host in `Assets/NetworkSecurity/lan_network_security_config.xml` and rebuild. Other HTTP destinations remain denied by the Android network policy.
4. If building yourself, run **ParametricVR → 1. Configure Project Settings**, review Meta XR project requirements, then **2. Build Quest APK**. The configurator selects ARM64/IL2CPP, the supported classic Activity entry point and XR compositor timing rather than phone-display frame pacing.

From the repository root, install the delivery build with `adb install -r unity-app/Builds/ParametricVR.apk` after enabling Quest developer mode and approving the computer's USB debugging connection. The build artifact is intentionally ignored by Git. For an offline first check, launch the app, choose **Motor demo**, then **Physics**. Analysis and cloud CAD/acquisition additionally need the backend connection described above.

## Build with your hands

- Grip a part to translate and rotate it freely in six degrees of freedom. Direct edits use the part's own coordinate frame, including when it is oblique to world axes.
- Enable **Push / pull**. Drag amber dimension grips or a supported face to change actual named dimensions. Unsupported imported/freeform faces report that they need CAD remodeling. Numeric parameter controls remain available; **Rails** shows the optional older dimension rails.
- Empty left grip moves the design space; two empty grips change inspection magnification. **View 1:1** restores physical scale. Inspection magnification changes neither manufacturing dimensions nor solver mesh units. Pause physics before navigating and return to 1:1 before running it.
- **Multi select**, then touch parts with trigger. **Group** combines their handling; it does not weld them mechanically. Select one grouped member and Group again with a single selection to ungroup. **Duplicate**, **Undo/Redo** and X/Y undo/redo support recovery.
- Drag palette headers to arrange tools. **Recenter tools** places them relative to the current head position. **Help** recalls the controller bindings.
- Local templates work without a server. **Materialize CAD** sends the selected local template to the backend to make a real solid for STEP. Save/reopen with **Save/Load**. Imported mesh dimensions are provisional until checked/calibrated.

## Run a mechanism

1. Try **Motor demo** first. It creates an anchored mount, 20/40-tooth gears, finite-torque motor and crank. Select **Physics** or Robotics → **Run / pause**.
2. For your own parts, choose **Mate faces**, select the moving surface and then the target. Supported pin/bore dimensions infer a cylindrical fit and align local axes. Planar mates fix the selected relationship; **Revolute faces** and **Slider faces** set explicit motion types.
3. Anchor housings/frames as needed. Enable **Gravity** for ground/contact tests. Grabbing a simulated part applies forces instead of teleporting through its joints.
4. In **Robotics**, select a revolute part and choose **Rotary motor** or **Servo**, or select a slider and choose **Linear actuator**. Targets are rpm, degrees or meters respectively; effort is a finite torque/force cap. Target, direction, effort, stroke and density controls expose the initial assumptions.
5. **Couple two shafts** records the first selected revolute part, then the second. Known gear tooth counts supply the ratio; otherwise radial geometry proposes one. **Gear ratio** overrides it. This uses an ideal transmission with finite transferable torque, not resolved tooth contact.
6. **Reset simulation** restores the last run's start pose and definitions. While running, **Record motion CSV** starts/stops a 20 Hz log in `exports/`; pausing also closes it. Position/speed, drive torque commands and joint constraint reactions are separate columns. Target/effort units follow the joint/drive type; reaction vectors are world-frame measurements from the preceding physics step. Recording is capped at 30 minutes.

### Turn a static motor into moving parts

Import STL/STEP/GLB, select the motor, then **Infer motor parts**. Review each component with **Next component / Change role**; exactly one housing and one rotor must be selected. **Pick pivot / axis** lets a surface hit/normal correct the active inferred component. **Apply reviewed split** creates independent geometry/bodies and a rotor joint to the anchored housing.

If the STL is fused, choose a pivot/end face and a cut offset, then **Split at pivot plane**, review and apply the two capped volumes. A plane cut separates the visible volume only. Use **Shaft proxy** or supply separate CAD parts when hidden internal rotor geometry is absent. The app does not invent a physically verified motor from its external appearance.

## Inspect stress, strain and flow

Select a current part and open **Engineering**. Set material and grid resolution. For FEA choose support/load faces, enter local force X,Y,Z in Newtons, and run stress/strain. Without picked planes, minimum local X is fixed and maximum local X receives the force. Toggle stress/strain, probe the part, and **Save analysis** to retain the full input/settings/fields JSON.

For fluid flow choose speed, air/viscous fluid preset, grid and iteration limit, then run. Flow is along local +X. Results include velocity and pressure with an explicit convergence flag; a finished job can still be unconverged. These are coarse previews with the regimes and limits described in [implementation status](IMPLEMENTATION_STATUS.md). Geometry edits invalidate overlays. Automatic multibody reaction-to-FEA handoff is not implemented.

## Acquire a real object

1. Open **Camera → New / camera** and grant permission on the headset. Center the held object and **Capture view** for the front view.
2. **Find model first** identifies the image and searches Sketchfab. Without a vision key, enter **Object name/query** first. Review candidates and select one to import; source/author/license metadata accompanies the reference model.
3. If matches are unsuitable, rotate the object in 45-degree steps and capture each requested view through the full indexed orbit. Keep the object centered and consistent. Eight manual view slots do not prove complete top/bottom or hidden-surface coverage.
4. **Reject matches & generate** requests reconstruction only after a successful search and complete orbit. Provider failure is separate from no match. The adapter retains eight images and sends the four cardinal views supported by its current multi-image provider interface.
5. Inspect the result and use **Calibrate selected height** with a known real measurement in millimeters. This resizes the mesh physically; it does not create CAD history or verify every dimension. Stop the camera when finished.

Configure credentials only in ignored `backend/.env`: `OPENAI_API_KEY` for transcription/image identification, `SKETCHFAB_TOKEN` for authenticated catalog downloads, `MESHY_API_KEY` for reconstruction; ordinary AI CAD also accepts the existing provider configuration. Reconstruction may use paid provider quota. Deterministic local/CAD templates, numerical analysis and rigid-body mechanics do not need those cloud keys. `GET /capabilities` reports configured features without exposing credentials.

## Voice examples

Hold A on Quest (V on desktop), speak, then release. Examples: “motor demo”, “run physics”, “pause physics”, “undo”, “view one to one”, “save workspace”, “open engineering”, “open robotics”, “capture object”, “search object electric motor”, “set motor to 60 rpm”, “set servo to 30 degrees”, and “set actuator to 10 millimeters”. See `VoiceCommands.cs` for the exact supported phrases. Other descriptions follow the existing part-generation path. Speech transcription requires its configured provider even for commands that execute locally afterward.
