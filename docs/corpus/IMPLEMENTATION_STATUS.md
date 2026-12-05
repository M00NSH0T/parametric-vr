# Implementation and validation

Updated 2026-12-05. This records the implementation added after the original repository inspection. The owner-confirmed goals in the technical requirements remain the target; an implemented prototype is separate from a completed headset acceptance test.

## Feature coverage

| Feature | Implemented behavior | Present limits |
|---|---|---|
| Spatial creation and editing (02, 03, 06, 07, 21) | Near/ray targeting, controller 6DoF handling, object-relative dimension grips and supported face push/pull, optional dimension rails, workspace translation/magnification and 1:1 reset. Multi-select, duplicate, group, anchor, cancel, undo/redo, spatial keyboard and draggable contextual palettes. Six local templates, including sampled-involute spur gears. | Face edits map to named length dimensions. Arbitrary mesh sculpting, CAD topology selection and general face/edge reconstruction are not implemented. Groups organize handling; mechanical joints are explicit. Handedness, reach and dense-assembly usability need Quest testing. |
| Exact CAD and export (04, 05, 09, 10) | Existing AI/features/import/export retained. Local templates can be materialized as real build123d solids with STEP export. Remote duplication clones backend identity. Regeneration serializes edits and rejects stale responses; export waits for current geometry. | Imported/reconstructed meshes remain references without editable CAD history or automatic solid recovery. Spur-gear flanks are sampled polylines with simplified roots, without manufacturing fillets, undercut or tolerance validation. |
| Voice and configuration (08, 12) | Voice commands control workspace, physics, camera and drive targets; transcription and part generation retain provider support. Headset keyboard supports typed commands, backend URL and numeric input. Backend URL persists in `server.txt`. | OpenAI transcription/vision and AI part creation need configured provider credentials. Real headset microphone behavior is unverified. |
| Workspace memory (13) | Save/load and 24-step undo/redo preserve mesh/parameters, pose, roles, provenance, calibration, density, grouping, joints, drive settings and gear definitions. | One named `workspace.json` slot. Large imported meshes multiply history memory. Cached references lose original visual materials on restore; geometry is preserved. |
| Assembly physics (17) | Parameter/feature-derived pin/bore mating; picked planar, revolute and slider relationships. Unity PhysX rigid bodies use merged occupied-voxel collision shapes, density-derived mass/inertia, optional gravity, anchored mounts and force-based grabbing. | Contact resolution is at most 12 cells along the longest part dimension. Small clearances/teeth can be unresolved. Arbitrary imported analytic face recognition and automatic assembly reconstruction are not established. Geometry edits clear affected mates/transmissions. |
| Robotic assemblies (22) | Static mesh connected-component segmentation, heuristic housing/rotor/axis suggestions with confidence and mandatory role review. Explicit capped plane splitting and shaft proxies for fused/ambiguous sources. Finite-torque rotary drives, position servos, force-limited stroke actuators, external ideal gear ratios, crank attachments, pause/reset and CSV motion/reaction recording. | Geometry cannot reveal a hidden rotor absent from an STL. Drive ratings and density are user assumptions. Ratios replace tooth contact; backlash and tooth flexibility are not solved. Full arbitrary robot recovery/control, commercial motor electrical/thermal models and robot-scale performance qualification remain open. |
| Stress/strain FEA (18) | Bounded persisted background jobs; watertight mesh welding/voxelization; compatible tetrahedral small-strain isotropic linear elasticity; selected/default support and force planes; stress, strain, displacement and reaction fields, overlays/probes and JSON result/input export. | Coarse voxel approximation; one fixed support and distributed force boundary per part. No nonlinear material, contact FEA, plasticity, fatigue or automatic full-assembly coupled analysis. Mesh convergence and load/material validation remain necessary. |
| Fluid dynamics (19) | Actual D3Q19 BGK lattice-Boltzmann laminar external flow around voxelized parts; physical speed/pressure fields, viscosity/density inputs, convergence status and vector display. | Flow is along local +X, with transverse periodic boundaries and coarse resolution. No turbulence, moving-boundary robot-fluid coupling, compressible/high-Mach or validated engineering drag predictions. Unresolved viscosity/time-step configurations are rejected. |
| Camera acquisition (20) | Quest MRUK passthrough-camera path plus desktop webcam; guided eight indexed rotation views. Image identification or typed query searches Sketchfab first. Candidate import includes provenance/license metadata. Generation is gated on successful search, explicit rejection/no match and complete indexed orbit; Meshy multi-image adapter imports GLB. Measured-height calibration changes physical reference-mesh dimensions. | The orbit is user-indexed, without tracked object-pose/automatic coverage verification. Top/bottom/occluded surfaces are not guaranteed. Eight images are retained; the provider adapter uses its four cardinal-view input limit. Search coverage is the configured downloadable catalog. Physical camera and paid provider runs need hardware/credentials. |
| Holographic workshop (21) | Tony Stark workshop reference captured explicitly; cyan workspace/selection feedback, amber edit grips, clear pending/error states, contextual engineering/robotics/camera controls and voice commands. Palettes initialize relative to the tracked head pose for seated/standing use and can be recentered. | Visual/editor verification does not establish comfort, tracking quality or sustained Quest frame rate. |

