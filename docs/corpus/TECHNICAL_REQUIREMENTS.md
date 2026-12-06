# Parametric VR technical requirements

Version: 0.5. Updated: 2026-12-05. Status: **owner-confirmed product goals with draft technical details and phasing**.

See [implementation and validation status](IMPLEMENTATION_STATUS.md) for the integrated workbench and its tested scope, limitations and outstanding hardware/provider checks. Implementation details below were refreshed after integration; proposed requirements remain proposals. The owner authorized implementing the confirmed goals on 2026-12-04.

## Purpose and interpretation

Define the intended behavior of a mixed-reality design and engineering tool for Meta Quest 3, including direct spatial modeling, camera-based model acquisition, geometry-driven assemblies, rigid-body physics, stress/strain FEA, and fluid dynamics. This specification is part of the [project corpus](README.md); [project memory](PROJECT_MEMORY.md) records the conversation, provenance, current checkout, and decisions D01–D09.

**Owner-confirmed** identifies goals explicitly requested in this chat on 2026-12-04. **Baseline** identifies behavior supported by the README and/or current implementation, whose product approval remains open. **Proposed** identifies derived technical details and acceptance behavior that the owner has not specifically approved. “Implemented” means a code path was inspected; it does not mean a fresh test passed. Acceptance criteria define future validation, not completed tests. Confirmed goals do not imply a first-release deadline or approval of every proposed implementation detail.

The retrieved chat recommends native Quest first and an Athena backend, but contains no explicit owner acceptance of that recommendation. Historical screenshot contents and earlier design discussion were unavailable. This draft does not assign release dates or a commercial-readiness claim.

## Product scope and architecture

Primary workflow: describe or choose a part → create a model → directly push/pull and orient it → edit geometry/dimensions → regenerate → export. Camera acquisition adds: observe an object → identify it and search online model sources → import a suitable existing model, or guide a full 360-degree object capture and generate one when no suitable model is found. Engineering workflows assemble parts through geometry-driven mating and evaluate them using physics, stress/strain FEA, and fluid dynamics. The wing hinge is an example/template and testbed for those capabilities.

The owner requests an interaction experience similar to **ShapesXR and Gravity Sketch**, extended by the engineering/acquisition goals above. The [official-guide reference review](INTERACTION_REFERENCES.md) maps documented interaction patterns into proposed project behavior. Feature 21 specifies the shared spatial design foundation. Exact button bindings and the initial tool catalog remain to be chosen under D09.

Full robotic assemblies are an owner-confirmed application of the physics workspace: imported motor geometry must be separable into stationary and moving components, with rotary motors, servos, and linear actuators transmitting motion through physically connected gears, wheels, and crank/linkage mechanisms. Feature 22 specifies this goal, including static STL input.

| Component | Responsibility |
|---|---|
| Quest Unity client | Tracking, passthrough, rendering, controller input, microphone capture, local template generation, spatial UI, file selection, STL writing, backend requests |
| Desktop Unity mode | Mouse/keyboard development and typed-prompt testing using the same model and backend systems |
| Python FastAPI service on Athena | Deterministic and AI CAD generation, feature validation, parametric rebuilding, STEP/STL export, STEP tessellation, speech transcription orchestration |
| build123d/OpenCascade | Exact solid construction and manufacturing export; millimeter-based construction convention |
| External AI providers | Free-form CAD code generation, structured feature interpretation, and OpenAI speech transcription when configured |
| MuJoCo CLI | Contact-driven hinge simulation and engineering result files; currently outside the Unity/API workflow |
| Assembly and analysis services | Unity PhysX preview and mates; Python linear tetrahedral voxel FEA and laminar lattice-Boltzmann CFD jobs/fields. Broader coupling and validated fidelity remain open. |
| Object-acquisition pipeline | MRUK camera capture, OpenAI identification, Sketchfab candidate search/import and Meshy reconstruction adapter after indexed orbit capture. Live hardware/provider qualification remains open. |

Normal generation exchanges JSON containing parameter definitions and a base64 GLB. STEP import uploads raw file bytes and returns binary GLB. The native headset application does not require streaming Athena's Windows desktop; backend-backed operations still require Athena connectivity. External AI operations additionally require provider connectivity and configured credentials.

## Feature 01 Native platform and runtime modes

**Basis:** Baseline direction; native Quest priority awaits D01/D02. **Implementation:** runtime XR/desktop rig builders and Android build tooling exist; device execution is unverified. **Sources:** [XRRigBuilder](../../unity-app/Assets/Scripts/Core/XRRigBuilder.cs), [ProjectConfigurator](../../unity-app/Assets/Editor/ProjectConfigurator.cs), [README](../../README.md).

- **PLAT-01 — Baseline:** Provide a Unity application built as a native Android APK for Quest 3. Keep CAD generation on the backend in the initial architecture.
- **PLAT-02 — Baseline:** Use a tracked, floor-origin OVR rig with passthrough on the headset. Provide a desktop camera/input fallback when XR hardware is absent in the editor.
- **PLAT-03 — Baseline:** Maintain one main scene, `Assets/Scenes/Main.unity`, with runtime-created workspace objects. Provide editor commands to configure the project and build `Builds/ParametricVR.apk` with application ID `com.parametricvr.app`.
- **PLAT-04 — Baseline:** Preserve desktop and simulator testing as development paths. Physical-device testing remains necessary for Android build compatibility, passthrough, permissions, and real microphone/controller behavior.
- **PLAT-05 — Proposed:** Treat SteamVR and bare-hand input as separately scoped work until D01/D03 are resolved. Existing controller-anchor variables do not establish hand-tracking support.

**Acceptance:** Open the main scene without XR and demonstrate desktop navigation and typed generation. In an XR-capable session, verify the XR rig and controller tracking. Install and launch a native build on Quest 3, confirm passthrough and backend access, and record the exact build/environment. The historical report that Meta XR Simulator was installed is not an acceptance result.

## Feature 02 Spatial workspace and model interaction

**Basis:** Owner-confirmed direct spatial interaction plus baseline controls. **Implementation:** near/ray selection, free controller handling, object-relative dimension/face edits, workspace navigation, grouping, history and geometry-based mating are integrated. Arbitrary imported/freeform face editing remains unsupported. **Sources:** owner clarification, 2026-12-04; [AppBootstrap](../../unity-app/Assets/Scripts/Core/AppBootstrap.cs), [UI scripts](../../unity-app/Assets/Scripts/UI/), [Interaction scripts](../../unity-app/Assets/Scripts/Interaction/).

- **SPACE-01 — Baseline:** Present a work area in front of the user with creation/file actions, selected-model parameters, and a visible status line. Spawn models in front of the current view at a reachable height.
- **SPACE-02 — Baseline:** Let the right-controller trigger point at and select models, activate buttons, and drag parameter controls. Support the corresponding left-mouse operations on desktop.
- **SPACE-03 — Baseline:** Let grip input move and rotate a model with a controller. Let simultaneous grips on the same model change its uniform display scale. Desktop provides `G` dragging and `R` plus mouse rotation.
- **SPACE-04 — Baseline:** Track one selected model for parameter editing, deletion, and export while allowing multiple model objects in the workspace. Deletion clears the selected-model reference.
- **SPACE-05 — Proposed:** Establish display-scale versus manufacturing-scale semantics under D05. Until then, engineering dimensions are the explicit parameters; gestures must not be presented as an established CAD dimension-editing workflow.
- **SPACE-06 — Owner-confirmed:** Let users directly push/pull and position/reorient parts with Quest controllers. Simultaneous translation and rotation in three dimensions must support intuitive relative alignment, as in the owner's example of aligning a needle in a bean bag.
- **SPACE-07 — Owner-confirmed:** Do not require a preliminary global-axis selection, degree-of-freedom lock, or sequence of single-axis rotations for the core free-alignment workflow. Geometry-derived constraints govern motion once parts are engaged/mated, as specified in Feature 17.
- **SPACE-08 — Proposed:** Support object- or feature-relative reference frames, optional precision guides, and clear interaction feedback. Precision aids may be user-invoked or geometry-inferred without becoming a prerequisite for free manipulation. Keep object placement, geometry editing, and inspection magnification distinguishable.
- **SPACE-09 — Owner-confirmed:** Use ShapesXR and Gravity Sketch as references for the core spatial interaction experience, including the direct controller modeling and alignment goals above. Their detailed feature catalogs do not become confirmed scope automatically; Feature 21 records proposed concrete adaptations.

**Acceptance:** Create two models, switch selection, edit the intended model, move/rotate it, and delete it without exporting another model accidentally. Verify the same core actions using desktop controls and physical controllers. Exercise two-controller scaling and document whether parameter values and each export change; current transform scaling does not update CAD parameters.

**Direct-interaction acceptance:** Starting from arbitrary oblique orientations, align a pin/needle-like part relative to another part by translating and rotating the controller together, without first locking axes. Repeat after rotating both objects relative to the world frame. Push/pull a supported editable feature and verify the intended dimensional change. When an inferred mate is engaged, verify permitted motion remains natural and blocked motion reflects the geometry. Whole-object grabbing or dragging a parameter rail alone does not satisfy the full requirement.

## Feature 03 Offline local templates

**Basis:** Baseline. **Implementation:** six client mesh generators exist, including a sampled-involute spur gear; all have exact-solid backend adapters for STEP. **Sources:** [LocalTemplates](../../unity-app/Assets/Scripts/Parametric/LocalTemplates.cs), [ParametricModel](../../unity-app/Assets/Scripts/Parametric/ParametricModel.cs).

- **LOCAL-01 — Baseline:** Offer wine glass, cylinder, tube, box, and hex prism through the Unity menu without a server or API key. Integration also adds a parameterized spur gear for mechanism layout.
- **LOCAL-02 — Baseline:** Each generator exposes named, unit-bearing parameters with defaults and bounds, and rebuilds its mesh when those parameters change.
- **LOCAL-03 — Baseline:** Local template editing regenerates on the client, updates interaction geometry, and supports STL export.
- **LOCAL-04 — Baseline:** Explain the limitation when STEP export is requested for a local mesh. Materialize CAD creates a separate backend kernel model for exact STEP; it requires backend connectivity.

