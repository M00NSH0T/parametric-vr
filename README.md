# Parametric VR

A mixed-reality parametric design tool for Meta Quest 3, with an AI backend
that turns spoken or typed descriptions ("make a 3/4 inch socket wrench") into
editable parametric CAD models you can resize with sliders and grabbable
dimension handles, then export as STL/STEP for 3D printing or machining.

## Repository layout

| Path | What it is |
|---|---|
| `unity-app/` | Unity 6 project for Quest 3 (passthrough MR workspace) with a desktop play-mode fallback |
| `backend/` | Python FastAPI service: LLM → build123d (OpenCascade) code generation, tessellation to glTF, STEP/STL export, Whisper voice transcription |

## How it works

1. You describe a part (voice on the headset, typed prompt on desktop).
2. The backend either matches a canned parametric template (socket wrench,
   washer, hex bolt, wine glass — these work with **no API key**) or asks an
   LLM to write `build123d` code following a strict `PARAMS` + `build(p)`
   contract. Generated code runs in a sandboxed subprocess; errors are fed
   back to the LLM for up to 3 repair rounds.
3. The part arrives in the headset as a glTF mesh plus a parameter schema.
   Editing any parameter (panel slider, +/- steppers, or the floating
   dimension handles next to the model) regenerates the geometry — instantly
   for on-device templates, via the CAD kernel for AI models.
4. Export STL directly from the headset (`exports/` in the app's data folder),
   or true B-rep STEP via the backend for CAD/CAM handoff.

## Backend setup (Windows/macOS/Linux)

Requires [uv](https://docs.astral.sh/uv/) (or Python 3.11+ and pip).

```powershell
cd backend
cp .env.example .env          # optional: add ANTHROPIC_API_KEY / OPENAI_API_KEY
uv sync --extra dev
uv run pytest                 # all tests pass with no API key
.\run.ps1                     # serves on http://0.0.0.0:8000
```

- No key: canned templates only. `ANTHROPIC_API_KEY` or `OPENAI_API_KEY`
  enables free-form AI generation; `OPENAI_API_KEY` also enables voice
  transcription (Whisper).
- API: `GET /health`, `POST /generate {prompt}`,
  `POST /models/{id}/regenerate {values}`, `GET /models/{id}/export?format=step|stl`,
  `POST /transcribe` (WAV body).

## Dimensioned CAD by voice or text

Start a prompt with **CAD part** to create an editable solid using dimensioned
features. Try these as two separate prompts:

- “CAD part, make a one-inch square plate, 0.125 inches thick, with a
  centered 0.255-inch through hole.”
- “CAD part, make a round base 0.5 inches in diameter and 0.125 inches thick,
  with a centered 0.25-inch diameter pin extending 0.375 inches above it.”

Use `CAD_FEATURE_PROVIDER=openai`, `claude`, or `grok` in `backend/.env` to select
the model that interprets the command (see `backend/.env.example` for API keys).
The microphone uses OpenAI Whisper to transcribe before sending the command
to the selected provider. Typed Unity prompts use the same command path.

For exact numeric input without an API key, open
[the local FastAPI docs](http://127.0.0.1:8000/docs) and send this JSON to
`POST /models/features`:

```json
{
  "name": "Hinge plate",
  "unit": "in",
  "base": {"kind": "box", "width": 1, "length": 1, "height": 0.125},
  "features": [{"kind": "hole", "diameter": 0.255, "x": 0, "y": 0}]
}
```

A part uses millimeters or inches throughout. The base is centered in XY
with its bottom at Z=0. Holes cut through the current solid along Z. Bosses
extend in +Z from their supplied `z`. Edit dimensions through the existing
parameter controls or regeneration endpoint, and use the model ID to export
STEP or STL.

## Unity app setup

1. Install **Unity 6 LTS (6000.0.66f2 or newer)** with the **Android Build
   Support** module via Unity Hub, then open the `unity-app/` folder.
   On first open Unity resolves the Meta XR Core SDK and glTFast packages
   from the manifest automatically.
2. Run **ParametricVR → 1. Configure Project Settings** from the menu bar.
3. Open **Edit → Project Settings → Meta XR** and apply all recommended fixes
   (this enables the OpenXR loader, passthrough support, and Quest manifest
   entries).
4. Point the app at your backend: edit the `serverUrl` field on the `App`
   object in `Assets/Scenes/Main.unity`, or (on device) write the URL into
   `Android/data/com.parametricvr.app/files/server.txt`.
5. Build: **ParametricVR → 2. Build Quest APK**, then install with
   `adb install Builds/ParametricVR.apk` (Quest 3 in developer mode).

### Desktop testing (no headset)

Press Play in the editor. WASD/QE + right-mouse to move and look, left-click
to use buttons and sliders, `G` to drag a model, `R` + mouse to spin it,
`V` to push-to-talk, or use the typed prompt box ("Type prompt" button).

### On the headset

- **Right controller trigger** — laser pointer: select models, press buttons, drag sliders and dimension handles
- **Grip** — grab a model to move/rotate it; grab with both hands to scale
- **Hold A** — push-to-talk: describe a part, release to generate
- Files: exports land in `Android/data/com.parametricvr.app/files/exports`,
  imports (STL/OBJ/GLB) are read from `.../files/imports` (push via SideQuest or adb).

## Roadmap (later phases)

Measurement (BLE calipers + controller-tip measuring bound to parameters),
scan-and-infer from passthrough camera, sculpting and physics checks,
one-click slicer handoff (PrusaSlicer/OrcaSlicer CLI), and AR assembly with
spatial anchors. See `.cursor/plans/` history for the full phased plan.