## Validation evidence

- **Continued 2026-12-05 repair:** fixed local primitive surface winding, closed seams/gear caps, zero-area mesh triangles and pending-analysis export association. Expanded isolated Unity regression passed, including CFD UI fields and stale-overlay handling. Independent inspection of six Unity STL exports passed closedness, winding and nondegenerate-face checks; analytic volume error for box/cylinder/tube/hex was at most 0.161%. Full backend suite passed 45 tests before the final matching gear-profile change; all 8 local CAD tests passed afterward. Live controller precision after these fixes and an updated APK are still pending. See the restart checkpoint in the dated XR report.

- **2026-12-05 live XR follow-up:** a focused Quest 3 simulator session exposed 54 XR Operator tools. Real simulated trigger input created/selected a local box; grip input moved it from `(0, 1.50, 0.65)` to approximately `(0.21, 1.58, 0.76)` and rotated it to approximately `(18.12°, 38.87°, 18.75°)` without an axis lock. Fixed early desktop-rig selection and stale parameter labels. A controlled runtime model edit from 40 to 50 mm passed the label synchronization check without reselection. Controller face editing changed geometry, but an attempted 10 mm pull did **not** produce the expected dimension; precision remains unverified. Final fresh session reported 0 errors and 17 SDK warnings. [Dated report and limitations](XR_SESSION_2026-12-05.md). This source now uses OpenXR 1.17.0; the APK result below predates that upgrade and these fixes.

- Backend: **45 tests passed**, including existing exact CAD/STEP and MuJoCo hinge checks, analytical axial-bar displacement/stress and force balance, FEA element invariants, finite CFD fields, persisted jobs, search-first acquisition state transitions, mocked provider adapters, GLB packing, segmentation, capped split volume preservation, six exact-solid local adapters and independent model duplication.
- Unity: the isolated suite **passed**, preserving the owner's open editor/scene. It exercised direct edits in rotated frames, view-scale invariance, mate inference, history and invalid-load recovery, calibration, real motor/gear/crank bodies, blocked output, servo/actuator pause/resume, wheel contact, workspace serialization and CSV export. Live backend checks passed CAD generation/GLB scale/regeneration, stress/strain jobs, capped plane splitting, the real analysis palette/result export, and reviewed decomposition of one flattened static motor mesh followed by physics-driven rotor rotation.
- Measured preview cases: 30 rpm motor → approximately −15 rpm output at 2:1; blocked-output motor speed approximately 0 rpm; servo reached 45°; actuator reached 9.82 mm for a 10 mm target; a balance-constrained wheel chassis traveled approximately 132 mm in 2 simulated seconds. These establish those specific cases, not arbitrary robot or contact fidelity. Raw assertions/measurements are in the isolated Unity logs and `Assets/Editor/IntegrationChecks.cs`.
- Android: an ARM64 IL2CPP Quest APK build succeeded using Unity 6000.0.66f2 and Meta XR/MRUK 210.0.0. The APK includes the runtime GLB material shaders, headset-camera/microphone/network permissions and an Android policy that denies cleartext by default and permits only the observed backend LAN IP, the original configured placeholder and loopback hosts. Metadata confirms Android min SDK 29, target SDK 36, the classic Unity activity and arm64-v8a. Physical device execution remains unverified.
- Public catalog connectivity was checked against Sketchfab's search endpoint. OpenAI identification/transcription, authenticated catalog download and Meshy reconstruction have **not** been exercised with live credentials in this session.
- No adb headset was attached. Physical Quest passthrough, camera/microphone permissions, controllers, device rendering and performance remain **unverified**. An APK build is not a headset test.

## Architecture and persistence

Unity owns interaction and PhysX assembly preview. Python owns OpenCascade CAD and the numerical FEA/CFD and acquisition adapters. The existing MuJoCo hinge CLI remains an independent testbed. These solvers have distinct responsibilities.

`backend/output/jobs/` persists analysis status/results and immutable `*-input.json` requests. `backend/output/acquisition/` retains indexed images, search state, provider task state and acquired assets. Backend source/parameter models remain in `backend/output/models/`. These directories are ignored by Git. Workspace and exported fields/CSVs live in Unity's application persistent-data directory. No provider credentials are sent to Unity or stored in the corpus.