**Acceptance:** Disconnect the backend, create each local template, change a relevant dimension, verify visible geometry and selection/grabbing, and export STL. STEP requests show the backend-model limitation. Wine-glass parameters include height, base/stem/bowl/rim dimensions, and wall thickness; these are parameters rather than a scanning feature.

## Feature 04 Backend templates and free-form AI generation

**Basis:** Baseline. **Implementation:** template matching, provider clients, code execution, and repair loop exist. **Sources:** [main.py](../../backend/app/main.py), [templates.py](../../backend/app/templates.py), [llm.py](../../backend/app/llm.py).

- **GEN-01 — Baseline:** Accept a nonempty prompt of at most 2,000 characters through `POST /generate`. For ordinary prompts, match deterministic templates before attempting free-form AI generation.
- **GEN-02 — Baseline:** Provide backend templates for socket wrench, washer, hex bolt, and wine glass without an AI credential. Recognize supported inch expressions for the socket wrench drive-size override, including the `3/4 inch` example.
- **GEN-03 — Baseline:** For unmatched ordinary prompts, select Anthropic if its key is configured, otherwise OpenAI. Model identifiers are configurable environment defaults, not fixed product requirements. Grok support in the structured feature path does not establish Grok support in free-form generation.
- **GEN-04 — Baseline:** Generated Python defines `PARAMS` and `build(p)` returning CAD geometry. Execute and tessellate the result, return its parameter schema and GLB, and persist its model ID/source/values.
- **GEN-05 — Baseline:** Retry failed generated code with execution feedback for at most **three total attempts**. This is not three repairs after an initial attempt. Report a failure rather than fabricating successful geometry.
- **GEN-06 — Baseline:** If neither a template nor a configured free-form provider is available, return an actionable error identifying the supported template alternative or missing configuration.

**Acceptance:** Generate a socket wrench without keys, confirm a 0.75-inch drive parameter, regenerate at 0.5 inches, and export it. Exercise unmatched-prompt rejection without keys. With a configured provider, verify a non-template model and induced execution-failure repair/exhaustion. Mocked provider tests establish routing/contracts, not live model quality.

## Feature 05 Dimensioned CAD features and natural-language commands

**Basis:** Baseline. **Implementation:** validated feature schema, deterministic CAD adapter, and AI interpretation exist. **Sources:** [features.py](../../backend/app/features.py), [feature_assistant.py](../../backend/app/feature_assistant.py), [feature tests](../../backend/tests/test_features.py).

- **CAD-01 — Baseline:** Support exact structured creation through `POST /models/features`, independent of AI keys, and natural-language creation through prompts beginning with `CAD part`.
- **CAD-02 — Baseline:** A part comprises one box or cylinder base followed by at most 24 hole/boss features, using one unit, `mm` or `in`. Reject unknown fields and unsupported feature kinds.
- **CAD-03 — Baseline:** Center the base in XY with its bottom at Z=0. A hole cuts through the current solid parallel to Z. A cylindrical boss grows in +Z from its explicit bottom `z`; placing it on the base top requires `z = base height`.
- **CAD-04 — Baseline:** Preserve supplied dimensions and convert mixed-unit descriptions to one request unit using exactly 25.4 mm/in. Finite positive dimensions are bounded by the current schema to 0.001–10,000 in the declared unit; coordinate inputs are bounded to ±10,000. These broad parser bounds are not manufacturing tolerances.
- **CAD-05 — Baseline:** Each feature must leave one valid solid. A hole must remove material and a boss must add material. Reject detached/invalid/no-op results rather than storing a successful model.
- **CAD-06 — Baseline:** Select feature interpretation through `CAD_FEATURE_PROVIDER=openai|claude|grok`; if unset, use the first configured key in OpenAI, Claude, Grok order. Missing necessary dimensions or unsupported requests produce a short clarification/error.
- **CAD-07 — Baseline:** Commands create one new part. Editing a previously created part through conversation, creating assemblies, arbitrary sketches, fillets, patterns, and constraints are not capabilities of this feature schema.
- **CAD-08 — Proposed:** A later conversational workflow may retain selected-part context and clarification state, subject to D06. The current client displays errors rather than conducting a persistent clarification dialogue.

**Acceptance:** Create the plate and mating pin specified below, inspect exported STEP dimensions and volume, change dimensions through regeneration, and confirm other saved dimensions persist. Reject zero-size holes, holes outside the part, and disconnected bosses. Confirm all three supported interpreter providers receive the same feature schema. Ask for an underspecified hole and receive a clarification without creating a model.

| Reference part | Dimensioned definition |
|---|---|
| Plate | 1 × 1 × 0.125 inches, centered 0.255-inch through-hole |
| Pin part | 0.5-inch-diameter base, 0.125-inch base height; centered 0.25-inch boss extending 0.375 inches above the base |
| Fit example | Hole diameter 6.477 mm, pin diameter 6.35 mm; diametral difference 0.127 mm |

These are existing examples/test cases, not universal fit or manufacturing requirements.

## Feature 06 Parameter controls and regeneration

**Basis:** Baseline, with proposed consistency checks. **Implementation:** parameter panel, optional rails, direct grips/face edits and serialized remote regeneration exist; stale responses and stale exports are guarded. **Sources:** [ParameterDef](../../unity-app/Assets/Scripts/Parametric/ParameterDef.cs), [ParameterPanel](../../unity-app/Assets/Scripts/UI/ParameterPanel.cs), [DimensionHandles](../../unity-app/Assets/Scripts/UI/DimensionHandles.cs), [ParametricModel](../../unity-app/Assets/Scripts/Parametric/ParametricModel.cs).

- **PARAM-01 — Baseline:** Represent each editable parameter by stable `name`, display `label`, numeric `value`, `unit`, `min`, `max`, and optional `step`.
- **PARAM-02 — Baseline:** Expose sliders, +/- steppers, and floating dimension rails for the selected model. Clamp edits to UI bounds and snap applicable gestures to the effective step. Rails control named parameters; they are not currently face-level CAD dimensions.
- **PARAM-03 — Baseline:** Regenerate local meshes immediately. Debounce backend edits by the existing 0.4-second interval, send values to the model's regeneration route, and adopt the returned mesh.
- **PARAM-04 — Baseline:** On the server, merge partial updates with saved parameter values so unrelated dimensions survive successive edits. Persist the resulting values for later regeneration and export.
- **PARAM-05 — Proposed:** Keep sliders, labels, dimension rails, mesh, and saved export state consistent after an edit. Failed or overlapping requests must not silently leave a successful-looking stale result. Exact synchronization, request ordering, and recovery behavior need runtime verification and potentially implementation work.
- **PARAM-06 — Owner-confirmed:** Provide direct controller push/pull as a modeling interaction alongside sliders, steppers, and dimension rails. Users must be able to adjust spatial relationships without using fixed world axes as a mandatory interaction sequence.
- **PARAM-07 — Proposed:** Map an editable face/feature gesture to model geometry and corresponding parameter values in the applicable local reference frame, then rebuild the authoritative CAD representation and synchronize numerical controls/export. Define the supported feature set, gesture mapping, cancel/commit behavior, and handling of imported meshes before implementation. A pose change or render-only stretch must not be reported as a completed dimensional edit.

**Acceptance:** Edit the same dimension from each control and compare displayed values, geometry, and exported solid. Submit successive partial width and hole-size updates and verify both survive. Test rapid edits and a disconnected backend; confirm the application identifies incomplete regeneration. An existing implementation path alone does not establish PARAM-05 compliance.

## Feature 07 Units, coordinates, and dimensional fidelity

**Basis:** Baseline conventions; quantitative release tolerances await D08. **Sources:** [UnitsUtil](../../unity-app/Assets/Scripts/Core/UnitsUtil.cs), [runner.py](../../backend/app/runner.py), [import/export](../../unity-app/Assets/Scripts/IO/), [STEP import tests](../../backend/tests/test_step_import.py).

- **UNIT-01 — Baseline:** Use meters in Unity and millimeters for kernel construction. Convert inches using exactly 25.4 mm/in. The general parameter contract also permits `cm`, `m`, `deg`, and `count`; the constrained feature request accepts only `mm` or `in`.
- **UNIT-02 — Baseline:** Preview backend CAD through the exporter/importer's glTF coordinate/unit conversion. Write STL in millimeters with the implemented Unity Y-up to manufacturing Z-up and winding conversion. STL imports assume millimeters; OBJ imports assume meters; glTF/GLB follow their meter-scale convention.
- **UNIT-03 — Baseline:** Display explicit units. Render suitable inch values as fractions and other values as decimals without changing the stored numeric dimension.
- **UNIT-04 — Proposed:** Choose quantitative dimensional tolerances and a maximum supported model size/complexity before release. Verify exported solids and imported previews numerically; apparent size in a headset is insufficient evidence of accuracy.

**Acceptance:** A 1-inch CAD length exports as 25.4 mm. A 20 × 34 × 26 mm supplier solid produces preview extents equivalent to 0.020 × 0.034 × 0.026 m, allowing axis permutation from the conversion. Check orientation and winding using an asymmetric sample. Verify transform magnification semantics separately under D05.

## Feature 08 Voice input and prompt entry

**Basis:** Baseline. **Implementation:** capture, WAV encoding, transcription, local workspace/drive commands, spatial keyboard and prompt forwarding exist; real headset permission/device behavior and live transcription remain unverified. **Sources:** [VoiceInput](../../unity-app/Assets/Scripts/Voice/VoiceInput.cs), [MainMenuPanel](../../unity-app/Assets/Scripts/UI/MainMenuPanel.cs), [transcription route](../../backend/app/main.py).

- **VOICE-01 — Baseline:** Hold right-controller A in XR or `V` on desktop to record, then release to submit. Provide a typed prompt box in desktop mode.
- **VOICE-02 — Baseline:** Encode captured audio as 16-bit PCM WAV at the current 16 kHz sample rate. The recording allocation is capped at 30 seconds; long-hold behavior must be tested rather than assumed.
- **VOICE-03 — Baseline:** Send raw WAV to `/transcribe`, use OpenAI `whisper-1` with a backend-side OpenAI key, then pass returned text to the same `/generate` path used by typed prompts. Choosing Claude/Grok for CAD interpretation does not remove the OpenAI transcription dependency.
- **VOICE-04 — Baseline:** Display listening, transcription, generation, no-microphone, unintelligible/empty-recording, and failure states.
- **VOICE-05 — Proposed:** Define and verify Android microphone permission and denial recovery, including first launch. Do not mark this complete based solely on the project setup wizard or simulator installation.

