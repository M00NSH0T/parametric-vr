# Live XR session — 2026-12-05

This report records PC/Unity work authorized by the owner. It adds live simulator evidence to the earlier backend, isolated Unity and APK checks; it is not a physical Quest acceptance result.

## Environment and setup

- Unity 6000.0.66f2, `Assets/Scenes/Main.unity`, Windows editor; Meta XR Core/MRUK 210.0.0; Meta XR Simulator v207.1, simulated Quest 3.
- Upgraded Unity OpenXR from 1.16.1 to 1.17.0 and resolved its package lock. Enabled the SDK's API Layers feature and registered `XR_APILAYER_METAX_operator` through Meta Project Setup Tool. The tool reported all Standalone checks passed at that step; a later launch reported one outstanding recommendation.
- Unity Hub and the desktop shell run elevated on this machine. The OpenXR loader intentionally ignores environment-supplied layer paths and per-user layer registration in high-integrity processes. This initially produced `XR_ERROR_API_LAYER_NOT_PRESENT` and no live Operator service. The lower-privilege launch attempt failed before loading the editor because Unity licensing could not connect; that failed process was stopped.
- Installed a copy of the **validly Meta-signed** Operator DLL and its manifest under `C:\Program Files\ParametricVR\XROperator`, inheriting Program Files protection. Registered that manifest with DWORD 0 under `HKLM\SOFTWARE\Khronos\OpenXR\1\ApiLayers\Explicit`. This is an **explicit** layer: an application must request it. No Windows security policy or OpenXR loader protection was disabled. The matching project copy is generated under `Assets/XR/APILayers~/WindowsLayers/x64`.
- The protected registration is machine-local, outside Git. To disable this installation later, set only its manifest value under the explicit-layer key to a nonzero DWORD. Retain the protected files while Unity is using them.
- Meta VR CLI detected the live service at `http://127.0.0.1:8720`; its initial tool list contained 54 tools, including simulated head/controller pose and controller input. Direct local MCP access was used because this chat had no dynamically attached metavr tool namespace. The AI Agent Bridge on port 48735 is a separate service.

