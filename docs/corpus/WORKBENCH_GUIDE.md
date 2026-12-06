# Workbench guide

## Start and connect

1. In `backend/`, run `uv sync --python 3.12 --extra dev --extra simulation --locked`, then `./run.ps1 -Port 8001`. Without `-Port` the launcher uses **8000**, or the next free port through 8010 if that port is occupied. On this PC, another application owns 8000, so the project server uses **8001**. Start it through `run.ps1`: it loads the user-scope provider variables (including the `openai_vr` alias), and a plain `uvicorn` start reports `llm: false`.
2. Open `unity-app/` in Unity 6000.0.66f2 and play `Assets/Scenes/Main.unity`, or install the built Quest APK. Keep the Quest and Athena on the same reachable LAN.
3. Open **Files → Backend URL**, enter `http://192.168.1.236:8001` for this PC's current server, and press Enter. **Check backend** checks connectivity. For another server, use its actual LAN address and reported port. The address persists across launches.

As of 2026-12-05 the development network policy permits HTTP to any host, so a changed DHCP address only needs a new **Backend URL**, with no rebuild. The previous fixed-IP list silently blocked addresses it did not name. Use `http://192.168.1.236:8001` for this machine's current address. Before distributing beyond the owner's headset, restore `cleartextTrafficPermitted="false"` in `Assets/NetworkSecurity/lan_network_security_config.xml` and serve the backend over HTTPS.
4. If building yourself, run **ParametricVR → 1. Configure Project Settings**, review Meta XR project requirements, then **2. Build Quest APK**. The configurator selects ARM64/IL2CPP, the supported classic Activity entry point and XR compositor timing rather than phone-display frame pacing.

From the repository root, install the delivery build with `adb install -r unity-app/Builds/ParametricVR.apk` after enabling Quest developer mode and approving the computer's USB debugging connection. The build artifact is intentionally ignored by Git. For an offline first check, launch the app, choose **Motor demo**, then **Physics**. Analysis and cloud CAD/acquisition additionally need the backend connection described above.

## Controller tools and palettes

Hold the **right thumbstick click**, flick toward a tool, and release to select it. The wheel provides Select, Push/pull, Mate, Library, Robotics, Engineering, Camera and Create. Release grip and trigger before opening it. Click the **left thumbstick** to show/hide the workbench palette. Its Create, Part, Assemble, Analyze, Library and Files tabs group the main workflows.

The workbench follows the left controller by default in XR. **Pin / float** on a palette header switches between controller attachment and room placement. Drag a cyan header handle to float/reposition a palette. Tool selection closes the previous contextual panel. Select/move returns to ordinary object handling. Desktop Tab toggles the workbench.

## Build with your hands

- Grip a part to translate and rotate it freely in six degrees of freedom. Direct edits use the part's own coordinate frame, including when it is oblique to world axes.
- Creating/selecting an editable part shows spatial dimension lines, pull grips and tappable values around the part. Pull a grip to edit its dimension; tap a value for a VR numpad. The first digit replaces the previous value. Decimal input, unit switching, Apply/Cancel and range validation are provided. **Part → All parameters** opens the optional advanced panel; it is hidden by default. Point at a value or pull handle to focus it; either thumbstick left/right cycles dimensions, and up/down changes the highlighted dimension. Right stick uses fine steps (0.1 mm or 1/64 inch), left uses coarse steps (1 mm or 1/16 inch). Return sticks to neutral after grabbing, typing or choosing a quick tool. A held adjustment is one undo gesture.
- Hold A and say **“set width to 60 millimeters”**, **“set height to two inches”**, or tap a dimension and say **“set this dimension to 25 mm”**. Controller, numpad and supported voice commands update the same parameter/history. A backend CAD part waits for its exact rebuild before export/physics.
- Enable **Push / pull**. Drag amber dimension grips or a supported face to change actual named dimensions. Unsupported imported/freeform faces report that they need CAD remodeling. Numeric parameter controls remain available; **Rails** shows the optional older dimension rails.
- Empty left grip carries the design space and turns it about the vertical (it stays level); two empty grips change inspection magnification and turn the view about the vertical. **View 1:1** restores physical scale. Inspection magnification changes neither manufacturing dimensions nor solver mesh units. Pause physics before navigating and return to 1:1 before running it.
- **Multi select**, then touch parts with trigger. **Group** combines their handling; it does not weld them mechanically. Select one grouped member and Group again with a single selection to ungroup. **Duplicate**, **Undo/Redo** and X/Y undo/redo support recovery.
- Drag palette headers to arrange tools. **Recenter tools** places them relative to the current head position. **Help** recalls the controller bindings.
- Local templates work without a server. **Materialize CAD** sends the selected local template to the backend to make a real solid for STEP. Save/reopen with **Save/Load**. Imported mesh dimensions are provisional until checked/calibrated.

