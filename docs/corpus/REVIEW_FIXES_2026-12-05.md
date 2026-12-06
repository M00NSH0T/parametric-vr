# Code review fixes and live checks, 2026-12-05

A Claude Code session on Athena reviewed the whole codebase, read the earlier Codex/ChatGPT history and fixed what it found. It then tested the result live in the Unity editor and the Meta XR Simulator. This report records what changed and what was verified, then what failed or remains unverified. It does not record new owner decisions. Requirement status stays as written in [Technical requirements](TECHNICAL_REQUIREMENTS.md).

## Owner instructions applied

- Owner: fix all identified bugs, then make the improvements needed to align with the chat and formal requirements. The owner wants the first headset test to be as close as possible to the intended experience.
- Owner: Athena is local; control it directly. The standing permission for the right-hand **"I wish to continue at my own risk"** button on Unity's administrator warning was used three times after editor crashes and once more for the crash follow-up.
- Constraints kept: no API keys requested or printed, no keys sent to Unity, one editor per checkout (each crashed process was confirmed gone before relaunch), no new Meshy generation, and no commit.

## Backend fixes (implementation evidence)

| Area | Change |
|---|---|
| Model-code sandbox (`executor.py`) | An AST validator replaced the token blacklist. Imports are allowed only from `build123d`, `math`, `__future__` and three named `cad_ops_runtime` functions. Dunder names and private attributes are rejected, as are `eval`/`exec`/`open`/`getattr`-style builtins, file import/export helpers, `global`/`nonlocal`/async and relative imports. Source is capped at 200,000 characters. The subprocess runs with credential-like variables removed from its environment, UTF-8 output and a 90 s timeout that returns a clear error. Missing outputs raise errors. All 63 stored models and every template still build. |
| Downloads (`main.py`) | `Content-Disposition` now sends an ASCII fallback plus an RFC 5987 UTF-8 filename, with control characters stripped, so Unicode part names export over HTTP. |
| Voice (`/transcribe`) | The request body is streamed with a 25 MiB limit (413). Whisper runs in a worker thread with a 60 s timeout and one retry. Provider failures return 502 without echoing provider text. |
| Acquisition (`acquisition.py`) | A catalog import (`catalog.glb`) is no longer served as a reconstruction (`reconstruction.glb`). A legacy `model.glb` migrates on first access. A saved reconstruction is served without calling the provider. Session IDs are case-insensitive. A missing Meshy key returns 503. |
| Model store (`store.py`) | Writes are atomic (temp file + replace) under a re-entrant lock, and IDs are validated (`[A-Za-z0-9]{1,64}`). |
| Wine glass (`local_cad.py`) | Stem/bowl/foot heights and diameters are constrained so every accepted value set builds a valid solid. Unity applies the same rules. |
| `e2e_check.py` | Target URL comes from the first argument, then `PVR_BACKEND_URL`, defaulting to `http://127.0.0.1:8001`. |

**Verified:** `backend/tests` passed **77 tests** in 406 s, including the new `test_review_fixes.py`: sandbox escape probes, accepted project code, syntax-error and timeout handling, environment scrubbing, Unicode export over HTTP, wine-glass limits, legacy reconstruction served offline, catalog/reconstruction separation, uppercase session IDs and the transcription 502.

## Unity fixes (implementation evidence)

- **Memory/resource leaks:** glTFast imports are now owned by a `GltfAssetOwner` that disposes the import when its hierarchy is destroyed. Each regeneration, import and undo previously leaked meshes, materials and textures. Replaced visual and collider meshes are destroyed. UI quads share cached meshes and materials. Hover/selection swaps shared materials instead of cloning. Dimension lines, grips, holographic lines and rail knobs share materials. Microphone clips are destroyed after each push-to-talk.
- **Per-frame garbage:** dimension captions and workbench status text are rebuilt only when their values change.
- **Correctness:**
  - STL import/export now uses the same CAD↔Unity axis mapping as glTF, (x,y,z)↔(−x,z,−y), so exports are in CAD Z-up millimetres.
  - Exports write the actual geometry mesh through a temporary file.
  - Failed or empty glTF/STEP/STL imports are rejected instead of creating empty parts.
  - Remote regeneration retries transient failures (1/3/8 s) and discards late results.
  - The template ID is canonical, so local parts keep their exact-solid adapter.
  - Undo/redo skips an unusable step without losing the current state.
  - Multi-select toggles only on an explicit pointer click; grabbing a selected group no longer removes the grabbed part.