**Acceptance:** On Quest, grant and deny microphone access in separate runs, record a dimensioned command, compare transcript and generated dimensions, and verify failures are visible. Repeat a short recording on desktop. Check missing transcription key, no audio, and a hold near/beyond 30 seconds. End-to-end device behavior remains unverified.

## Feature 09 Supplier and mesh import

**Basis:** Baseline. **Implementation:** file list, mesh readers, glTF loading, and backend STEP preview exist. **Sources:** [ImportManager](../../unity-app/Assets/Scripts/IO/ImportManager.cs), [step_import.py](../../backend/app/step_import.py).

- **IMPORT-01 — Baseline:** List files under `<persistentDataPath>/imports` and import `.step`, `.stp`, `.stl`, `.obj`, `.glb`, and `.gltf` through their supported readers.
- **IMPORT-02 — Baseline:** Support ASCII/binary STL and the implemented minimal OBJ vertex/face reader, including face triangulation. Apply the unit assumptions in Feature 07 rather than guessing file units.
- **IMPORT-03 — Baseline:** Upload STEP/STP to `/imports/step`, limit input to 20 MiB, require a STEP Part 21 header and displayable solid geometry, and return a tessellated binary glTF preview.
- **IMPORT-04 — Baseline:** Leave the original supplier file in the imports folder. Imported objects are selectable/manipulable reference geometry with no inferred parameter schema or editable CAD feature history.
- **IMPORT-05 — Baseline:** Show unsupported-format, corrupt-file, conversion, and loading errors. A supplier component preview does not automatically replace geometry in the hinge solver.

**Acceptance:** Import each supported format, verify scale and selection/grabbing, and reject malformed STEP and a file exceeding 20 MiB. Confirm supplier STEP still exists unchanged. Test the current 20 × 34 × 26 mm reference envelope as sample geometry; it is not proof of importing a vendor's actual actuator file or actuator dynamics.

## Feature 10 Manufacturing export

**Basis:** Baseline; scale/transform expectations await D05. **Implementation:** client STL and backend STEP/STL paths exist; local templates can be materialized as exact solids, while reference meshes cannot be relabeled as STEP CAD. **Sources:** [ExportManager](../../unity-app/Assets/Scripts/IO/ExportManager.cs), [export route](../../backend/app/main.py), [runner.py](../../backend/app/runner.py).

- **EXPORT-01 — Baseline:** Export the selected mesh as binary STL under `<persistentDataPath>/exports`, converting to millimeters and the implemented manufacturing-axis convention.
- **EXPORT-02 — Baseline:** Export backend-backed models as true kernel STEP through their stored model ID; the backend also provides STL export. Rebuild from saved source/parameter values for these exports.
- **EXPORT-03 — Baseline:** Reject STEP requests for objects without a backend CAD model ID and explain the limitation. Provide useful errors for no selection, missing geometry, failed server export, and file-write failure.
- **EXPORT-04 — Proposed:** Confirm placement, rotation, magnification, naming, and overwrite behavior as a product contract. Current exports use model-local geometry/stored CAD values and deterministic filenames; they do not constitute an assembly export or revisioned artifact history.

**Acceptance:** Open exported STL in an independent mesh/printing tool and STEP in a CAD reader. Verify dimensions numerically before and after parameter edits. Compare local-template, backend-model, and imported-reference behavior. Repeat an export with the same name and document the overwrite policy before release.

## Feature 11 Contact-driven wing-hinge simulation

**Basis:** Owner-confirmed example/template and testbed within the general assembly/physics goals in Features 17–19. **Implementation:** optional MuJoCo CLI, STEP geometry export, and two simulation tests exist. **Sources:** owner clarification, 2026-12-04; [hinge_sim.py](../../backend/app/hinge_sim.py), [simulation tests](../../backend/tests/test_hinge_sim.py), [README](../../README.md).

- **SIM-01 — Baseline:** Run independently as `python -m app.hinge_sim` with JSON `--config`, `--friction`, `--output`, optional `--step`, and optional `--view`. Support headless runs.
- **SIM-02 — Baseline:** Model a fixed pin and collars with a free hub/wing rigid body. Radial/axial constraints arise from contact and clearance, not an ideal hinge joint. Approximate the bore with convex sectors and drive rotation through a torque-limited position-controller proxy.
- **SIM-03 — Baseline:** Make geometry, densities, friction, prescribed loads, drive motion, and duration configurable with finite-value and fit validation. Use millimeters for geometry inputs and SI for simulation/results.
- **SIM-04 — Baseline:** Save `hinge.xml`, `motion.csv`, `contacts.csv`, and `summary.json`, including effective configuration, motion, applied loads/torque, simultaneous pin/fixture reactions, travel, and penetration relative to clearance. Optional STEP exports represent nominal CAD geometry.
- **SIM-05 — Baseline:** Express reaction forces/moments in world axes with moments about the pin center at world origin. Contact records are forces **on the fixture**; moving-body forces have the opposite sign. Preserve simultaneous load cases for downstream analysis.
- **SIM-06 — Baseline:** Treat friction sensitivity cases, densities, load settings, servo proxy, and rectangular wing mass proxy as assumptions. Distinguish rigid contact motion from stress/deformation/failure analysis, measured actuator behavior, and flight dynamics.
- **SIM-07 — Proposed:** Use the hinge fixture as a reusable integration/regression template for general geometry-driven assembly physics. Define a route from workspace geometry and interaction to simulation setup/results under Feature 17, without hard-coding the engine to this fixture. No such integration exists in the current client/service.

**Current example inputs, not confirmed design specifications:** pin diameter 6.35 mm, bore diameter 6.477 mm, hub diameter 14 mm, hub width 6 mm, axial clearance 0.2 mm, wing proxy 65 × 8 × 2 mm, densities 1,250 kg/m³, friction 0.2, radial load 0.6 N, tip axial load 0.015 N, half-stroke 30°, torque limit 0.004 N·m, frequency 0.8 Hz, duration 1.5 s. The current solver uses a 25 µs timestep and 64 bore sectors.

**Acceptance:** Verify the unloaded initial hub has one free joint, no equality constraints, and no contact. Under the existing frictionless test case, radial offset approaches half the diametral clearance within 0.007 mm, maximum penetration is below 0.01 mm, settled pin force matches radial load within 0.03 N, and axial pin force is negligible. These are existing test criteria for a short defined scenario, not general engineering accuracy guarantees. Before using reaction peaks for sizing, establish sensitivity to timestep/contact settings, measured input assumptions, and simultaneous load-case selection.

## Feature 12 Backend connectivity and configuration

**Basis:** Baseline; wider deployment/security scope is proposed. **Sources:** [BackendClient](../../unity-app/Assets/Scripts/Net/BackendClient.cs), [AppBootstrap](../../unity-app/Assets/Scripts/Core/AppBootstrap.cs), [run.ps1](../../backend/run.ps1), [environment example](../../backend/.env.example).

- **NET-01 — Baseline:** Start the development API on `0.0.0.0:8000`, configure the client with Athena's reachable LAN address, and support an app-data `server.txt` override. Do not assume the sample `192.168.1.100` address is correct.
- **NET-02 — Baseline:** Provide a Ping server action against `/health` with a visible reachable/unreachable result.
- **NET-03 — Baseline:** Keep provider keys on the backend through environment configuration. Support separate free-form and feature-provider selection as described in Features 04/05.
- **NET-04 — Baseline:** Bound client network waits. Current timeouts are health 5 s, generate 180 s, regeneration/export/STEP conversion 120 s, and transcription 60 s. These are existing defaults, not measured response-time promises.
- **NET-05 — Proposed:** Keep the current deployment scoped to the agreed LAN environment. Authentication, TLS, public hosting, multi-user isolation, service discovery, and remote access require explicit deployment requirements; they are not implemented product guarantees.

**Acceptance:** Connect from the actual Quest network using the configured LAN address and ping. Override the address through `server.txt`, test a stopped server, and verify offline local templates still work. Record backend/provider unavailability separately. `/health` currently reports free-form LLM availability and templates; it does not prove transcription or feature-provider readiness.

## Feature 13 Model storage and lifecycle

**Basis:** Baseline backend storage plus integrated workspace snapshots/history, assembly definitions, persisted numerical jobs and acquisition sessions. Expanded project browsing remains proposed. **Sources:** [store.py](../../backend/app/store.py), [model lifecycle](../../unity-app/Assets/Scripts/Parametric/ParametricModel.cs).

- **DATA-01 — Baseline:** Assign backend models an opaque model ID and save generated source plus name/parameter metadata under `backend/output/models/` so regeneration and export can survive server restart.
- **DATA-02 — Baseline:** Preserve saved values after partial regeneration updates. Reject unsafe/non-alphanumeric model IDs in storage lookup and return a missing-model response for unknown IDs.
- **DATA-03 — Baseline:** Keep generated output, caches, and `.env` outside version control through the repository ignore rules.
- **DATA-04 — Proposed:** Define workspace save/load, reopening model IDs in Unity, model browsing/deletion, version history, undo/redo, recovery, and retention separately under D06. Persisting backend source does not save the Unity workspace, object placements, imported file associations, or selection.
- **DATA-05 — Proposed:** Represent assembly instances and geometric constraints, analysis setups/results tied to geometry revisions, and acquisition provenance/coverage separately from the current flat model-source store. Preserve enough context to reopen an assembly or reproduce an analysis; current model IDs alone cannot supply this.

**Acceptance:** Create a backend model, retain its ID, restart the server, and regenerate/export it with preserved values. Verify malformed/unknown IDs fail. Confirm what survives a client restart; no persistent workspace workflow should be reported as complete without implementation and validation.

## Feature 14 Execution isolation and error behavior