## Run a mechanism

1. Try **Assemble → Motor playground** first. It creates an anchored mount, 20/40-tooth gears, finite-torque motor and crank. Select **Run physics** or Robotics → **Run / pause**.
2. For your own parts, choose **Mate faces**, select the moving surface and then the target. Supported pin/bore dimensions infer a cylindrical fit and align local axes. Planar mates fix the selected relationship; **Revolute faces** and **Slider faces** set explicit motion types.
3. Anchor housings/frames as needed. Enable **Gravity** for ground/contact tests. Grabbing a simulated part applies forces instead of teleporting through its joints.
4. In **Robotics**, select a revolute part and choose **Rotary motor** or **Servo**, or select a slider and choose **Linear actuator**. Targets are rpm, degrees or meters respectively; effort is a finite torque/force cap. Target, direction, effort, stroke and density controls expose the initial assumptions.
5. **Couple two shafts** records the first selected revolute part, then the second. Known gear tooth counts supply the ratio; otherwise radial geometry proposes one. **Gear ratio** overrides it. This uses an ideal transmission with finite transferable torque, not resolved tooth contact.
6. **Reset simulation** restores the last run's start pose and definitions. While running, **Record motion CSV** starts/stops a 20 Hz log in `exports/`; pausing also closes it. Position/speed, drive torque commands and joint constraint reactions are separate columns. Target/effort units follow the joint/drive type; reaction vectors are world-frame measurements from the preceding physics step. Recording is capped at 30 minutes.

### Build the reference mechanisms (air motor, car, drone)

These steps describe code compiled on 2026-12-06 that has not yet run in the simulator.

- **Library → Wheels, props, mechanisms** inserts editable parts with realistic sizes and masses: wheel, propeller, brushless motor, LiPo battery, flight-controller stack, crank disc, connecting rod, piston and air cylinder. New parts spawn beside each other instead of on top of each other.
- **Air motor:** anchor the air cylinder and crank shaft. **Auto mate / pin in bore** connects the piston's wrist pin to the rod's small end, the rod's big end to the crank pin, and the crank bore to a shaft. Select the piston's slider and choose **Drives → Air cylinder**: 400 kPa on the matched bore, force = pressure × area.
- **Car:** hardware TT motors and servos carry output-shaft data, so a wheel bore auto-mates to the motor shaft as a spinning joint. Use **Drives → Rotary motor** for the drive wheels and **Servo** for steering, then **Simulate → Test drive / fly**: the left stick is throttle and the right stick steers.
- **Drone:** put **Rotor thrust (prop)** drives on the four props (set max thrust per rotor), then **Test drive / fly**. Altitude and attitude are stabilised; the sticks command climb, yaw, pitch and roll. Flight is refused if total thrust cannot lift the weight.
- **Simulate → Mated parts collide** is off by default, so linkages and wheels can turn inside their mates; turn it on for cams and latches. **Contact** sets a part's collision to auto, convex (round, grippy: wheels and rollers) or voxel.

### Turn a static motor into moving parts

Import STL/STEP/GLB, select the motor, then **Infer motor parts**. Review each component with **Next component / Change role**; exactly one housing and one rotor must be selected. **Pick pivot / axis** lets a surface hit/normal correct the active inferred component. **Apply reviewed split** creates independent geometry/bodies and a rotor joint to the anchored housing.

If the STL is fused, choose a pivot/end face and a cut offset, then **Split at pivot plane**, review and apply the two capped volumes. A plane cut separates the visible volume only. Use **Shaft proxy** or supply separate CAD parts when hidden internal rotor geometry is absent. The app does not invent a physically verified motor from its external appearance.

## Inspect stress, strain and flow

Select a current part and open **Engineering**. **Material** cycles a generic plastic and named materials (PLA, PETG, ABS, Nylon PA12, aluminium 6061-T6, mild steel, stainless 304). A named material also supplies the yield strength, so the result shows a safety factor. **Grid** starts at *auto*, the finest grid that solves in a few seconds; 8/16/32/48 force a grid. For FEA choose support/load faces, enter local force X,Y,Z in Newtons, and run stress/strain. Without picked planes, minimum local X is fixed and maximum local X receives the force.

