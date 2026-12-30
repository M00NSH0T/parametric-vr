# Parametric VR project memory

Snapshot: 2026-12-04. Requirements status: **owner-confirmed goals with draft technical details and phasing**. Technical baseline: commit `9ee683cb91302698159f360d025ec621dff76671` plus existing local Unity configuration changes.

Implementation was subsequently integrated in the same working checkout. Read [implementation status](IMPLEMENTATION_STATUS.md) and [workbench guide](WORKBENCH_GUIDE.md) for current behavior, evidence and remaining external checks. The baseline observations below are historical where explicitly labeled.

## Product intent

Parametric VR is a mixed-reality design and engineering workspace for Meta Quest 3. Users create parts by voice/text or acquire models from real objects, directly push/pull and orient geometry with Quest controllers, mate parts through geometry-driven constraints, and evaluate assemblies through physics, stress/strain finite element analysis, and fluid dynamics. Manufacturing export remains part of the workflow. The existing wing-hinge simulation is an example/template and testbed for these broader capabilities.

The owner explicitly identifies **ShapesXR and Gravity Sketch as interaction references**: the application should work similarly and include the additional engineering/acquisition features above. Use [the interaction reference review](INTERACTION_REFERENCES.md) and Feature 21 of the technical requirements when designing the controller/workspace experience. Specific tools and bindings remain design proposals unless separately confirmed.

The owner also explicitly references **Tony Stark's holographic workshop** as the desired experience: immersive hands-on engineering, coherent holographic visual feedback, voice assistance, and physically functional robotic mechanisms. This is an interaction/presentation reference, with actual engineering behavior and clear computation states underneath it. On 2026-12-04 the owner authorized integration into the existing app and asked for continued implementation and validation until the requested features work.

The current direction is a native headset client connected over the local network to a Python CAD backend on the Windows machine referred to as **Athena**. Desktop Play mode supports development without wearing the headset. The recent thread recommends native Quest first and leaves SteamVR as a possible later target; the owner's explicit platform decision is still to be confirmed.

Detailed requirements and acceptance criteria are in [Technical requirements](TECHNICAL_REQUIREMENTS.md).

## Evidence and confidence