- **Interaction:**
  - Push/pull on bores and holes moves in the correct radial direction.
  - Centred dimensions keep the pulled end under the hand.
  - Mates honour a requested planar/cylindrical kind.
  - The physics ground follows the design space.
  - Gravity physics refuses to start while the workspace is tilted.
  - Detached backend calls survive the palette being hidden.
- **Workspace navigation (assistant implementation choice, D05/D09 still open):** a one-hand empty grip now carries the space and turns it about vertical only. Previously the full hand rotation tilted the design space, which then had to be reset before gravity physics. Two empty grips now also turn the view about the vertical while magnifying, following ShapesXR's two-controller view rotation (INTERACTION_REFERENCES S04).
- **On-part dimensions (DIM-01):** each measurement line is now sized from its parameter's own value instead of the part's bounding box. Before, an inner diameter showed the outer size and a stem diameter spanned the bowl. Diameters are drawn at their own height (base, stem, bowl, rim). Inner/bore diameters are drawn across the opening at the top, with labels clear of it. Lanes separate only lines that would overlap. Values with no single span on the part (gear module, thread pitch, wall thickness, edge-feature sizes, mirror settings) stay on the numpad, voice, thumbstick and parameter panel.
- **Precision:** inch→mm conversion and repeated thumbstick steps are rounded, so 1.5 in is stored as 38.1 mm rather than 38.099999999999994.
- **Undo keeps the selection**, so on-part dimensions stay visible after undo/redo.
- **Startup layout** waits (up to 6 s) for a tracked head pose instead of a fixed 0.5 s, so palettes are not placed around the untracked origin.
- **AI bridge:**
  - Runtime snapshot errors no longer stop polling.
  - Import failures are reported as failures.
  - Mate kinds are validated.
  - Acquisition "capture" checks that a frame was actually added.
- **Android/configuration:**
  - `ProjectConfigurator` no longer lowers min SDK to 29 on each build; it keeps API 32 as Meta's setup tool requires.
  - The network security policy now permits cleartext HTTP. The fixed IP list silently blocked any DHCP-assigned or user-entered backend address. The policy file records that it must return to HTTPS-only before any wider distribution.
  - Server URLs from `server.txt` are validated.
  - The default URL is `http://192.168.1.236:8001`.
- **Test suite:** `IntegrationChecks` finds the fabricated part by provenance (results no longer steal an existing selection) and checks that the analysis export was written by this run.

## Live verification (verified runtime results, simulator only)

Unity 6000.0.66f2 compiled every script with no errors or project-script warnings. The obsolete glTFast `LoadGltfBinary` call was replaced. All results below come from the **Meta XR Simulator in the editor**, driven through the product MCP endpoint (`http://127.0.0.1:8001/mcp/`, 32 tools) and XR Operator controller input:

| Check | Result |
|---|---|
| Session | XR session reached `FOCUSED`; head pose tracked. |
| Tube annotations | Composited capture: outer diameter 40 mm at the base, inner diameter 30 mm across the top opening, height 50 mm. |
| Wine-glass annotations | Composited capture after the fix: rim at the top, bowl at the bowl, stem at the stem, base at the foot, with labels beside the part. |
| Thumbstick editing (DIM-04) | Real simulated stick input on a box. Left stick up (coarse) raised the width from 60 to 83 mm in 1 mm steps. Right stick down (fine) lowered it to 80.9 mm in 0.1 mm steps. A left-stick flick moved focus from width to depth. |
| Units (DIM-05) | Switched to imperial, set height to 1.5 in (shown as 1 1/2"), switched back to metric; geometry unchanged. |
| Exact feature | MCP vertical-edge 3 mm fillet converted the local box to a build123d solid with the same instance ID and dimensions (80.9 × 38.1 × 40 mm). |
| Export | STL (524 triangles) and STEP written. Independent check of the STL: 80.9 × 40.0 × 38.1 mm in CAD X/Y/Z, base at z = 0, outward winding, volume 122,996.8 mm³ against 122,997.3 mm³ expected for that filleted box. |
| Undo | Removed the fillet and returned to the plain exact box. Selection was lost on undo; fixed afterwards, but the fix has not been checked live. |
| Backend | Restarted through `run.ps1 -Port 8001`. `/health` reports `llm: true`; capabilities report image identification and reconstruction available. A plain uvicorn start lacks the user-scope keys. |

## Failures and unverified items

- **Editor crashes: two of three explained and guarded; one not reproduced.** The editor crashed natively three times in Play mode. A follow-up investigation the same evening read the saved logs and the session record:
  - **Crash 3 (exiting Play)** — cause found. The session had edited scripts while Play mode ran. It then pressed Ctrl+P (exit) and Ctrl+R (refresh) four seconds later. The log shows `Reloading assemblies after finishing script compilation`, then `Subsystem OpenXR Display already instantiated`: the script domain reloaded while the OpenXR session was still alive. The process died during the following XR eye-texture teardown, without writing a crash report.
  - **Crash 1 (about 20 s after re-entering Play)** — same trigger. The same exit-plus-immediate-refresh sequence preceded it. The next Play entry recreated the XR eye textures, Unity logged `GfxDevice::UpdateBufferRanges: range out of bounds` and then crashed natively ("Got a UNKNOWN while executing native code").
  - **Crash 2 (after a composited capture)** — not explained. It happened in a freshly started editor after about 25 thumbstick-driven rebuilds and a capture, with the same buffer warning immediately before the crash.
  - **Fix (implementation evidence):** `Assets/Editor/PlayModeReloadGuard.cs` holds script compilation and assembly reload from `EnteredPlayMode` until `EnteredEditMode`. It logs one Console notice when scripts change during Play. Unity's own preferences are unchanged.
  - **Verified runtime results (DX11 editor, simulator):**
    - With the guard, the exact crash 1/3 sequence (exit Play, refresh 4 s later) compiled and reloaded only after `xrDestroySession`. No `already instantiated` warning appeared, and the editor stayed up.
    - Re-entering Play afterwards was clean.
    - A refresh during Play showed the notice and no reload.
    - Attempts to reproduce crash 2 did not trigger it: three Play entries in one editor session, 42 composited captures, about 100 thumbstick rebuilds (box width 60 → 160.4 mm), parts with on-part dimensions. Zero `UpdateBufferRanges` warnings and no crash.
  - **Still open:** crash 2's cause. The warning is Unity's own DX11 dynamic-buffer check. The GPU is an NVIDIA RTX 3060 (Meta's simulator does not support AMD cards, so that known limit does not apply). If it recurs, save `Editor.log` before relaunching (it rotates), then try the editor with `-force-d3d12`. The simulator supports D3D11, D3D12 and Vulkan on Windows. Physical Quest builds use Vulkan on Android and never run this editor path.
  - A crash report from 2026-12-04 21:15 in `%LOCALAPPDATA%\Temp\Unity\Editor\Crashes` is unrelated. A batch-mode test run refused to open the project because an editor already had it open, which is an intentional fatal error.
- The undo-selection fix and the final rounding changes compiled in the batch APK build but were not exercised live before the APK was built. The APK predates `PlayModeReloadGuard.cs`, which is editor-only and does not change the player.
- A rerun of `tests/test_review_fixes.py` against the final backend passed 26/26.
- The `IntegrationChecks` suite was not rerun. It needs an isolated editor, and this session kept one editor per checkout.
- Physical Quest passthrough, microphone, controllers, comfort and frame rate remain **unverified**. A simulator pass or an APK build is not a headset test.
- **APK:** a headless Quest build containing these fixes succeeded: `unity-app/Builds/ParametricVR.apk`, 112.9 MiB, SHA-256 `DC73DF7A31EBC27BC1690844A6021DBB0FA9D0BD5F7B5500D1BA61925FD9B6AF`, min SDK 32, target 34, arm64-v8a. It has not been installed on a headset. See [Implementation status](IMPLEMENTATION_STATUS.md).