## Desktop preview

![Desktop render of the integrated workbench and motor/gear/crank testbed](assets/workbench-preview.png)

This is an editor render from the integration suite, not a photograph or a Quest headset capture.

## Added API contracts

Existing generation/features/regeneration/export/transcription/import routes remain available. Request dimensions use the existing parameter units; `MeshInput.vertices` and all analysis mesh coordinates use **meters**.

| Method and route | Contract |
|---|---|
| `GET /capabilities` | Solver identifiers and provider configuration booleans; never key values. |
| `POST /models/local` | `{template, values}` creates an exact solid for a local template; 201 ModelResponse. |
| `POST /models/{id}/clone` | `{values}` clones source and parameters under a new backend ID. |
| `POST /analysis` | AnalysisRequest with `kind: fea|cfd`, mesh, immutable geometry revision, resolution and material/fluid/boundary settings; 202 job ID. |
| `GET /jobs/{id}` | Queued/running/completed/failed, diagnostics and numerical result fields. Restarted unfinished numeric jobs fail explicitly. Queue saturation returns 429. |
| `GET /jobs/{id}/input` | Saved complete analysis request for reproducibility. |
| `POST /robotics/segment` | `{mesh}` returns disconnected components, proposed roles/axes/confidence, `can_decouple` and `requires_review`. Fused input requests assistance. |
| `POST /robotics/split` | `{mesh, plane:{point,normal}}` makes two capped volumes for explicit user review; rejects an open mesh or ineffective cut. |
| `POST /acquisition` / `GET /acquisition/{id}` | Create/resume persisted acquisition state. |
| `POST /acquisition/{id}/frames` | Base64 JPEG/PNG and indexed `angle_deg` in 45-degree increments. |
| `POST /acquisition/{id}/search` | Optional typed query, otherwise server-side image identification; searches downloadable catalog and persists candidates/source. |
| `POST /acquisition/{id}/import/{uid}` | Retrieve a candidate returned for this session, pack self-contained GLB and retain provenance/scale warning. |
| `POST /acquisition/{id}/reconstruct` | Requires valid prior search, rejected matches if present, full indexed orbit and configured provider. |
| `GET /acquisition/{id}/reconstruction` | Poll provider task; import resulting GLB on success, retain images on failure. |

FastAPI `/docs` contains current generated schemas and numeric bounds. Unity's `ServiceClient` omits null optional planes and handles both string and structured validation errors.

## Delivery artifact

The final ARM64 APK is `unity-app/Builds/ParametricVR.apk` (approximately 113 MiB, ignored by Git). SHA-256: `E0C32E429B36311FCA52E722D65A1B16DD0FF7B6139AA9AF39190C61B50E7F6D`. Build and Unity integration logs remain under ignored `backend/output/`; the summary is copied to `unity-app/Builds/validation-results.txt`. The temporary loopback test backend was stopped after validation. The owner's existing Unity editor and preexisting configuration changes were preserved.

## Meta XR tooling setup repair — 2026-12-05

The AI Tools panel's registration failure came from the current-user Windows Command Processor `AutoRun` value containing only the incomplete command `if exist  `. That exact value was backed up under ignored `backend/output/xr-setup/autorun-backup.json` and removed; a normal `cmd /c` invocation then succeeded without the parse error. No machine-wide registry key was changed.

Installed Meta VR CLI version `1.11.0.60.18` was registered as the `metavr` MCP server in the user's Codex configuration. A prior configuration backup is retained under ignored `backend/output/xr-setup/`; a semantic comparison confirmed all other Codex settings remained unchanged. A direct MCP initialize/tools-list probe succeeded and returned 77 tools. This verifies server startup/registration, not a live XR application connection.

The subsequent Unity error, `'codex' is not recognized`, came from command discovery: this chat could reach the desktop-bundled CLI, while Unity could not. Installed the official standalone `@openai/codex` CLI (`0.174.0`) into the existing user npm directory already on Windows PATH. Verified `cmd /c codex --version` using only machine/user PATH, existing ChatGPT sign-in, and the enabled `metavr` MCP entry. The owner then supplied a screenshot showing **Connection verified** in Unity. Registration/CLI discovery is now confirmed in the actual panel; live XR activation and app behavior are separate checks.

XR Operator activation remains a separate Unity step. This checkout still uses OpenXR `1.16.1`; [Meta's current XR Operator setup guide](https://developers.meta.com/vr/documentation/unity/meta-xr-operator/getting-started/) requires `1.17.0` or newer for its API layer. Use the Meta Project Setup Tool to apply that requirement before activating and entering Play mode. No live XR app was detected during this repair. Reload the Codex MCP connection/client to load the new server configuration.