| Source | What it establishes |
|---|---|
| [Test VR App Setup](https://chatgpt.com/c/6aa12171-f948-83ea-90a6-6c33f5aa6445) | Available recent platform/setup discussion and the owner's report of completing the setup wizard and installing Meta XR Simulator |
| Owner clarification in this chat, 2026-12-04 | Confirms direct controller push/pull and intuitive relative-axis alignment, geometry-driven part mating and physics, stress/strain FEA, fluid dynamics, and camera acquisition that searches existing models before generating from a full 360-degree capture |
| Owner reference direction and [official-guide review](INTERACTION_REFERENCES.md), 2026-12-04 | Owner requests interaction similar to ShapesXR and Gravity Sketch; official guides supply concrete examples for the proposed spatial tool, grab/edit, snapping, navigation, and scale requirements |
| [README](../../README.md) | Product description, developer setup, controls, dimensioned CAD examples, simulation workflow, confirmed goals, and remaining roadmap |
| [Backend implementation](../../backend/app/) | Actual generation, feature modeling, regeneration, export, transcription, import, persistence, and simulation behavior |
| [Unity scripts](../../unity-app/Assets/Scripts/) | Actual runtime scene, rig choice, controls, UI, templates, imports, exports, and API client |
| [Backend tests](../../backend/tests/) | Existing executable checks and concrete example dimensions; their existence does not establish a current passing run |
| [Unity package manifest](../../unity-app/Packages/manifest.json) and [project settings](../../unity-app/ProjectSettings/) | Current checkout configuration, which can differ from earlier chat advice |

The chat retrieval returned five exchanges from the recent setup discussion, ending on 2026-12-03. It reported no further page. Earlier design discussion, any original plan, and screenshot contents were not available in the returned messages. This corpus therefore combines that retrieved discussion with repository evidence; it is not a verified reconstruction of the entire lifetime of the chat. The README mentions `.cursor/plans/`, but that directory is absent from this checkout.

## Recent conversation memory

1. The owner asked whether the application would eventually run natively on Quest or become a SteamVR game. The assistant recommended **native Quest 3 first**, with passthrough and interaction on Quest and CAD/MuJoCo work on Athena. SteamVR was described as a later possibility. This was advice, not an explicit owner confirmation.
2. Setup encountered a Meta package-registry error. The assistant discussed SDK version `203.0.0` and a registry fallback. These were historical troubleshooting details, not current dependency requirements.
3. The owner reported that setup worked, that they completed the wizard, and that they installed Meta XR Simulator.
4. The assistant proposed testing `Assets/Scenes/Main.unity`, checking XR versus desktop rig selection, pinging the backend, spawning a washer, and grabbing it. No successful simulator or physical-device test result was included.
5. The owner expected desktop control. The previous assistant explained that its session was cloud-based and recommended opening this repository in a local session. That limitation belonged to that session; it is not a property of the application or a permanent limitation on future agents.

## Owner-confirmed product goals

The owner clarified these goals on 2026-12-04. They establish intended capability, not completion or a first-release deadline.

- **Direct spatial interaction:** Users push/pull and adjust relative axes using Quest controllers as naturally as aligning a needle in a bean bag. The core workflow must not require selecting a global axis, locking degrees of freedom, or rotating one fixed axis at a time. Sliders and numerical controls supplement direct interaction.
- **Interaction references:** ShapesXR and Gravity Sketch establish the intended spatial design experience. Carry that experience into exact CAD, assembly, analysis, voice, and camera workflows. Near/distant selection, geometry-element editing, tool palettes, workspace navigation, snapping, and recovery are concrete proposed elaborations documented in Feature 21.
- **Geometry-driven assembly physics:** Users intuitively mate parts; geometry drives the resulting constraints and permitted motion. The engine should support general user-created/imported assemblies. The wing hinge is a reusable example/testbed, not the product's simulation scope.
- **Full robotic assemblies:** Import motors from CAD or a static online STL, intelligently decouple rotor/shaft from housing, and let the physics engine transmit drive motion/load through gears, wheels, and crank arms/linkages. Include servo motors and linear actuators. Feature 22 records the confirmed goal and proposed decomposition, drive, transmission, control and validation details. Ambiguous/fused meshes need a review/correction or explicit proxy workflow.
- **Engineering analysis:** Support finite element analysis of stress and strain and support fluid dynamics in addition to rigid-body assembly physics. Initial solver regimes are recorded in implementation status; broader scope and quantitative validation budgets remain open.
- **Camera acquisition:** Use the Quest's built-in camera imagery to identify a real object, search online for an existing matching 3D model, and import a suitable model first. If no suitable model exists, generate one from guided capture while the user rotates the object through a full 360-degree view. Track missing views rather than claiming full coverage from a single image.

- **AI design partner (owner, 2026-12-14):** The owner wants to describe a design in the headset and have the AI build and rearrange it, for example laying out a drivetrain and asking it to design a frame around it. They want to talk to Claude directly in the headset on their own Claude plan, for personal use; selling the software would need another arrangement, to be worked out then. Projects are named files, and the AI conversation is saved and reopened with the project (HSET-41).

## Remaining baseline and technical details to confirm

- Native Quest 3 is the first delivery target, with a passthrough workbench and controller interaction.
- Unity owns presentation and interaction; the Python backend owns exact CAD construction and AI orchestration. Initial backend deployment is Athena over Wi-Fi/LAN.
- Voice and typed prompts lead to the same generation path. Exact numeric dimensions and inch/millimeter conversions must survive generation, editing, display, and export.
- Parameter controls and direct geometric editing must remain consistent with the actual model. Mapping controller push/pull to faces, features, and dimensions, and separating editing from object placement and display magnification, still need detailed interaction design.
- STL supports printing workflows; true solid STEP supports CAD/CAM handoff. Supplier STEP is imported for reference display.
- Deterministic templates remain usable without an LLM API key. On-device templates also remain usable without the backend.
- The wing-hinge fixture is an example/testbed within the confirmed general physics goal. Solver architecture and implementation order for general assemblies, FEA, and fluid dynamics remain open.
- Camera acquisition is a confirmed product goal, with delivery timing open. Anchored assembly retains its unconfirmed roadmap status; assemblies/mating are no longer merely an optional roadmap item.
- Owner-confirmed on 2026-12-06 (HSET-20 to HSET-27): ask before turning a pulled-out cut into an extrude; hollow with a wall thickness and chosen open faces on any shape; Shapelab-like clay sculpting blended with exact parametric features (mirror plane, precise holes); undo / redo, save / load and export; coloured 3MF export for Bambu Studio; parts pulled from store pages with links and weekly-updated prices for comparing parts; spec sheet to model with the option to save to the library. Sculpting and slicer export are therefore confirmed goals, no longer roadmap items. Implementation choices are in the requirements and pending owner review.

## Architecture and important distinctions

| Layer | Responsibility and relevant sources |
|---|---|
| Unity bootstrap | [AppBootstrap](../../unity-app/Assets/Scripts/Core/AppBootstrap.cs) creates the runtime workspace, backend client, lighting, and panels. [Main scene](../../unity-app/Assets/Scenes/Main.unity) is the entry scene. |
| XR and desktop | [XRRigBuilder](../../unity-app/Assets/Scripts/Core/XRRigBuilder.cs) builds an OVR passthrough rig or desktop fallback. [Interaction](../../unity-app/Assets/Scripts/Interaction/) implements pointer selection, controller grabs, and two-controller scaling. |
| Editable model | [ParametricModel](../../unity-app/Assets/Scripts/Parametric/ParametricModel.cs) manages local versus backend models. [ParameterPanel](../../unity-app/Assets/Scripts/UI/ParameterPanel.cs) and [DimensionHandles](../../unity-app/Assets/Scripts/UI/DimensionHandles.cs) expose dimensions. |
| API | [main.py](../../backend/app/main.py) exposes health, generation, structured features, regeneration, export, STEP preview, and transcription. [BackendClient](../../unity-app/Assets/Scripts/Net/BackendClient.cs) consumes the runtime routes. |
| CAD | `build123d`/OpenCascade builds solids in millimeters; GLB provides meter-scale previews. [features.py](../../backend/app/features.py) implements constrained dimensioned parts. |
| AI | [llm.py](../../backend/app/llm.py) generates Python CAD code. [feature_assistant.py](../../backend/app/feature_assistant.py) interprets `CAD part` descriptions into a constrained feature schema. These use different provider-selection rules. |
| Execution and storage | [executor.py](../../backend/app/executor.py) runs generated code in a subprocess; [runner.py](../../backend/app/runner.py) builds and exports; [store.py](../../backend/app/store.py) persists source and parameters under ignored `backend/output/models/`. |
| Mechanical simulation | [hinge_sim.py](../../backend/app/hinge_sim.py) is an independent CLI workflow using optional MuJoCo dependencies. The original CLI is independent; the integrated Unity workbench now uses PhysX plus backend FEA/CFD jobs. |

The integrated architecture now includes an assembly constraint representation, Unity PhysX preview, persisted Python linear FEA/laminar CFD jobs and result fields, MRUK camera capture, Sketchfab search/import and a Meshy multi-image adapter. These are implementation choices under the confirmed goals, with fidelity and validation limits in implementation status. The independent MuJoCo hinge remains a testbed; it is not the general FEA/CFD solver.

### Three kinds of geometry

- **Local editable templates:** wine glass, cylinder, tube, box, hex prism and spur gear. Generated on the client; STL export is available. Materialize CAD creates the corresponding exact solid on the backend for STEP.
- **Backend editable models:** canned socket wrench, washer, hex bolt, wine glass; free-form AI models; structured feature parts. Have stored source, a model ID, editable parameters, and kernel-backed STEP/STL export.
- **Imported reference models:** STEP/STP, STL, OBJ, GLB/glTF previews. They have no inferred editable feature history or backend model ID. Keeping the original supplier STEP file does not make its preview a parametric CAD model.

## Current feature state and limits

The original repository inspection found only the basic CAD workspace and hinge CLI. Integration now supplies supported local face/dimension push/pull, free 6DoF manipulation, inspection-only workspace scaling, history/save/load, geometry-assisted mates, rigid-body mechanisms, reviewed motor separation and explicit correction tools, finite-effort drives/transmissions, numerical stress/strain and flow previews, and the search-first camera pipeline. [Implementation status](IMPLEMENTATION_STATUS.md) maps features to code, tests and limits.

Dimensioned CAD still supports one box/cylinder base with ordered Z holes and +Z bosses. Conversational arbitrary editing of an existing CAD feature history, freeform imported-mesh CAD recovery and general assembly FEA are not implemented. Bare-hand interaction remains unconfirmed scope.

Two-controller empty-space magnification changes the design-space view transform while model-local mesh/parameters and manufacturing exports retain their dimensions. Explicit push/pull edits change named dimensions. Physics starts at 1:1. Unknown acquired-model scale remains labeled until calibrated from a real measurement.

The physics preview uses ideal joints/gears and coarse occupied-voxel contacts. FEA is small-strain isotropic linear elasticity, and CFD is low-Mach laminar external flow. Neither simulation completion nor a colored field establishes an engineering-grade result. Imported motor ratings, materials and density remain assumptions until specified/validated. A fused external STL cannot reveal missing internal rotor geometry; explicit cuts/proxies are labeled as such.

OpenAI identification/transcription/CAD and one real Meshy reconstruction have now passed live provider checks using the owner-configured environment variables. Authenticated Sketchfab downloads remain unconfigured. No adb-connected physical Quest was available; native camera/microphone/controller/performance acceptance remains outstanding.

## Development snapshot

- Workspace: `C:\Python Code\ParametricVR-Git`; Unity project: `unity-app/`; backend: `backend/`.
- Unity project version: `6000.0.66f2`. Current working manifest specifies Meta XR Core `210.0.0`, glTFast `6.19.0`, XR Management `4.5.4`, and OpenXR `1.17.0`. OpenXR was upgraded from 1.16.1 on 2026-12-05 for XR Operator API-layer support. A fresh APK containing the upgrade and the 2026-12-05 review fixes was built that evening (min SDK 32, target 34); see implementation status.
- Python package declares `>=3.11,<3.15`; README simulation workflow selects Python 3.12 and the optional `simulation` extra.
- Existing local changes at capture: `OculusProjectConfig.asset`, `OpenXR Package Settings.asset`, `manifest.json`, and `packages-lock.json`. Preserve these changes unless the owner requests otherwise. Integration work adds application/backend code and tests as well as this corpus; preserve the original local configuration intent.
- Backend defaults to port 8000. The sample Unity URL `http://192.168.1.100:8000` is a placeholder, not a verified Athena address. Override with `server.txt` under the app's persistent-data folder.
- API keys belong in ignored `backend/.env`; use [`.env.example`](../../backend/.env.example) for variable names. No secret values are needed in this corpus.
- Do not infer passing tests from commit `644a41c` being titled “Stable and working!” or from the README's test claim. The subsequent integration ran backend and isolated Unity checks and built an ARM64 Quest APK; see implementation status for dated evidence. A physical headset test is still outstanding.

## Validation and next work

On 2026-12-05, PC control and the Meta XR Operator skills established a live, focused Meta XR Simulator session. Simulated right-trigger input created a box; grip input translated and rotated it together. Startup rig selection was fixed to recognize an initialized XR loader before the display/HMD's first running frame. A separate regression verified that an external 40→50 mm model edit updates the parameter panel without reselection. A controller face gesture changed geometry, but the intended 10 mm change was not reproduced accurately; do not treat gesture precision as passed. See [the dated XR session report](XR_SESSION_2026-12-05.md) for evidence and setup changes. Physical headset testing is still outstanding.

The owner explicitly authorized PC/Unity control and permanently authorized the right-hand **“I wish to continue at my own risk”** choice on Unity's **“Unity is running as administrator”** warning. This is specific to that Unity warning; it does not authorize unrelated security changes. Keep one editor for this checkout and verify the previous process has exited before reopening it.

Further testing found and repaired inward primitive winding, open angular seams, degenerate gear/pole triangles, nonconforming gear root caps and analysis-export job association. Expanded isolated Unity checks and independent verification of six STL exports passed. The full backend run passed 45 tests before the matching backend gear-outline update; a targeted local CAD rerun followed. Live XR precision after these repairs and a fresh APK remain outstanding. The latest restart checkpoint is in the [XR session report](XR_SESSION_2026-12-05.md). The owner requested a Meshy MCP balance check; Meshy tools were absent in this chat, so the balance is unknown and they were told to restart Codex/new thread. They explicitly said not to ask for their API key.

After the owner added user environment variables and restarted Codex, a direct connection to the configured Meshy MCP server succeeded (version 0.6.13). Its `meshy_check_balance` returned 1,100 monthly credits and 0 permanent credits. This supersedes the unknown-balance state above; no generation was run. The chat's exposed tool inventory still lacked Meshy, but the configured stdio MCP server worked. Do not request or print keys; the backend expects `OPENAI_API_KEY`, while the owner's OpenAI user variable is named `openai_vr` and still needs launcher mapping.

**Mechanism modeling pass, 2026-12-05/06.** The owner asked the assistant to model an air motor, a microcontroller car and a simple drone, close the UX gaps found, reorganize the flow, and iterate at least twice. They also asked for the FEA and physics results to be sanity-checked against real benchmarks, and to stop if weekly usage passes 60 %. Feature 26 records the request.

- Pass 1 ran live in the simulator. It found no face-placed holes; pins on bosses ignored by mates; no pneumatic, thrust or flight drives; jamming voxel contacts inside mechanisms; overlapping spawns; no AI delete; and no shaft data on catalogue motors. Those gaps were closed in code.
- Benchmarking showed the old FEA locked by about 70 % in bending and the CFD leaked mass. Both solvers were rebuilt; evidence is in [engineering benchmarks](ENGINEERING_BENCHMARKS.md).
- Pass 2 added copies around the centre and mirror-to-corners for placed features (quad motor mounts, chassis corners). It also exercised crank-pin and drone-arm FEA against hand calculations.
- **Outstanding (superseded by the live session below):** the desktop display became unavailable mid-pass, so the Unity edits are compiled offline only. The open editor runs older code, and no live pass 2 or PhysX benchmark has been run.
- **Open gaps:** camera FPV preview (since implemented, below), rectangular hole patterns, and a mirror-and-mate shortcut.

**Live mechanism session, 2026-12-06 (assistant work with verified runtime results in the Unity editor; no owner decisions).**

- With the display back, the assistant rebuilt the air motor, the car (two passes) and the drone in the editor (desktop Play mode, live PhysX) through the AI bridge and checked them against hand calculations ([engineering benchmarks](ENGINEERING_BENCHMARKS.md#unity-physx-mechanisms-live-2026-12-06)). Pendulum period −0.05 %; air-motor dyno −4.0 to −4.5 % (cause unconfirmed); car straight speed −1.2 %; turning radius +10 to +17 % (no tyre model, not fixed); servo within 4–13 ms of rated step time after the fix; drone hover, pitch and open-loop climb within 0.4 %.
- Bugs found live and fixed: Unity's spin cap and default damping; a 100 Hz step and an instantaneous pneumatic law that blew the air motor apart; drives landing on the wrong joint; a flight controller that used only the frame plate (first flight flipped); servos 5–10× slower than rated; locked-axle steering; an AI-bridge serialization fault that stopped the bridge.
- Added (assistant implementation choices, pending owner review): auto pin-in-bore revolute/slider rule, steering axle component, camera view (`CameraFeed`, `workshop_camera`), electronic differential and skid steer in test drive. The steering axle was added to the VR Wheels, props, mechanisms page afterwards (compile-checked, not yet tried in the headset).
- At the owner's request, the benchmark scripts were moved from session scratch space into `backend/live_benchmarks/`, so the PhysX table can be rerun. A live rerun of all six reproduced the table.
  - Correction: the drone's open-loop climb had stayed level only because all rotors spun the same way, which acts as a gyroscope. With normal opposite pairs an unstabilised craft tips, as a real one would.
  - The air motor's −4 % is identical at three loads, so its joint-compliance explanation is now marked unconfirmed.
- User guidance learned: single-cylinder engines need a flywheel to run under load; set rotor drives while paused.
- **Open:** TGS solver unchanged; the 500 Hz step needs a Quest frame-time check; servo speed, propeller C_T and camera field of view are assumptions; motors are ideal speed-controlled joints, not DC curves. XR Simulator and Quest runs remain outstanding. Status: [implementation status](IMPLEMENTATION_STATUS.md).

**First Quest install feedback, 2026-12-06.** The owner installed the build on the Quest 3 (Developer Mode enabled that day) and reported that the app had no way to exit (owner feedback). The assistant added **Exit app** to the workbench palette header with a second-press confirmation and no automatic save (assistant design choice, pending owner review; compiled, not yet tried on the headset). The owner's further feedback from that test followed the same day (next paragraph).

**Quest feedback pass, 2026-12-06 (owner requests HSET-03 to HSET-11; assistant implementation, pending owner review on the headset).** The owner's five-point feedback from the first Quest test (grabbable handles with thumbstick fine-tuning and a click-to-open numpad; a much larger coloured parts library; collidable parts with easier mating and screws that make their own holes; easier layered extrusions, path extrusions and plane-based cuts; a movable printer that stays level), the follow-ups (about 30 categories of parts with gear specs and ratios, graphical menus, a survey of the leading PC and VR CAD tools) and "don't limit yourself to just a dozen ideas from the research" were worked through in one pass. The assistant's choices are listed under HSET in the technical requirements; the triage of every survey idea is in the [CAD feature survey](CAD_FEATURE_SURVEY.md) §4. Library: mechanical, gear, standard and electronics families (the electronics set is 100 families, 471 size presets) with rendered colour icons (286 icons, all built). Assembly: screws fasten on release, Fill holes, magnetic pin-in-bore snap, flush snap, live clearance, axis inference and lock, gizmo, clash check, exploded view (button or two-hand spread). Modelling: sketch tool with Up To / through depth snapping, revolve, loft, freehand cleanup and midplanes, booleans as editable features, feature history, variables with linked dimensions, copy along a path. Inspection and files: measure, section, versions and autosave, saved views, 2-D drawings (SVG). Access: picture menus, a contextual selection bar and a wrist quick menu (left controller palm-up). Verified (assistant checks, not owner acceptance): backend pytest 72 passed; the isolated Unity batchmode suite passed all eight sections on the final code; the suite also exposed and fixed a pre-existing 422 that broke stress and flow submissions from the app. Not yet tried on the Quest or in the XR Simulator. Construction lines (S4) and the deferred survey items remain open. Status: [implementation status](IMPLEMENTATION_STATUS.md).

**Owner's first look at the feedback build, 2026-12-06 (owner feedback).** "looks a lot better." One problem right away: opening another menu (for example gears) while the main menu was pinned to the controller pinned the second menu to the same controller with the first still open, and "they blend together in an unintended way." The assistant's fix (pending owner review): one palette on the left controller at a time; the newest takes the spot, the workbench returns when it closes, and the left stick goes back to the main menu. The startup log also showed a parts-library exception, fixed. Both fixes are in the 16:22 build, installed on the Quest at 16:25; not yet tried by the owner.

**Owner's second look, 2026-12-06 (owner feedback; HSET-13 to HSET-18).** Handles stayed behind after a part was deleted. After a part was turned, its handles stayed on the original (now back) side. Dimensions should stay hidden until asked for. Part-menu round and bevel "doesn't do anything". The owner made a box but "couldn't figure out how to cut anything out of it or round any edges", which are the first steps in making a part. The owner asked that the other menus be tested more before the next build. The owner also asked that the air motor and the other parts be made with the app's own design tools, and that missing tools be built rather than covered by voice. Context menus: select edges to get round and bevel, or select a face (plane) to extrude or cut from it. The owner stressed: "I want to be able to round any edges i want easily", not just the edges of a test part. The assistant's implementation (pending owner review on the headset):
- Point-and-pick edges and faces with a selection-bar context menu.
- Exact rounds of picked edges.
- Dimensions behind **Size**.
- Handles on the facing sides that leave with a deleted part.
- A scripted press of every menu button (the menu crawl), with the silent ones made to report what happened.
- A scripted build of the air-motor parts through the app's own controls.

The owner then asked for the most useful features from the CAD research that were still missing (HSET-19). The assistant chose Pull a face, Round/Bevel a whole face's edges, click a feature to edit or remove it, counterbore/countersink holes, and the Groove tool with full-round ends. In batch testing (not on the headset), the air motor then built through the app's controls with 0 gaps, the suite passed, and a second menu crawl found 0 errors. Results are in [the implementation status](IMPLEMENTATION_STATUS.md).

Use the [feature acceptance criteria](TECHNICAL_REQUIREMENTS.md) as the review checklist. The practical validation sequence is backend checks, desktop Play mode, XR Simulator, then a native Quest 3 build and physical-device test. Simulator results cannot establish real passthrough, microphone permission behavior, or native Android compatibility.

Commands and setup are in the repository README. `backend/e2e_check.py` takes its target from its first argument or `PVR_BACKEND_URL`, defaulting to `http://127.0.0.1:8001` (changed 2026-12-05). MuJoCo tests skip when MuJoCo is unavailable.

## Decisions and remaining design choices

| ID | Decision |
|---|---|
| D01 | Confirm native Quest 3 first, with SteamVR deferred. |
| D02 | Confirm Athena/LAN backend as the initial architecture; define whether fully offline or standalone CAD is a later goal. |
| D03 | Decide whether controller interaction is sufficient for the first release or bare-hand tracking is required. |
| D04 | General assembly physics, geometry-driven mating, stress/strain FEA, and fluid dynamics confirmed on 2026-12-04; hinge is a testbed. Choose solvers, analysis scope, integration architecture, and implementation phases. |
| D05 | Direct controller push/pull and free relative-axis alignment confirmed on 2026-12-04. Define gesture-to-geometry mapping and whether two-controller scaling changes inspection magnification or manufacturing dimensions. |
| D06 | Assemblies/mating confirmed on 2026-12-04; decide implementation order and supporting save/load, undo/redo, and conversational editing scope. |
| D07 | Camera acquisition with image-based online model search before 360-degree generation confirmed on 2026-12-04. Choose capture/reconstruction and search integrations and timing; prioritize the remaining measurement and anchor roadmap (sculpting and slicer export confirmed 2026-12-06). |
| D08 | Set release acceptance budgets for dimension accuracy, frame rate, generation latency, and model complexity. Existing values are implementation defaults, not owner-approved targets. |
| D09 | ShapesXR/Gravity Sketch interaction direction confirmed on 2026-12-04. Choose initial spatial creation/editing tools, direct/ray selection, navigation versus model-edit gestures, controller bindings, and recovery behavior using the reference review. Individual proposed tool details remain open. |
| D10 | Complete robotic assembly testing confirmed on 2026-12-04: static-STL motor/rotor decoupling, physics-powered gears/wheels/cranks, servos and actuators. Choose component-inference/correction methods, drive parameter sources, transmission/contact fidelity, control interface and scale/accuracy budgets. |

## Keeping this memory current

Record owner confirmations against decision IDs, date them, and update the corresponding technical requirements. Keep source evidence, implementation status, and validation results distinct. When behavior changes, update the relevant feature section and this snapshot rather than accumulating contradictory notes. Add newly accessible historical evidence with its source and scope; do not silently treat earlier assistant advice as an owner decision.

## Controller workshop and fabrication update, 2026-12-05

Owner confirmed quick controller tools, attached palettes, a robotics hardware library with supplier/STL/CAD references, attractive printable connecting parts, and a fixed side printer for Meshy jobs with progress, green completion beacon and chime (Feature 23). Implemented eight-tool right-stick wheel, left-stick menu toggle, six workbench categories, contextual pin/float palettes, twelve sourced hardware references, editable rounded universal strap plates and printer pickup flow. The library includes Adafruit motors/boards/camera/sensors, locally cached official Pi CM5 STEP geometry, and an explicitly PCB-only Arduino Uno reference. Supplier links open product pages without ordering.

Later owner additions are recorded in Features 24–25 and PLAY-06 of the **master technical requirements**: dimensions annotated on the part with pull handles, exact VR numpad and verbal dimension entry; modern professional menus; plane mirroring with optional maintained symmetry; bevels/chamfers, edge rounds/fillets, spirals/helices, tapering and threads; and built-in MCP control across supported application features. The owner explicitly requires every chat requirement to be captured there and continued reference to that document during implementation. These are confirmed goals; implementation/verification status must be recorded separately and must not imply completion merely from capture in the requirements.

The owner further confirmed thumbstick dimension adjustment and switching inches/metric unit systems (DIM-04/DIM-05). Unit-system changes are display/input preference changes that preserve physical geometry and export dimensions; they complement direct pulls, voice and numpad entry.

The final full backend run passed 51 tests after adding CAD/MCP coverage, including preservation of mirrored holes from the retained symmetry half. The latest isolated Unity suite passed hardware insert/mount/history identity, fitted printer pickup and capture recovery, on-part numpad/voice dimensions, native edge rounding, linked half-plane symmetry/source edits/disable, serializable AI snapshots, CAD/FEA/CFD and articulated motor physics. Multi-submesh glTF import now includes every visible CAD face in physics/export/selection. Live controller tool selection and palette pinning were exercised; measured 10 mm controller movement changed actual box depth 40→50 mm. The previous APK remains stale until the pending rebuild completes.

**Review-fix pass, later on 2026-12-05.** Owner instruction: fix all identified bugs, then improve alignment with the chat and formal requirements, controlling Athena directly. A whole-codebase review led to backend fixes (77 tests pass) and Unity fixes. These were checked live in the simulator through product MCP and XR Operator controller input: annotations, thumbstick, units, fillet, export and undo. One assistant implementation choice is recorded, not an owner decision: one-hand world navigation now turns about the vertical only, and two grips also turn the view (D05/D09 remain open). The Android policy now permits cleartext HTTP for development, so a changed DHCP address only needs a new Backend URL; it must return to HTTPS-only before wider distribution. Three native editor crashes in the DX11/XR texture path remain unexplained. Full record: [code review fixes report](REVIEW_FIXES_2026-12-05.md).

The actual project backend is on port 8001 because port 8000 belongs to another application. Default scene URL is now http://192.168.1.236:8001, overridden by persisted server.txt. Launcher imports missing Windows user/system provider variables and supports openai_vr as OPENAI_API_KEY. Credentials remain private and are never sent to Unity. Live transcription, dimensioned AI CAD, image identification/search and one Meshy v2 reconstruction passed; do not regenerate merely to demonstrate the printer—resume saved acquisition f152bcf45b2f43c0becddf80c449ef66. Meshy output has unknown physical scale and is fitted within the printer build region as a labeled pickup preview pending measurement calibration. Product MCP now exposes 29 tools; live runtime acknowledgements passed model creation, dimensional editing, pose, exact rounding, linked symmetry, STEP export and resuming that saved Meshy task. The VR numpad was opened and operated using real simulated controller trigger input; resulting width was 60 mm.
