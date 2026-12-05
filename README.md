# Parametric VR

Project memory and feature-by-feature technical requirements are maintained in
[the project corpus](docs/corpus/README.md), distinguishing owner-confirmed goals from draft details and current implementation.

A mixed-reality parametric design tool for Meta Quest 3, with an AI backend
that turns spoken or typed descriptions ("make a 3/4 inch socket wrench") into
editable parametric CAD models you can resize with sliders and grabbable
dimension handles, then export as STL/STEP for 3D printing or machining.

The integrated workbench adds object-relative push/pull, assembly mates and
rigid-body robotics, stress/strain FEA, laminar fluid previews, workspace history,
and search-first camera acquisition. Tony Stark's holographic workshop is the
owner's experience reference. Start with the [workbench guide](docs/corpus/WORKBENCH_GUIDE.md)
and review [implemented scope and validation limits](docs/corpus/IMPLEMENTATION_STATUS.md).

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

- No key: local/canned templates, exact template conversion, numerical analysis
  and rigid-body mechanics work. `ANTHROPIC_API_KEY` or `OPENAI_API_KEY`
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
4. Point the app at your backend: use **Backend URL** in the app, edit the `serverUrl` field on the `App`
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
- **Grip** — freely move/rotate a part. Empty left grip moves the design space;
  both empty grips magnify the view. **View 1:1** restores physical scale.
- **Push / pull** — amber grips and supported faces edit named dimensions
- **X / Y** — undo / redo; contextual palettes expose robotics, analysis and camera
- **Hold A** — push-to-talk: describe a part, release to generate
- Files: exports land in `Android/data/com.parametricvr.app/files/exports`,
  imports (STL/OBJ/GLB) are read from `.../files/imports` (push via SideQuest or adb).

## Contact-driven wing hinge test stand

Run from `backend/` with Python 3.12:

```powershell
uv sync --python 3.12 --extra simulation --locked
uv run --extra simulation --locked python -m app.hinge_sim --step --view
```

Leave off `--view` for a headless run. Use `--config` with a JSON object to
override dimensions, densities, loads, motion, or duration. The effective
configuration is saved in `summary.json`. For example, compare two assumed
Coulomb friction coefficients with identical geometry and inputs:

```powershell
uv run --extra simulation --locked python -m app.hinge_sim --friction 0.20 --output output/hinge-dry
uv run --extra simulation --locked python -m app.hinge_sim --friction 0.04 --output output/hinge-low-friction
```

These coefficients are sensitivity cases. Use measurements for a particular
pin, hub finish, and lubricant. The model uses a free rigid body for the hub and
wing, a fixed pin and retaining collars, and a torque-limited position
controller. Contact limits radial and axial motion and allows the hub to take
up its clearance. The circular bore is approximated with convex sectors for
collision. The controller is a generic servo proxy and the wing is a rectangular
mass proxy. The result covers bench motion with prescribed external loads.

| Output | Contents |
|---|---|
| `hinge.xml` | MuJoCo geometry, contacts, and mass properties. The Python runner generates time-varying commands and loads. |
| `motion.csv` | Hub pose, target and actual wing angle, applied loads and torque, and simultaneous pin and total fixture reactions. Forces and moments are in world axes, with moments taken about the pin center at world origin. |
| `contacts.csv` | Locations and forces **on the fixture** at each loaded contact. Use the opposite sign for forces on the moving hub. |
| `summary.json` | Peak reactions, actual wing travel, and contact penetration relative to radial clearance. |
| `*.step` (with `--step`) | Nominal round CAD solids for the pin, wing hub and collars in the initial fixture coordinates, in millimeters. |

For structural analysis, use the STEP solids as meshing inputs and select a
simultaneous load case from the CSVs. This solver treats the parts as rigid.
A structural solver such as CalculiX would need supports, material stiffness
and strength data, and mesh convergence checks before comparing stresses or
deformation to a failure criterion. Contact penetration in the simulation is
a numerical quantity. Check its size relative to the clearance and check
sensitivity to simulation settings before using short peak loads for sizing.

### Import a supplier component

With the backend running, put a solid `.step` or `.stp` file into the Unity
`imports/` folder shown by the Import menu and select it. Unity displays a
meter-scale preview, and the original STEP remains in the import folder for
CAD use. This imports reference geometry into the workspace. The hinge test
stand runs its own defined fixture and servo proxy. The ROBOTIS XL330-M288-T
is one bench-actuator reference with a 20 × 34 × 26 mm published envelope.

## Product goals and roadmap

ShapesXR and Gravity Sketch are the owner's interaction references for the
target spatial creation/editing experience. See the corpus's
[interaction reference review](docs/corpus/INTERACTION_REFERENCES.md) for the
official-source patterns and proposed controller/workspace requirements.

Owner-confirmed goals include direct controller push/pull and free spatial
alignment, geometry-driven mating with general assembly physics, stress/strain
FEA, fluid dynamics, and Quest camera acquisition that searches online for an
existing model before generating one from guided 360-degree object capture.
The wing hinge is an example/template and testbed for broader physics features.
The integrated first tool set implements bounded versions of these workflows;
the remaining fidelity, headset and provider checks are recorded in
[implementation status](docs/corpus/IMPLEMENTATION_STATUS.md). This is a prototype
engineering workbench; numerical completion does not establish validated design accuracy.

Other roadmap items include measurement (BLE calipers and controller-tip
measuring bound to parameters), sculpting, one-click slicer handoff
(PrusaSlicer/OrcaSlicer CLI), and AR assembly with spatial anchors. Their scope
and priority remain open. The previously referenced `.cursor/plans/` directory
is absent from this checkout; use the corpus for current project requirements.