**Basis:** Baseline subprocess guardrails; stronger isolation/recovery is proposed. **Sources:** [executor.py](../../backend/app/executor.py), [runner.py](../../backend/app/runner.py), [main.py](../../backend/app/main.py), [AppStatus](../../unity-app/Assets/Scripts/Core/AppStatus.cs).

- **EXEC-01 — Baseline:** Validate generated source with the AST allow-list validator (imports only from `build123d`, `math`, `__future__` and named `cad_ops_runtime` helpers; no dunder or private attributes, dynamic-execution or file builtins; 200,000-character cap) and execute CAD work in a separate process with credential-like environment variables removed, a 90-second timeout, temporary job files, and captured error output. *Implementation evidence, 2026-12-05: replaced the earlier banned-token check; see [Code review fixes](REVIEW_FIXES_2026-12-05.md).*
- **EXEC-02 — Baseline:** Surface generation, kernel validation, import, transcription, and connectivity failures without creating a success record for a rejected part. Keep working local-template operations available when the backend is unavailable.
- **EXEC-03 — Baseline:** Describe current protection accurately: AST allow-list validation, a scrubbed environment and process separation provide guardrails and crash isolation. It is not a verified OS/container security sandbox for hostile code.
- **EXEC-04 — Proposed:** Before untrusted/public/multi-user use, define filesystem/network/resource isolation, credential separation, payload limits beyond current STEP/prompt checks, and provider/execution timeout recovery. These are implementation gaps rather than fulfilled security requirements.
- **EXEC-05 — Proposed:** Preserve actionable complete error information for review. The current spatial status line truncates long messages; durable diagnostics and a full error-detail UI need a product decision.

**Acceptance:** Reject disallowed imports, attributes and builtins plus broken CAD code, exercise execution timeout, validate server survival, and inspect the client failure state. Review permissions/isolation independently before changing the deployment threat model. Verify current HTTP responses against the API contract; consistent handling of every timeout/provider exception is not established by source inspection.

## Feature 15 Build, performance, and validation

**Basis:** Baseline tooling with proposed release gates. **Sources:** [ProjectConfigurator](../../unity-app/Assets/Editor/ProjectConfigurator.cs), [tests](../../backend/tests/), [pyproject.toml](../../backend/pyproject.toml), [e2e_check.py](../../backend/e2e_check.py).

- **QA-01 — Baseline:** Maintain backend tests for API generation/regeneration/export, executor guardrails, dimensioned solid validity and dimensions, provider routing/clarification, STEP preview scale, and optional hinge dynamics.
- **QA-02 — Baseline:** Support reproducible setup through `uv.lock` and Unity's package manifest/lock. Python declares `>=3.11,<3.15`; the documented simulation setup uses Python 3.12 plus the simulation extra.
- **QA-03 — Baseline:** Retain editor Android configuration tooling for ARM64, IL2CPP, Vulkan, minimum Android API 32 (Meta setup-tool requirement; the tooling no longer lowers it to 29), required shaders, and the main scene. Keep `PlayModeReloadGuard` so script changes never reload the domain under a live XR Simulator session. Verify the effective settings and Meta setup fixes in the built artifact; the menu command is not proof they were applied.
- **QA-04 — Proposed:** Define a release acceptance matrix covering backend, desktop Play mode, XR Simulator, and physical Quest. Record build/version, inputs, actual results, skipped checks, and limitations.
- **QA-05 — Proposed:** Agree frame-rate, latency, mesh-size, memory, and dimension-accuracy budgets under D08. The runtime currently requests 72 fps; no measured sustained-performance guarantee or owner-approved complexity limit is available.
- **QA-06 — Proposed:** Add acceptance coverage for oblique controller alignment and push/pull, inferred geometric mates, general assembly physics, FEA/CFD reference problems, existing-model search/import, and search-failure-to-360-reconstruction. Define numerical tolerances and performance budgets for each; preserve the distinction between interactive approximations and completed engineering solves.
- **QA-07 — Proposed:** Evaluate the shared spatial workflow against the integrated scenario in [Interaction references](INTERACTION_REFERENCES.md), including users familiar with ShapesXR or Gravity Sketch. Measure selection mistakes, accidental mode changes, edit recovery, reachability, and the ability to retain precision during free manipulation; set quantitative targets after an observed baseline study.

**Acceptance:** Run applicable backend tests in a prepared environment and record simulation skips explicitly. Test desktop controls, then XR controls, then a native Quest build including passthrough, microphone permissions, imports, regeneration, and exports. Check shader/material availability on device. Align `e2e_check.py`'s hard-coded port 8123 with the test server; `run.ps1` normally uses 8000. No runtime tests or builds were run to author this document.

## Feature 16 Other roadmap capabilities

**Basis:** README roadmap and code comments; detailed scope and priority are unconfirmed under D07. Camera acquisition and general physics/analysis have been promoted to owner-confirmed goals in Features 17–20. This table records the remaining roadmap and cross-references the promoted items; it does not defer them by default.

| ID | Capability | Requirement to elaborate before implementation |
|---|---|---|
| FUT-01 | BLE calipers | Select device/protocol, connect/reconnect, calibrate, expose units, bind a reading to a named model parameter, and verify measurement accuracy. |
| FUT-02 | Controller-tip measuring | Define points/reference frames, calibration, uncertainty, and parameter binding. |
| FUT-03 | Camera acquisition | Superseded by the owner-confirmed search-before-generation and guided 360-degree workflow in Feature 20. Delivery phase remains open. |
| FUT-04 | Sculpting | Define supported freeform edits and their relationship to CAD solids/parameters. Physics, FEA, and CFD are separately specified in Features 17–19. |
| FUT-05 | Slicer handoff | Choose PrusaSlicer/OrcaSlicer workflow, target printer/profile, export location, desktop-side invocation, and success/failure reporting. Current STL export is the existing handoff boundary. |
| FUT-06 | Anchored AR assembly | Define component relationships, spatial anchors, persistence/relocalization, placement accuracy, and device support. |
| FUT-07 | PC VR / SteamVR | Confirm demand, runtime/input support, distribution, and regression matrix after the Quest-first decision. |

**Acceptance:** Elaborate the remaining unconfirmed roadmap before scheduling. Use Features 17–20 for the confirmed assembly, analysis, and acquisition goals; those goals are not yet implemented.

## Feature 17 Geometry-driven mating and assembly physics

**Basis:** Owner-confirmed product goal, 2026-12-04; technical elaborations are proposed. **Implementation:** the hinge CLI remains a testbed; interactive Unity PhysX assemblies now include geometry-assisted mates, merged voxel collision shapes, gravity and force-based handling. See implementation status for fidelity limits. **Relationship:** Feature 02 governs free manipulation before engagement; this feature governs relationships and motion between engaged parts.

- **MATE-01 — Owner-confirmed:** Let users bring parts together with Quest controllers and mate them through intuitive spatial interaction. Infer applicable constraints from the interacting geometry, rather than requiring users to construct the relationship through manual global-axis locks.
- **MATE-02 — Owner-confirmed:** Provide a physics engine behind general assemblies so geometry and constraints determine permitted movement and response to interaction. The wing hinge is a reusable example/template for testing the system, not a restriction on supported assembly design.
- **MATE-03 — Proposed:** Identify mating/contact candidates from selected or nearby surfaces/features, such as a pin and bore or opposing faces. Show the candidate relationship and remaining degrees of freedom, and allow users to accept, reject, or disengage it when inference is ambiguous. Specify supported mate types and tolerances before implementation.
- **MATE-04 — Proposed:** Derive reference frames from part/feature geometry in the assembly's current pose. A pin/bore example should permit insertion and relative rotation along/about the inferred shared axis where clearance allows; the user should not need to align either part with world X/Y/Z first.
- **MATE-05 — Proposed:** Distinguish explicit assembly mates from physical collision/contact. Mates encode intended relationships; contact, clearance, friction, and material/mass assumptions govern physical response. Do not silently replace a clearance-sensitive test with an ideal joint or fuse parts merely because they touch.
- **MATE-06 — Proposed:** Support per-part pose, mass/inertia or density, collision geometry, fixed/movable state, and applied loads/actuation as appropriate to the selected physics mode. Define how user-held parts interact with simulated bodies and how simulation starts, pauses, resets, and returns to editing.
- **MATE-07 — Proposed:** Preserve assembly relationships against geometry revisions where possible and flag invalidated references when dimensions change. Define imported-mesh versus CAD-surface eligibility and approximation quality explicitly; do not assume every preview contains analytical mating features.
- **MATE-08 — Proposed:** Use both the existing hinge and an independently created assembly to validate the integration, including assemblies rotated obliquely to world axes. Do not select a single solver for all physics, FEA, and CFD merely because MuJoCo is already present.

**Acceptance:** Freely orient a pin and bored component, engage them without preselecting a world axis, and verify permitted insertion/rotation and geometry-driven limits. Repeat in a different overall assembly orientation. Test a planar mating case, an ambiguous candidate, disengagement, and a dimensional edit that invalidates a mate. In a contact/clearance scenario, confirm the solver uses the intended clearances and exposes the remaining motion. Run the hinge template and a second assembly built through the general workflow. Numerical tolerances, supported mate catalog, and interactive solver performance remain to be specified.

## Feature 18 Finite element stress and strain analysis

**Basis:** Owner-confirmed requirement for FEA of stress and strain, 2026-12-04; owner request 2026-12-06 to sanity-check FEA and physics results against real benchmarks. **Implementation:** an incompatible-mode hexahedral voxel solver (replaced locking tetrahedra on 2026-12-06), an automatic grid, named materials with a safety factor, persisted jobs, and the Unity input/field/probe/export UI. **Evidence:** [engineering benchmarks](ENGINEERING_BENCHMARKS.md). Cantilever, axial-bar, plate-hole, crank-pin and drone-arm reference problems are automated, and grid convergence is shown. The tolerances used are assistant proposals pending owner approval (FEA-07). Nonlinear/contact and coupled assembly FEA are outside the implemented regime.