The official [Khronos layer discovery specification](https://github.com/KhronosGroup/OpenXR-SDK-Source/blob/main/specification/loader/api_layer.adoc) describes explicit-layer registration; its [loader implementation](https://github.com/KhronosGroup/OpenXR-SDK-Source/blob/main/src/loader/manifest_file.cpp) documents elevated-process restrictions.

## Results

| Check | Observed result | Status |
|---|---|---|
| Live OpenXR session | `XR_SESSION_STATE_FOCUSED`, tracked head at floor-relative 1.7 m | Passed in simulator |
| Rig startup | Initially created DesktopRig despite a live session. `XRRigBuilder` now recognizes a successfully initialized XR loader before its first running frame; subsequent sessions created OVRCameraRig with head/controller anchors. | Fixed and verified |
| Controller creation | Set measured grip/aim poses at the Box button; right trigger created and selected Model_box. | Passed |
| Free handling | Right grip held Model_box; combined controller movement/rotation changed its position from `(0, 1.50, 0.65)` to about `(0.21, 1.58, 0.76)` and rotation to `(18.12°, 38.87°, 18.75°)`. Scale remained 1. | Passed for this case |
| Face push/pull | Pointer acquired FacePushPull with a local −Z normal and initial depth 40 mm. Geometry revision changed during the gesture. However, a subsequent read of the actual depth was approximately 39.35 mm after an intended 10 mm pull. | Gesture response established; requested dimensional accuracy failed this attempt |
| Parameter feedback | Face edits exposed stale panel labels. `ParameterPanel` now refreshes value labels and slider positions when model revision changes, preserving the existing controls during dragging. In a fresh session, invoking the normal model setter with depth 50 changed the displayed label to `50 mm` without reselection. This was a controlled model/UI regression, not another successful 10 mm controller gesture. | Fixed; label regression passed |
| Final diagnostics | Fresh focused session reported HEALTHY, 0 errors and 17 warnings in the SDK log buffer. | Qualified pass; warnings remain |

## Limits and next checks

Controller grip/aim poses have runtime offsets; moving only one pose produced different Unity anchor orientation/position than the test initially assumed. Targeting was corrected using actual anchor/hover inspection. The failed precision result must be investigated by comparing Unity controller displacement frame by frame with the face's starting point and local normal. Do not infer millimeter accuracy from a changed mesh or a successful RPC response.

Warnings included unsupported trigger-proximity binding paths, passthrough swapchain initialization, local dimming and uninstrumented capture commands. Simulator room imagery was visible in compositor captures; this does not verify real passthrough or the Quest acquisition camera. Repeated script/domain reloads also produced an AI Bridge port conflict owned by the same editor and eventually a visible-only session whose Unity callbacks timed out. The editor closed while stopping that session. A clean reopen restored focused operation and successful scene callbacks. Prefer a clean editor launch for follow-up evidence if this recurs; do not open another editor over an existing one.

No physical headset was attached. Native controller behavior, camera/microphone permissions, sustained device performance, live cloud acquisition and provider-backed generation remain unverified. The existing APK predates OpenXR 1.17.0 and the rig/parameter-panel changes; rebuild before native testing. No backend code changed during this session, and the earlier 45-test result was not rerun or counted as a new result.

## Local evidence

Ignored artifacts are under `backend/output/xr-live-setup/`: package/settings backups in `before/`, direct MCP helper and operation JSON, scene inspections, `box-after-grab.json`, `face-dimension-baseline.json`, `confirmed-actual-depth.json`, `verified-depth-label.json`, `final-diagnosis.json`, `final-session.json`, and compositor images including `created-box-view-0.png`, `grabbed-box-view-0.png` and `panel-regression-view-0.png`. Object IDs apply only to the recorded session.

The final simulator inputs were released. One editor was left open with Main in Play mode for further testing; its temporary test box was not saved into the scene or workspace.

## Continued validation and restart checkpoint

The owner subsequently requested continued testing and repair before their own test. This follow-up found a concrete cause for the near-edit failure: local box/hex extrusion, lathe and tube surfaces had inward winding. A measured box ray hit the opposite face, outside the near-interaction distance. `MeshBuilderUtil` now emits outward surfaces, accepts either extrusion-polygon winding, closes angular seams exactly and omits collapsed pole triangles. Gear roots now use straight transitions into the sampled involute so the annular caps have conforming edges; `SpurGearGenerator` omits zero-area triangles and uses consistent inner angular samples. The exact backend gear builder was updated to the same root outline.

The follow-up also fixed analysis export association: a newly submitted job no longer replaces the completed result's job ID before its result arrives. The previous valid analysis can therefore still be saved while the next one is pending.

Verification completed before the requested MCP restart:

- Full backend suite: **45 passed**, with one third-party Starlette/httpx deprecation warning. This run preceded the matching backend gear-profile update; the local CAD subset then passed **8 tests** after that update.
- Expanded isolated Unity integration suite: **passed, exit 0** with current Unity mesh/UI code. Added six positive-volume, zero-area-triangle and closed-manifold-edge checks; six oblique first-surface ray hits; tube-bore normal; parameter-label synchronization; actual fluid-flow UI velocity/pressure results; saving a completed FEA result while CFD is pending; and clearing overlays after a geometry edit. Existing robotics, CAD, FEA, static-motor decomposition and actuation checks also passed.
- Robotics measurements remained approximately 30/−15 rpm motor/geared output, zero speed when blocked, 45° servo, 9.824 mm actuator travel for a 10 mm target, and 132.424 mm chassis travel in the defined 2-second traction case.
- Independent `trimesh` reading of **all six actual Unity-exported STL files** found closed surfaces, consistent outward winding, positive volumes and zero zero-area faces. Analytic box/cylinder/tube/hex volume comparisons agreed within 0.161%; curved STL surfaces are tessellated. Detailed dimensions and volumes are in `backend/output/xr-live-setup/stl-verification.json`.

Remaining work: repeat the exact controller-displacement test in a fresh live XR session with the repaired surfaces; exercise navigation/history/mating through controller inputs; rebuild the Quest APK from this source; complete provider tests when connections are available; then record the final readiness matrix. Physical Quest camera, microphone, native controllers and performance still require the owner/device. **Do not mark the application fully accepted or the earlier APK current.**

The interactive editor was closed before isolated runs; the latest validation process exited. A test backend remains at `127.0.0.1:8123` (process 104016). Later source edits require restarting it before further live backend validation. The isolated project uses company name `ParametricVRValidation` for separate persistence, with XR auto-start disabled only in that copy.

The owner is configuring provider access. `backend/.env` was created from the example only because it did not exist, and Git ignores it. Do not print or request secret values. The owner then requested the free `meshy_check_balance` call, stating the credential is already in their MCP configuration. A tool-discovery check returned **no Meshy tools in this chat**; no balance was obtained. Per their explicit instruction, advise restarting Codex and starting a new thread to load the MCP connection. An MCP credential and the backend's environment configuration are distinct; do not silently extract or copy one into the other.

Latest logs: `backend/output/unity-complete-validation.log` and `backend/output/unity-surface-validation.log`. The expanded assertions are in `Assets/Editor/IntegrationChecks.cs`. No commit or release publication was made.

### Meshy connection verified after configuration

The owner added Windows user variables `MESHY_API_KEY` and `openai_vr` and restarted Codex. Meshy is enabled in the Codex MCP configuration with launcher `cmd /c npx -y @meshy-ai/meshy-mcp-server`. Its tools were still absent from this chat's exposed tool inventory, so a direct stdio MCP connection using that exact configuration was tested. Server `@meshy-ai/meshy-mcp-server` version 0.6.13 initialized successfully and its actual `meshy_check_balance` tool returned **1,100 monthly credits and 0 permanent credits**, refreshing on 2027-01-05. No generation task was submitted. Credential values were not printed or copied to backend configuration. `openai_vr` still needs mapping to the backend's expected `OPENAI_API_KEY` name before backend provider tests.