The summary gives max von Mises with the clamped-face peak in brackets. A fully fixed face is a mathematical singularity, so the headline is read 2 % of the part size away from it. It also gives displacement and the safety factor. Lines starting **!** are warnings: a feature lost below one cell, or a loaded feature only one or two cells across. Raise the grid until the number stops changing. Toggle stress/strain, probe the part, and **Save analysis** to retain the full input/settings/fields JSON. Benchmarks and accuracy: [engineering benchmarks](ENGINEERING_BENCHMARKS.md).

For fluid flow choose speed, **Air / water**, grid and step limit, then run. Flow is along local +X. The run stops by itself once the drag settles. The summary gives drag in newtons, the drag coefficient on the frontal area, and the blockage. Sides are periodic, so a part filling more than 5 % of the cross-section reads high drag, and the result warns you. Compare designs at the same grid rather than trusting the absolute value. Geometry edits invalidate overlays. Automatic multibody reaction-to-FEA handoff is not implemented.

## Acquire a real object

1. Open **Camera → New / camera** and grant permission on the headset. Center the held object and **Capture view** for the front view.
2. **Find model first** identifies the image and searches Sketchfab. Without a vision key, enter **Object name/query** first. Review candidates and select one to import; source/author/license metadata accompanies the reference model.
3. If matches are unsuitable, rotate the object in 45-degree steps and capture each requested view through the full indexed orbit. Keep the object centered and consistent. Eight manual view slots do not prove complete top/bottom or hidden-surface coverage.
4. **Reject matches & generate** requests reconstruction only after a successful search and complete orbit. The fixed printer to the right shows actual Meshy progress, with a moving print head as waiting feedback. A green beacon and spatial chime indicate the model is ready to collect from its build plate. Failure turns the beacon red and retains captures for retry. **Resume last job** restores the saved capture on the same backend after an app restart; Generate resumes its existing provider task rather than submitting another paid task. The adapter retains eight images and sends four cardinal views through Meshy v2, with an untextured 20,000-face mobile preview target.
5. The printer fits the pickup preview within its 270 × 230 × 180 mm build region; that is a display convenience, not a recovered real-world measurement. Use **Calibrate selected height** with a known real measurement in millimeters before designing around it. This resizes the mesh physically; it does not create CAD history or verify every dimension. Stop the camera when finished.

Configure credentials in ignored `backend/.env` or Windows user/system environment variables: `OPENAI_API_KEY` for transcription/image identification, `SKETCHFAB_TOKEN` for authenticated catalog downloads, `MESHY_API_KEY` for reconstruction. The launcher refreshes environment variables and accepts the owner's existing `openai_vr` alias when `OPENAI_API_KEY` is absent. Restart the backend after changing credentials. No keys go into Unity. Reconstruction may use paid provider quota. Deterministic local/CAD templates, numerical analysis and rigid-body mechanics do not need those cloud keys. `GET /capabilities` reports configured features without exposing credentials.

## Robotics hardware and printable mounts

Open **Library** from the wheel or **Library → Hardware catalog**. Browse Motors, Controllers, Cameras and Sensors, or search by name. Select a card, then **Insert part**. The initial twelve references include Adafruit servos, TT motors, Arduino-compatible/ESP32 boards, a servo driver, camera, IMU, distance sensor, a Raspberry Pi Compute Module 5 reference, and an Arduino Uno R3 PCB outline.

**Supplier / order** opens the product page; it does not place an order. Verify the exact SKU and model fidelity. The Uno reference contains board outline/holes only, without components; the Pi model is a locally installed official supplier reference. Other supplied CAD assets include their source/license attribution.

Select inserted hardware and choose **Make strap mount** for a rounded, editable plate with strap slots and chassis fastener holes. Adjust dimensions in the parameter panel and export real STEP/STL. This universal plate uses the source envelope; it does not infer OEM hole patterns or guarantee connector/cable clearance. Position and mate it to other parts to build the assembly.

## Voice examples

Hold A on Quest (V on desktop), speak, then release. Examples: “motor demo”, “run physics”, “pause physics”, “undo”, “view one to one”, “save workspace”, “open engineering”, “open robotics”, “capture object”, “search object electric motor”, “set motor to 60 rpm”, “set servo to 30 degrees”, and “set actuator to 10 millimeters”. See `VoiceCommands.cs` for the exact supported phrases. Other descriptions follow the existing part-generation path. Speech transcription requires its configured provider even for commands that execute locally afterward.