- **FEA-01 — Owner-confirmed:** Support finite element analysis of designed parts/assemblies for stress and strain as part of the engineering workflow.
- **FEA-02 — Proposed:** Create an analysis setup from a specific geometry/assembly revision with explicit material properties, supports, loads, units, and part/contact assumptions. Let users assign loads and supports through spatially selected geometry; detail the first supported analysis class before implementation.
- **FEA-03 — Proposed:** Generate a suitable analysis mesh with controllable quality/refinement and expose meshing/solver failure. Define whether initial scope is linear static, nonlinear/contact, transient, or another class; the owner's goal does not by itself select any of these.
- **FEA-04 — Proposed:** Present stress and strain fields on the corresponding model with units, a readable legend, selection/probing, and the applicable configuration/load case. Include displacement visualization where supported and label any exaggerated deformation scale.
- **FEA-05 — Proposed:** Preserve setup, solver/version information, geometry revision, convergence indicators, mesh settings, and results. Mark results stale when geometry/materials/loads change and distinguish an interactive preview from a completed solve.
- **FEA-06 — Proposed:** Transfer a simultaneous load case from assembly physics when requested, preserving coordinate frames, force/moment application locations, units, and support assumptions. Peak values from unrelated times must not be silently combined into one physical load case.
- **FEA-07 — Proposed:** Select numerical accuracy and mesh-convergence acceptance criteria using reference problems before relying on the integration. Select failure criteria and strength inputs separately if later scope includes factor-of-safety or failure predictions; stress/strain support alone does not define those capabilities.

**Acceptance:** Analyze a documented simple reference problem, such as a cantilever with known dimensions/material/load, compare displacement and stress/strain with an analytical or trusted reference, and demonstrate mesh refinement toward an agreed tolerance. Verify load/support selection, unit conversion, visualization, failed-solve reporting, and stale-result detection after an edit. Repeat with a defined assembly load case once assembly/contact analysis is supported. No particular solver, analysis regime, or numerical tolerance has been approved yet.

## Feature 19 Fluid dynamics

**Basis:** Owner-confirmed fluid-dynamics goal, 2026-12-04. **Implementation:** D3Q19 BGK laminar external voxel flow with half-way bounce-back, a velocity inlet, a sponge-damped pressure outlet, and momentum-exchange drag with a blockage warning (2026-12-06). Persisted analysis jobs and Unity vector/field controls are integrated. **Evidence:** [engineering benchmarks](ENGINEERING_BENCHMARKS.md). Mass conservation and inflow pass; sphere drag reads high from confinement (flagged to the user). Turbulence and moving-boundary coupling are not implemented.

- **CFD-01 — Owner-confirmed:** Provide fluid-dynamics analysis for user-designed geometry as part of the engineering environment.
- **CFD-02 — Proposed:** Define a fluid domain around or within the selected geometry and specify fluid properties, boundary/initial conditions, units, and the relationship to the assembly's reference frame. Support spatial selection and visible inspection of boundaries.
- **CFD-03 — Proposed:** Choose the initial supported regime and scope before implementation: internal/external flow, incompressible/compressible behavior, laminar/turbulent modeling, and steady/transient analysis are separate decisions. The product goal does not establish that all regimes are required at first delivery.
- **CFD-04 — Proposed:** Generate and inspect an appropriate fluid mesh/domain, run the selected solver with visible progress/failure/convergence information, and keep the result associated with its geometry and analysis configuration.
- **CFD-05 — Proposed:** Visualize appropriate flow results, including velocity and pressure, with units, legends, and spatial probes/slices or streamlines as supported. Derived forces, moments, pressure losses, and other metrics must identify their integration surfaces and reference frames.
- **CFD-06 — Proposed:** Validate reference cases with agreed convergence/conservation criteria and mesh sensitivity. Mark results stale after geometry or boundary-condition edits. If FEA coupling or moving-body fluid interaction is later required, specify transfer/coupling semantics separately; no coupled multiphysics implementation is implied by having individual solvers.

**Acceptance:** Run an appropriate documented reference problem for the chosen initial regime, such as laminar pipe flow, compare velocity/pressure-loss behavior to a known reference, and show convergence/mesh sensitivity within an agreed tolerance. Verify boundary assignment, unit consistency, geometry revision tracking, and error/result visualization. Choose a corresponding external-flow case if external aerodynamics is selected. Solver and regime selection remain open.

## Feature 20 Camera acquisition and existing-model discovery

**Basis:** Owner-confirmed workflow, 2026-12-04. **Implementation:** MRUK Quest-camera and desktop-webcam paths, user-indexed orbit capture, OpenAI image identification, Sketchfab search/import and a Meshy reconstruction adapter are integrated. Mocked provider/state tests pass. Physical camera and live authenticated providers remain unverified; orbit slots do not prove physical 360-degree coverage.

- **ACQUIRE-01 — Owner-confirmed:** Let users look at a real object through the Quest's built-in camera and initiate acquisition of a corresponding 3D model, in addition to voice/text design.
- **ACQUIRE-02 — Owner-confirmed:** Use the image to identify/search for the object and search online for existing 3D models before attempting to generate a new one. Import a suitable existing model when found.
- **ACQUIRE-03 — Proposed:** Present candidate previews and relevant source/format/scale information so users can inspect the match and choose it. Track source, attribution/use information when supplied, and original model identity. Distinguish the same object/model variant from a merely visually similar item; the matching policy and search integrations remain to be designed.
- **ACQUIRE-04 — Owner-confirmed:** If no suitable existing model is found, fall back to generating a model from camera observations. Guide the user to rotate the real object through a full 360-degree view so the capture covers its sides rather than reconstructing from a single front image.
- **ACQUIRE-05 — Proposed:** Track object-relative multi-view coverage while the user rotates the object; separate object movement from headset/camera movement. Show captured/missing views and request extra elevations or views of occluded surfaces as needed. A single 360-degree horizontal orbit must not be reported as proof that top, bottom, or hidden surfaces were observed.
- **ACQUIRE-06 — Proposed:** Distinguish search completed with no suitable result, candidate rejection, source/network failure, and unsupported import. Make fallback/retry status visible. Do not report that no model exists merely because a search service failed; scope absence to the sources and search actually performed.
- **ACQUIRE-07 — Proposed:** Preserve camera calibration/pose or equivalent reconstruction inputs needed by the chosen approach, coverage metadata, reconstruction quality, and source imagery/provenance as appropriate to the acquisition design. Let users review uncertain/incomplete regions and add views before accepting a generated result.
- **ACQUIRE-08 — Proposed:** Establish physical scale through a supported calibrated or known-dimension method, label uncertain scale, and validate orientation/units before import. Do not infer engineering-grade dimensions solely from visual resemblance or a plausible generated shape.
- **ACQUIRE-09 — Proposed:** Distinguish imported/generated mesh references from editable CAD solids. Define whether acquisition first delivers a reference mesh or also reconstructs a parametric model; support explicit later conversion rather than claiming every discovered or generated model has editable dimensions.
- **ACQUIRE-10 — Proposed:** Handle camera permission/access failure, tracking loss, insufficient coverage, poor reconstruction, and unsupported model formats with actionable recovery. Evaluate object classes and conditions such as reflective, transparent, low-texture, or moving/deforming objects when specifying supported capture conditions.

**Acceptance:** For an object with a suitable available model, demonstrate image-driven search, candidate review, retrieval/import, source tracking, and scale/orientation checks without reconstruction. For an object with no suitable result in the configured sources, demonstrate the search-first sequence, guided rotation through 360 degrees, missing-view feedback, reconstruction, and model review/import. Reject a wrong variant and permit another candidate or reconstruction. Test a failed search service separately from a valid no-match result. Detect incomplete capture, request missing views, and label uncertain dimensions. Provider/source coverage, supported object classes, reconstruction quality, dimensional tolerances, and retention policy remain to be specified.

## Feature 21 Spatial creation and interaction foundation

**Basis:** Owner-confirmed direction to work similarly to ShapesXR and Gravity Sketch, 2026-12-04. The detailed adaptations below are proposed. **Evidence:** [official-guide reference review](INTERACTION_REFERENCES.md), including near/ray grabbing, procedural creation, geometry-element editing, optional snaps, workspace navigation, and distinct view/model scaling. **Implementation:** near/ray targeting, primitives, supported direct face/dimension edits, magnification/1:1, multi-selection/groups, duplication, undo/cancel, contextual palettes and keyboard are integrated. This implements a bounded first tool set; headset familiarity/comfort and arbitrary topology editing remain open.

- **UX-01 — Owner-confirmed:** Deliver a spatial creation/editing experience similar to ShapesXR and Gravity Sketch, incorporating the previously confirmed exact CAD, voice, camera acquisition, assembly physics, FEA, and CFD goals in a coherent workspace.
- **UX-02 — Proposed:** Support nearby direct selection/grasping and distant ray selection/manipulation. Highlight the target and active mode before an action. Provide precision/reach adjustment for small, thin, occluded, or densely arranged geometry and define ambiguity resolution.
- **UX-03 — Proposed:** Let users pull a primitive/preset from a spatial palette or size it through controller movement, then refine exact parameters. Voice and imported/acquired models enter the same placement/selection workflow. Select the initial supported creation tools explicitly.
- **UX-04 — Proposed:** Provide a clear transition between whole-object handling and editing supported points, edges, faces, or parameterized features. Move selected elements through controller gestures, including push/pull, while previewing the resulting change. Define which model representations support each edit and show unsupported operations clearly.
- **UX-05 — Proposed:** Evaluate spatial curves/strokes and surface or volume creation as an initial-tool-catalog option under D09. Define curve-to-solid, surfacing, and parametric conversion behavior before committing to those tools; the reference direction alone does not establish a complete freeform/NURBS/SubD tool set.
- **UX-06 — Proposed:** Support efficient repeated work through multi-selection, duplication, grouping/ungrouping, and visibility/interaction locking where needed. Distinguish organizational groups, assembly instances, and mechanically constrained parts so grouping does not silently create a rigid physical joint.
- **UX-07 — Proposed:** Offer optional object-relative and point/surface alignment aids, with visible snap candidates and a way to decline/disengage them. Keep precision aids compatible with free 3D manipulation. A placement snap is separate from a persistent mate or physical contact under Feature 17.
- **UX-08 — Proposed:** Let users translate/rotate their workspace and use two-controller inspection magnification, with a visible scale state and return to physical 1:1. Navigation and view-scale changes preserve engineering dimensions, mate clearances, loads, and solver inputs. Explicit dimensional edits follow PARAM-07; their gesture mapping remains a D05/D09 decision.
- **UX-09 — Proposed:** Provide accessible contextual/controller-adjacent tool controls, visible mode feedback, and consistent hand roles, including a handedness design. Resolve collisions between model grabbing, workspace grabbing, tool switching, and the current A-button push-to-talk binding before finalizing controls.
- **UX-10 — Proposed:** Provide grab cancellation and undo/redo for the supported creation, pose, and geometry-edit operations. Define scope/history rules for grouped parts and assembly edits; restoring geometry must update mate validity and analysis-result freshness. Backend model persistence alone does not supply an edit history.
- **UX-11 — Proposed:** Preserve precision through the spatial workflow: provisional visual feedback identifies pending kernel work, committed geometry/parameters agree with manufacturing exports, and acquired mesh versus editable solid versus analysis output remains identifiable. Inspection magnification must not turn an unscaled scan into dimensionally verified CAD.
- **UX-12 — Proposed:** Supply a short onboarding sequence for selection, grabbing, edit mode, push/pull, precision aids, workspace navigation, undo/cancel, and 1:1 scale. Validate comfortable reach and seated/standing workflows on physical Quest hardware; detailed bindings and comfort settings remain to be designed.
- **UX-13 — Owner-confirmed:** Use Tony Stark's holographic workshop as the experience reference: immersive spatial engineering, responsive direct manipulation, voice assistance, coherent holographic feedback, and robotic mechanisms powered by the physics system. Visual effects must communicate selection, constraints, motion and computation state while retaining readable dimensions and physically meaningful results.

**Acceptance:** Complete the [integrated reference scenario](INTERACTION_REFERENCES.md) using supported primitives and feature edits: create and size, directly edit while oblique to world axes, acquire/create another part, align and mate, inspect at an enlarged view scale, return to 1:1, and evaluate a configured analysis. Demonstrate undo/cancel and visible mode transitions. Verify view-scale changes do not alter exported dimensions or physics/analysis inputs. Test both near and far selection, dense assemblies, and representative handedness/reach conditions. Record which creation/edit tools are implemented and evaluate familiarity and errors with reference-product users. Numerical performance and usability thresholds remain open.

## Feature 22 Full robotic assemblies and intelligent actuation

**Basis:** Owner-confirmed goal in this chat: virtually test complete robotic assemblies; import a CAD motor, including a static STL found online; intelligently decouple its rotor; spin it through the physics engine to power gears, wheels, and crank arms; incorporate servo motors and actuators. **Implementation:** connected-component/axis proposals with review, explicit plane cuts/proxies, articulated bodies, finite-effort drives, ideal gear ratios and crank attachments are integrated. Geometry-derived suggestions and assumed motor ratings are explicit. See implementation status for numerical evidence and outstanding robot/headset qualification.

- **ROBOT-01 — Owner-confirmed:** Enable virtual testing of complete robotic assemblies, combining imported/designed structures, moving components, motors, servos, actuators, and mechanical transmissions in one physics scene.
- **ROBOT-02 — Owner-confirmed:** Accept motor geometry from CAD or a static STL obtained online and intelligently identify/decouple the rotor or output shaft from the stationary housing so it can rotate independently in the simulation.
- **ROBOT-03 — Owner-confirmed:** Apply motor motion through the physics engine so the shaft can transmit motion and load to gears, wheels, and crank arms/linkages. Mechanical components must respond through the modeled connections/contact and drive forces/torques.
- **ROBOT-04 — Owner-confirmed:** Support servo motors and actuators as assembly components, including their driven motion and interactions with the rest of the mechanism.
- **ROBOT-05 — Proposed:** Preserve component boundaries and hierarchy when an import supplies them. For a flattened STL, analyze connected mesh regions and plausible shaft/rotor/housing geometry, propose segmentation and an axis, and show confidence and a reviewable preview. A static mesh contains no guaranteed kinematic or electrical metadata.
- **ROBOT-06 — Proposed:** Provide user-assisted selection, splitting, axis placement, and component-role correction for fused, overlapping, incomplete, or ambiguous geometry. If the input does not resolve internal moving parts, identify the missing information and let users add/provide a moving-part proxy rather than claiming that hidden rotor geometry was recovered.
- **ROBOT-07 — Proposed:** Represent stationary housing and moving components as separate physical bodies with appropriate mass/inertia, collision shapes, reference frames, and revolute/prismatic joints. Attaching a housing to a frame must leave its output motion available. Keep visual geometry and any simplified collision/dynamics proxy traceable.
- **ROBOT-08 — Proposed:** Rotary drives expose a configurable torque or speed command, torque/speed limits and direction. Servos expose position targets, travel limits, finite control effort and response. Linear actuators expose displacement/velocity targets, stroke limits and finite force. Parameter sources and assumptions must be visible; selecting a catalog motor does not establish a validated drive model.
- **ROBOT-09 — Proposed:** Support gear/shaft transmission relationships with geometry-derived candidate axes, ratios, engagement and direction where inferable, plus a correction path. Model wheels through traction/contact with their environment and crank mechanisms through their pivots/linkages. Distinguish ideal ratio constraints from resolved tooth contact and disclose which model is active.
- **ROBOT-10 — Proposed:** Transmit reaction forces/torques back through mounts and connected components. A blocked output should produce a finite-effort stall/constraint response, not unlimited motion or transform animation through the obstacle. Define backlash, friction, compliance and contact fidelity when those effects are supported.
- **ROBOT-11 — Proposed:** Provide controllable test inputs for multiple drives, simulation start/pause/reset, and inspection/logging of joint position/speed, commanded/applied effort, load/reaction and limit/stall states. Select the initial control interface and whether scripted/controller-in-the-loop tests are included before delivery.
- **ROBOT-12 — Proposed:** Preserve component decomposition, drive settings, joint/transmission definitions, and source-model provenance in workspace save/load. Flag invalidated bodies/joints/analysis results after geometry or assembly edits. Provide simultaneous load-case handoff to FEA where supported.
- **ROBOT-13 — Proposed:** Select simulation fidelity and scale limits explicitly for complete robots: articulation counts, collision/contact resolution, time step, control update rates, mass/inertia identification, and performance budgets. Multibody behavior, FEA and CFD remain distinct solver responsibilities even when combined in one workspace.

**Acceptance:** Import a representative static motor STL; infer and review the housing/rotor/shaft decomposition and axis, correct it if needed, anchor the housing, and command shaft rotation with a finite torque/speed limit. Drive a meshed gear pair, a traction wheel against a ground surface, and a crank/linkage through physics. Block an output and verify stall/reaction behavior instead of geometry passing through. Add a position-controlled servo and a stroke-limited actuator to the assembly, exercise targets/limits/load response, and record motion/effort. Save/reopen the robot without losing component roles or drive/transmission settings. Include an ambiguous/fused STL case that requires explicit correction or a proxy; successful automatic inference from one input does not guarantee arbitrary STL recovery. Numerical accuracy, solver fidelity and robot-scale performance budgets remain to be established.

## Feature 23 Controller palettes and robotics hardware library

**Basis:** Owner-confirmed on 2026-12-05. The first personal test should approach the complete intended experience. Use Tilt Brush/Open Brush and ShapeLab as additional interaction references, alongside ShapesXR and Gravity Sketch.

- **PLAY-01 — Owner-confirmed:** Make tool switching quick through controller controls, with palettes that can stay attached to controllers and coherent, intuitive menu flow. Evaluate reachability, readable targets, mode feedback and recovery in the simulator and on Quest.
- **PLAY-02 — Owner-confirmed:** Provide a library of ready-to-order robotics hardware with importable CAD/STL models and supplier links: motors, microcontrollers/single-board computers such as Raspberry Pi and Arduino, cameras and sensors. Preserve product variant, units, source and model fidelity; no automatic purchasing is requested.
- **PLAY-03 — Owner-confirmed:** Make it straightforward to design attractive, printable mounts, brackets, adapters and other connecting parts around that hardware, then assemble functional robots quickly. Preserve real dimensions, clearances, editable CAD and manufacturing export.
- **PLAY-04 — Proposed implementation:** Use an offhand palette with categories and context actions, a thumbstick quick-tool menu, a searchable categorized hardware catalog and a mounting-part builder using selected hardware dimensions/hole patterns. Label simplified geometry and unverified fit explicitly. A supplier link does not prove current stock, pricing or exact fit.
- **PLAY-05 — Owner-confirmed:** Meshy generation has a fixed fabrication location off to the side, preferably presented as a virtual 3D printer. Show a loading/progress bar while waiting; signal completion with a green light and a chime, with the produced part available there. Distinguish provider progress from animation, preserve capture/job recovery, and show failures clearly.

**Acceptance:** Select tools from the controller without searching a distant wall of buttons; pin/unpin and recover palettes; insert catalog hardware, follow its source/supplier link, create a dimensioned mounting part, export it and build a mechanism using the imported geometry. Verify the existing voice, direct manipulation and undo bindings remain usable. Record confirmed hardware geometry separately from approximations; do not claim sculpting parity with the reference products from menu changes alone.

## Target integration contracts

These describe target data boundaries. Implemented routes, field units and persistence are documented in [implementation status](IMPLEMENTATION_STATUS.md); broader fidelity/coupling contracts remain proposed. The original API contract follows below.

| Boundary | Information to preserve |
|---|---|
| Direct edit to CAD | Model/geometry revision, selected feature or geometric reference, local/world transform, intended edit and unit-bearing values, commit/cancel state, resulting geometry/parameters |
| Assembly to physics | Part instances and revisions, transforms, collision/analytical geometry, mates/contact definitions, materials or mass/inertia, supports/actuation/loads, simulation settings and state |
| Robotic asset to articulated assembly | Source geometry/hierarchy, proposed component regions and confidence, housing/rotor/shaft roles, axis/joint frames, user corrections/proxies, drive/limit parameters, transmission graph, control inputs and effort/motion telemetry |
| Geometry/assembly to FEA or CFD | Immutable input revision, domain/mesh, material/fluid properties, units/reference frames, boundary and initial conditions, solver configuration, job state, diagnostics, result field definitions and provenance |
| Camera to search/reconstruction | Observation/image identity, object hypothesis, search queries/results/source scope, match choice or fallback reason, object-relative capture/coverage data, scale/calibration evidence, acquired geometry and confidence/provenance |