## Unit systems

The **Units** button in the workbench header toggles metric millimeters and inches. Voice **“use inches”** / **“use metric”** and product MCP provide the same switch. The preference persists. Spatial values, advanced values and new numeric entries use the chosen units; stored CAD parameters, physical dimensions, physics/analysis inputs and STL/STEP size do not change. Explicit units in voice/numpad entry are converted. Reference-height calibration is a separate action that intentionally rescales an unmeasured import.

## CAD features, symmetry, spirals and threads

Open **Create / Part → CAD features** (or **Part → Holes & pins**). **Holes & pins** is the first tab. Choose **Drill hole**, **Cut slot** or **Add pin / boss**, then point at any face of the selected part and pull the trigger. Placement snaps to the face's centre lines and a 0.5 mm grid. Depth 0 cuts through. **Pattern** makes a bolt circle around the picked point. **Copies around centre** repeats the whole feature around the part's vertical centre axis: 4 for quad motor mounts, 6 for a hexacopter. **Mirror** copies it left-right, front-back or to all 4 corners (chassis wheel mounts). Position, size, pattern, copies and mirror stay editable part values. Pins and holes made this way are found by **Auto mate / pin in bore**.

**Finish** provides edge rounding (fillet), bevel (chamfer), vertical/top/bottom/all edge scope, radius/bevel size, and wall taper angle. Supported local templates are converted into exact CAD automatically. Imported reference meshes need CAD remodeling before these solid operations. Invalid features retain the current design and report failure.

**Symmetry** selects a part-local XY/XZ/YZ plane and offset in millimeters. **Mirror copy** creates an independent mirrored part. **Linked symmetry** retains the selected negative/positive side of the plane and reflects it through the selected part's editable feature history; later source dimension changes rebuild both sides. This preserves holes on the retained side rather than filling them by unioning two complete asymmetric designs. **Disable symmetry** disables the latest mirror feature and removes the reflected side, retaining the editable source. Workspace history and backend model identity preserve the feature history across reopening. This first version selects plane/offset and edge classes; arbitrary picked-edge/plane editing is not yet supplied.

**Curves** creates configurable helices/springs, planar spline spirals and printable threads. Radius, pitch, turns and wire diameter are editable. Thread diameter/pitch/length and handedness remain parameters on the resulting solid (advanced values include non-length controls). External **Thread selected** requires a matching cylindrical diameter and replaces the initial local-height interval with thread geometry. Internal threads are available through the typed CAD/MCP operation. The thread uses bd_warehouse's ISO-profile construction, but printed clearance, lead-ins, fit class and mechanical performance need validation; this is not a certified fastener design.

## Built-in product MCP

The backend now serves **`http://127.0.0.1:8001/mcp/`** using the official MCP Python SDK and Streamable HTTP. This is the product interface; Meta XR Operator remains a separate development/testing interface on port 8720.

For a local Codex CLI MCP connection, run `codex mcp add parametric-vr --url http://127.0.0.1:8001/mcp/`, then start a client session that loads that connection. This command is provided as setup guidance; the project does not modify Codex's personal configuration automatically. Use the actual backend port if different.

Discover tools with MCP `tools/list`. CAD tools create exact primitives/features, descriptions, finishes/symmetry/threads/curves and regenerate models. `hardware_catalog` reports source, units, fidelity and supplier links. Runtime tools inspect/create/import/select/place parts, edit dimensions, anchor/density, mate parts, configure drives/couple shafts, run physics, review motor decomposition, export, save/load/history, submit analysis and operate acquisition/fabrication. `workshop_inspect` supplies stable runtime/model IDs. When more than one workbench is active, provide its `runtime_id`.

A runtime action first returns **queued**, then **running**, and only **completed/failed** after Unity acknowledges it. Poll `workshop_result(command_id)` and inspect the scene before claiming success. Reconstruction acknowledges submission/resumption and exposes printer progress separately; it can use paid provider quota. Analysis returns a job ID for `analysis_result`. The Unity workbench must be running and connected to this backend for runtime actions; CAD/catalog tools also work without Unity.

MCP access is local-only by default, with browser-origin checks. Remote access requires a separately configured `PARAMETRICVR_MCP_TOKEN` and bearer authorization; it is not enabled by adding provider keys. No tool exposes arbitrary scripts, secret values or unrestricted file paths. Physical headset tracking, camera/microphone permission and engineering solver limitations still apply to AI-controlled workflows.