Acquisition/analysis run through coroutine HTTP calls and backend jobs. Unity owns rigid-body preview; Python owns CAD and numerical analysis/acquisition. Cancellation, automatic cross-solver load handoff and quantitative latency/frame budgets remain open.

## Feature 24 On-part dimensions and advanced CAD operations

**Status: Owner-confirmed goals, 2026-12-05.** These extend direct spatial modeling; they are requirements, not claims of completed implementation.

- **DIM-01 — Owner-confirmed:** After creating/selecting an editable part, show annotated dimensions directly on/around its geometry, with measurement/witness lines and pullable handles for each supported dimension. A box's width, depth/length and height must be directly understandable in its own coordinate frame. A separate width/height/length panel must not be the primary editing experience.
- **DIM-02 — Owner-confirmed:** Tap a dimension value to enter its exact value using a VR numpad. Support decimal values, explicit units and validation; apply to the same parameter used by controller pulling, then update the geometry and annotation together. Keep advanced parameter controls optional for dimensions/features not represented spatially.
- **DIM-03 — Owner-confirmed:** Set a named or focused dimension verbally, including unit conversion, through the same edit path. Resolve ambiguity explicitly and report unsupported/range/locked/simulation errors. Voice must not accidentally generate a new model when the user is editing a selected dimension.
- **DIM-04 — Owner-confirmed, 2026-12-05:** Adjust dimensions using controller thumbsticks as well as spatial pulls, voice and exact numpad entry. Provide visible dimension focus, discoverable selection/cycling, fine/coarse adjustments, and bindings that do not conflict with quick tools, grabbing or workspace navigation.
- **DIM-05 — Owner-confirmed, 2026-12-05:** Switch between inches/imperial and metric unit systems. Update spatial dimension annotations and numeric-entry defaults consistently, preserve the same physical geometry/export dimensions, convert explicit spoken/input units, and persist the unit-system preference. Display units must not be confused with workspace view magnification or rescaling a part.
- **CAD-ADV-01 — Owner-confirmed:** Mirror designs across selectable planes. Offer optional locked/linked symmetry so later source edits continue to regenerate the mirrored design. Preserve this relationship in history and workspace save/load; allow disabling the symmetry relationship.
- **CAD-ADV-02 — Owner-confirmed:** Provide bevel/chamfer and edge-rounding/fillet tools, spiral/helical creation, tapering and threading. These operations must be discoverable in the tool/menu flow and usable by AI. Preserve editable parameters and exact CAD/export when operating on solids. Surface/edge scope, operation failures, geometric limits and approximation/thread-standard limits must be clear; do not imply that an arbitrary reference mesh has recovered CAD history.
- **CAD-ADV-03 — Proposed acceptance detail:** Start with selectable local XY/XZ/YZ mirror planes and plane offset, optional source-plus-reflection symmetry, selectable edge classes for chamfer/fillet, a configurable helix/spiral generator, taper angle and printable thread diameter/pitch/length. Expand to arbitrary picked planes/edges as their interaction is implemented. Owner wording "etc." establishes a broader CAD-tool ambition, not a fixed exhaustive operation list or a certified thread standard.

**Acceptance:** Create a box; see three spatial dimensions immediately; pull one in an oblique frame; tap another and enter a value with the headset numpad; verbally set the third in another unit; check actual geometry/export dimensions and undo. Mirror an asymmetric design with linked symmetry; change a source dimension and verify both sides update symmetrically. Exercise valid and invalid bevel, round, helix/spiral, taper and thread requests, then reopen/export the resulting design.

## Feature 25 Built-in AI and MCP control

**Status: Owner-confirmed goal, 2026-12-05.** "Everything in here needs to work with AI" and an MCP interface must be built into the product.

- **AI-MCP-01 — Owner-confirmed:** Ship an application/backend MCP interface so external AI clients can discover capabilities and inspect/control the product's supported workflows, rather than depending solely on Meta XR Operator as a development tool.
- **AI-MCP-02 — Owner-confirmed:** Cover creation/import, on-part dimensions and advanced CAD tools, symmetry, robotics hardware/mounts, assembly/mating/drives, physics testing, analysis, workspace history/save/load, acquisition/search/reconstruction and fabrication status as their corresponding product features become available. AI and human controls share authoritative model/parameter state.
- **AI-MCP-03 — Proposed technical acceptance:** Provide typed tool schemas, stable scene/model identifiers, revision/pending-state inspection and explicit operation results/errors. Queued runtime actions must be acknowledged by the running Unity application before reporting success. Long jobs expose status/progress/result retrieval. Publish connection instructions and test initialization, discovery, errors and a complete AI-driven modeling/robotics scenario with the actual MCP transport.
- **AI-MCP-04 — Proposed technical acceptance:** Limit the control interface to documented operations; do not expose arbitrary code execution, secret values or unrestricted filesystem access. Keep device camera/microphone permission and physical tracking limitations explicit. Default local MCP access should not unintentionally expose workspace control to the public network.

## Feature 26 Reference mechanisms as the usability test

**Status: Owner-confirmed request, 2026-12-05.** "Try to model several basic mechanisms in this tool. As you attempt to model these, figure out what's missing from the user experience. Add those features, reorganize the flow to make things still intuitive for other use cases, and move onto the next item. Iterate through the list at least twice": (1) an air motor (compressed air to rotary motion); (2) a basic microcontroller car, with motors to make it move, servos to control direction, a camera and a microcontroller; (3) a simple drone. **Owner request, 2026-12-06:** try the FEA and physics modeling while testing and sanity-check results against real benchmarks (see [engineering benchmarks](ENGINEERING_BENCHMARKS.md)).

- **MECH-01 — Owner-confirmed:** The three mechanisms are working test cases for the product. Gaps found while building them are product requirements to close, and other use cases must stay intuitive after the flow is reorganized.
- **MECH-02 — Proposed (assistant, from pass 1):** Holes, slots and pins are placed on any face by pointing. They support bolt circles, copies around the part centre (quad motor mounts) and mirroring to corners (chassis), and every placement value stays editable.
- **MECH-03 — Proposed:** Mate detection finds pins and bores from placed features, bosses, top shafts and library motor and servo output shafts. A shaft pin in a bore becomes a revolute joint.
- **MECH-04 — Proposed:** Ready-made parametric components for common mechanism, vehicle and drone parts carry realistic default sizes and densities, with masses checked against typical catalogue parts. Ratings shown are assumptions.
- **MECH-05 — Proposed:** Drives include pneumatic pistons (force = pressure x bore area) and rotor thrust alongside motors, servos and linear actuators. A test-drive / flight mode maps controller sticks to throttle and steering, or to throttle, yaw, pitch and roll with attitude stabilisation, and refuses to fly when thrust cannot lift the weight.
- **MECH-06 — Proposed:** Round parts (wheels, rollers, props) use convex collision with grippy friction. Parts joined in one mechanism do not collide with each other unless the user turns mechanism contacts on.
- **MECH-07 — Proposed, open:** A camera-hardware FPV preview for the car, a rectangular hole pattern (board standoffs off the part centre), and a mirror-and-mate assembly shortcut were found but are not implemented.

**Evidence (2026-12-06):** backend features and tests are in place, and Unity code compiles offline. **Not verified live:** none of the Unity-side MECH behaviour has run in the simulator since these edits. Pass 2 of the three mechanisms was carried out against the backend only (quad frame mount pattern, chassis corners, crank-pin and drone-arm FEA). A live pass 2 in the headset or simulator remains outstanding. *(The "not verified live" statement is superseded in part by the live editor evidence below.)*

**Evidence (live editor session, later on 2026-12-06; assistant work, not owner decisions):** the assistant rebuilt the three mechanisms in the Unity editor (desktop Play mode, live PhysX) through the AI bridge. These are verified runtime results in the editor. The XR Simulator, a Quest and the VR panel flow are still untested. Details: [implementation status](IMPLEMENTATION_STATUS.md) and [engineering benchmarks](ENGINEERING_BENCHMARKS.md#unity-physx-mechanisms-live-2026-12-06).

- MECH-01: the air motor, the car (pass 1: 4WD; pass 2: rear drive with servo steering, camera, Arduino UNO and 2S pack) and the drone were built and run. Gaps found and closed in this session: no front axle for servo steering (new steering axle component); locked-axle turning (electronic differential); servos 5–10× slower than rated; a flight controller that ignored the battery and motors; a piston drive landing on the wrist pin; an AI-bridge serialization failure that stopped the bridge; a drifted MCP component list.
- MECH-03: all auto mates came out as intended (car pass 2: fixed × 7, revolute × 4; drone: fixed × 6, revolute × 4). Assistant implementation choice: a pin in a bore is revolute unless the bore is longer than the pin part by more than a pin diameter, which gives a slider; motor and servo shafts are always revolute.
- MECH-05: measured against hand calculations: air-motor dyno −4.0 to −4.5 % (cause unconfirmed); car straight speed −1.2 %; turning radius +10 to +19 % (understeer, no tyre model); servo settles exactly and reaches 90 % within 4–15 ms of the rated time; drone hover thrust equals weight, pitch acceleration −0.1 %, open-loop climb 0.0 to +0.1 % (with all rotors spinning one way; see the benchmark correction). Reproduced by the `backend/live_benchmarks/` scripts in a second editor run the same day.
- MECH-07: a camera view from an assembly camera (`CameraFeed`, `workshop_camera`) is implemented, and frames were captured live; its field of view is an assumed value. The rectangular hole pattern and mirror-and-mate shortcut remain open.
- Limits: TGS solver unchanged; the 500 Hz mechanism step needs a Quest frame-time check; motors are ideal speed-controlled joints, not DC torque-speed curves; no tyre slip model.

## Feature 27 First Quest headset test feedback

**Status: Owner-confirmed requirements, 2026-12-06,** from the owner's first session with the build on the Quest 3. They take precedence over earlier assistant designs for the same interactions (Feature 21 and 24 handle and thumbstick details).

- **HSET-01 — Owner-confirmed:** The app has an in-app way to exit.
- **HSET-02 — Owner-confirmed:** Dimension handles are grabbable: "I should be able to move the controller near opposing handles, grab them and move them as I wish." Thumbstick adjustment is for fine tuning only. The numpad for exact values is a rarely needed fallback that opens only when the user clicks into a value.
- **HSET-03 — Owner-confirmed:** The parts library is greatly expanded, with parts shown in colour where possible.
- **HSET-04 — Owner-confirmed:** Parts are collidable and easier to mate. Placing a screw adds the holes automatically, and the model's mates are fixed in an intelligent way.
- **HSET-05 — Owner-confirmed:** Extrusions and cuts are intuitive:
  - Extrusions can easily be layered on top of a part.
  - The user can extrude along complex paths drawn by hand.
  - For a cut, the user lines up a plane with the controller, draws the profile on it (circles, rectangles, polygons, freehand shapes, edited with handles on the 2D geometry), then pushes or pulls it into the part to the depth wanted.
  - "Controllers should just make this all faster and more exact."
- **HSET-06 — Owner-confirmed:** The printer (fabrication station) can be moved. The user aims at it and moves it closer or farther with a thumbstick, and grabs its handles to orient it; it stays level.

**Assistant implementation choices (pending owner review):**
- HSET-01: **Exit app** in the workbench header, confirmed by a second press, with no automatic save.
- HSET-02: a grip at each end of a span, taken with grip from within 5 cm; hand moves snap to 1 mm (1/16 in) and the holding hand's stick adds 0.1 mm (1/64 in). The free right stick fine-tunes only the dimension the ray points at.
- HSET-06: the ray plus the right stick, with sideways turning; side carry handles turn it about the vertical only; its pose persists.

**Owner follow-ups to HSET-03 and the menus (2026-12-06, owner-confirmed):**
- **HSET-07 — Owner-confirmed:** The library is far larger than 30 parts: "Maybe 30 categories." Each family carries the specs that decide what it mates with. Example given: "take gears ... list all the types of gears ... each gear has specs that determine what it can mate to. And then there are prebuilt gear boxes."
- **HSET-08 — Owner-confirmed:** "Gearing ratios are something I'd like to intuitively be able to calculate in here."
- **HSET-09 — Owner-confirmed:** "the menus should be more graphical. Gear icon for gears. Too many words."
- **HSET-10 — Owner-confirmed:** Before the next version ships, research the top desktop and VR CAD tools (manuals and reviews), "Blend the best features from each as best you can and include all the common ones."

- **HSET-11 — Owner-confirmed (2026-12-06):** "don't limit yourself to just a dozen ideas from the research." Every best-of idea in the three survey reports is triaged and as many as practical are built (the triage table is in [CAD feature survey §4](CAD_FEATURE_SURVEY.md)).

- **HSET-12 — Owner feedback (2026-12-06):** Opening a second menu while the main menu is pinned to the controller must not overlap it: in the first feedback build "they blend together in an unintended way." Assistant choice (pending owner review): one palette pinned to the left controller at a time; the newest takes the spot and the workbench returns when it closes.

**Assistant implementation choices for HSET-03/04/05/07–11 (pending owner review):**
- HSET-07: five sections and about 30 categories; standard ISO/ASME fasteners, bearings, flanges and pipe from bd_warehouse tables; 21 gear families and six gearbox types; size chips per family and a "mates with" line; superseded simple fasteners hidden from the menu but still buildable.
- HSET-08: `/gearing/mesh` checks module, pressure angle, helix hands, tip clearance, bevel pairing and worm leads; the Gears tool snaps parallel pairs to the centre distance with teeth interleaved, couples them and labels the ratio; Ratios shows the train's speed, torque, direction and efficiency.
- HSET-09: picture tiles rendered from each family's default part; white tool glyphs tinted by role (blue view, purple create, amber edit, green run, red delete); one word under each icon; quick wheel of eight icon slots.
- HSET-04: held parts collide (convex hull of the held part against exact meshes; Solid / Ghost toggle); the Fasten tool, or standing a screw on a face and letting go, drills clearance and tap holes through every part on the screw's axis, fixes the screw to them, groups them and adds a nut to a through bolt.
- HSET-05: sketch tool with the plane on the support controller (left trigger snaps it to a face), 2-D shapes with grips, push/pull depth to add or cut, and hand-drawn sweep paths.
- HSET-10: survey and blend in [CAD feature survey](CAD_FEATURE_SURVEY.md); added shell, row / circle arrays, revolve (backend) and a parts list as common features.
- HSET-11: added measure (persistent rulers, corner and hole-centre snap, Set drives a part to a typed distance), clash check, exploded view, section plane (grabbable, orange cut faces), feature history (suppress, roll back), booleans (Join / Cut / Intersect as an editable feature), Fill holes (screw copies into every matching hole), Select similar, repeat copy, arithmetic entry, paint and physical materials (density), versions and autosave, saved views, controller hints, a contextual selection bar, a gizmo (1 mm / 15° steps), reel-while-holding and sweep selection. Then: magnetic snap on release (a pin seats coaxially in a matching bore and gets the inferred mate; a face within 3 mm and 5° closes flush; Assemble → Snap on/off), a live clearance readout while holding, axis inference and a stick-click axis lock while moving, shared variables with linked dimensions ("wall = 12", wall*2, width/2), copy along a hand-drawn path, 2-D drawing export (A3 SVG: three views, isometric, overall dimensions, hole callouts, title block) and 100 electronics families (motors, servos, boards, sensors, switches, displays, connectors, power). Also revolve and loft drawing modes in the sketch tool, freehand-to-shape cleanup and midplanes; sketch depth that snaps "up to" parallel part faces and "through" the part (voice "through all"); a two-hand explode gesture (spread to explode, close to collapse, a hand-over still works); and a wrist quick menu (left controller palm-up: undo, redo, measure, section, explode, save).

Status and evidence: [implementation status](IMPLEMENTATION_STATUS.md).

## Updated menu-quality requirements

- **PLAY-06 — Owner-confirmed, 2026-12-05:** Menus must look modern and polished, like a slick professional product. Use a coherent visual system, readable spatial typography, clear grouping and selection feedback, consistent rounded surfaces, uncluttered layouts and fast controller interaction. Evaluate actual rendered results as well as code behavior. The owner's "best in class" standard remains the target, not a certification from a compile pass.

## API contract

Current transport is HTTP JSON except raw WAV/STEP uploads and binary downloads. Fields intentionally use snake_case to match Unity DTOs.

| Method and route | Input | Success | Important current failure behavior |
|---|---|---|---|
| `GET /health` | None | 200: `status`, free-form `llm` availability, backend template names | Network failure handled by client ping |
| `POST /generate` | `{prompt}` | 200: ModelResponse | 422 invalid/unsupported/no configured ordinary generator; 503 feature-provider configuration failure; execution failures can return 500 |
| `POST /models/features` | FeatureModelRequest | 201: ModelResponse | 422 schema/kernel feature rejection |
| `POST /models/{id}/regenerate` | `{values: {parameter_name: number}}` | 200: updated ModelResponse | 404 missing model; execution failure can return 500 |
| `GET /models/{id}/export?format=step\|stl` | Model ID and format; default `step` | 200: file bytes, content type and attachment filename | 400 unsupported format; 404 missing model; execution failure can return 500 |
| `POST /imports/step` | Raw STEP bytes | 200: `model/gltf-binary` bytes | 413 above 20 MiB; 422 invalid/non-displayable STEP |
| `POST /transcribe` | Raw WAV bytes | 200: `{text}` | 501 missing OpenAI key; 400 body shorter than 100 bytes; 413 above 25 MiB; 502 when the transcription provider fails or times out (60 s, one retry), without provider details |

Framework validation may return structured `detail` arrays, while explicit API errors often use a detail string. The shared Unity service client parses string and structured validation details; individual legacy routes retain their existing error handling.

### Shared data contracts

| Type | Fields and semantics |
|---|---|
| ParameterDef | `name`, `label`, `value`, `unit`, `min`, `max`, `step`; numeric values remain in their declared units. `step=0` uses the client default-step rule. |
| ModelResponse | `model_id`, `name`, `parameters: ParameterDef[]`, `glb_b64`; GLB is a preview, source/parameters remain authoritative for backend rebuilding. |
| FeatureModelRequest | ASCII-safe `name` up to 80 characters, `unit: mm\|in`, `base`, ordered `features` with at most 24 items; extra fields forbidden. |
| Box base | `kind: box`, `width`, `length`, `height` |
| Cylinder base | `kind: cylinder`, `diameter`, `height` |
| Hole | `kind: hole`, `diameter`, optional `x`, `y` defaulting to 0 |
| Boss | `kind: boss`, `diameter`, `height`, required bottom `z`, optional `x`, `y` defaulting to 0 |
| Stored model | ID-addressed Python source and JSON containing name/parameter values; generated previews are rebuilt as needed. |

### Reference feature request

```json
{
  "name": "Hinge plate",
  "unit": "in",
  "base": {"kind": "box", "width": 1, "length": 1, "height": 0.125},
  "features": [{"kind": "hole", "diameter": 0.255, "x": 0, "y": 0}]
}
```

Equivalent prompt: “CAD part, make a one-inch square plate, 0.125 inches thick, with a centered 0.255-inch through hole.” This creates a new editable solid; it is not an instruction to modify the currently selected model.

## Approval and change control

On 2026-12-04 the owner confirmed direct controller push/pull and free relative-axis alignment, geometry-driven part mating with general physics, stress/strain FEA, fluid dynamics, and camera acquisition that searches online for existing models before generating from a guided 360-degree capture. The hinge is an example/template and testbed. The owner also specified ShapesXR and Gravity Sketch as interaction references and complete robotic assembly testing with intelligent motor/rotor decoupling from static STL, physics-driven transmissions, servos and actuators. Requirements labeled Owner-confirmed record those goals; Proposed requirements elaborate implementation and acceptance details for review. Unrelated baseline approval and delivery timing remain open. Maintain decisions D01–D10 and update this document and the memory together.

An approval of the requirements establishes intended behavior. It does not certify implementation or authorize deployment, public access, or unrelated feature work. Maintain implementation status and dated validation evidence alongside future changes.
