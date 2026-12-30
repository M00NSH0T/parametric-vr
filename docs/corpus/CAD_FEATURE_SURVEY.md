# CAD feature survey and blend for ParametricVR

Status: **assistant research and recommendations, not owner decisions.** Requested by the owner on
2026-12-06: "research all the top CAD tools out there, both on regular PC, but also in VR. Read their
manuals. Read the reviews. Blend the best features from each as best you can and include all the
common ones."

Source reports (per-tool profiles, matrices, sources, caveats):

- [Desktop parametric CAD](cad_survey/desktop_parametric.md): SOLIDWORKS, Fusion, Onshape, Inventor, Solid Edge, Creo, NX, CATIA, FreeCAD, Shapr3D.
- [Direct, surface and hobby modellers](cad_survey/direct_surface_tools.md): SketchUp, Rhino/Grasshopper, SpaceClaim/Discovery, Plasticity, MoI, Tinkercad, Blender + CAD Sketcher, Womp, Vectary.
- [VR and spatial tools](cad_survey/vr_spatial_tools.md): Gravity Sketch, ShapesXR, Arkio, MakeVR Pro, Adobe Modeler/Medium, Shapelab, Masterpiece, Siemens NX Immersive, Shapr3D Vision Pro, VRED, Workshop XR, Onshape Vision, Maquette, Blocks, Open Brush and newer Quest apps.

None of the tools was tested hands-on. Several vendor manuals and review sites blocked automated reading; those claims rest on search extracts and are marked in the reports.

## 1. Common ("table stakes") features against ParametricVR

✓ present · P partial · ✗ missing · **new** = added in this version (2026-12-06, implementation evidence; not yet verified in the headset).

| Feature (present in nearly every CAD tool) | ParametricVR | Notes |
|---|---|---|
| Extrude / cut from a sketch profile | **new** ✓ | Sketch tool: plane on the support controller, circle / rectangle / polygon / freehand with grips, push-pull depth (`profile` operation) |
| Sweep along a path | **new** ✓ | Hand-drawn path (`sweep` operation, `/cad/sweeps`) |
| Revolve | **new** ✓ | Sketch bar → Revolve: violet axis grip, angle chip (1–360°), preview; `/cad/revolves` |
| Loft | **new** ✓ | Sketch bar → Loft: keep up to 8 sections on parallel-snapping planes, green preview, `/cad/lofts` (smooth or ruled) |
| Fillet, chamfer, taper/draft | ✓ | Existing CAD panel |
| Shell | **new** ✓ | CAD panel → Shape → Shell (open top / bottom / none) |
| Holes (incl. threads), standard clearance / tap sizes | P → **new** ✓ | Fasten tool picks ISO 273 clearance and tap-drill sizes; Holes page for manual holes; counterbore / countersink (§5) |
| Linear / circular patterns | P → **new** ✓ | Bolt circles existed; whole-part row / circle arrays added (Shape tab) |
| Mirror | ✓ | Linked symmetry |
| Booleans / multi-body | **new** ✓ | Part → Join / Cut / Intersect: pick the kept part, then the other; exact CAD `/cad/models/{id}/combine`, mode editable in History |
| Push/pull direct edit | ✓ | Grabbable grips + face push/pull; Pull any flat face of any part as an exact feature (§5) |
| Constrained 2-D sketch solver | ✗ | Largest remaining gap; sketch shapes are parametric primitives, not a constraint solver |
| Editable feature history with suppress / rollback | **new** ✓ | Part → History: features in order, suppress / restore, roll back to here, all on |
| Mates / joints with limits and gear relations | ✓ | Mates, joints, drives; gear meshing now checks real gear specs |
| Snap / auto-mate on placement | **new** P | Parts collide while held; screws fasten themselves when stood on a face |
| Collision while dragging | **new** ✓ | `GrabContact` (convex hull of the held part against exact meshes) |
| Fastener automation (holes through a stack + hardware) | **new** ✓ | `FastenTool`: clearance / tapped holes in every part on the axis, fixed mates, group, nut on through bolts |
| Engineering generators (gears, gearboxes) | **new** ✓ | 21 gear families, mesh rules, `/gearing/mesh`, `/gearing/train`, ratio labels and train readout |
| Standard-parts library | **new** ✓ | ~30 categories in 5 sections, ISO/ASME sizes, picture menus |
| Interference detection | **new** ✓ | Analyze → Clash: ray-parity test of every overlapping pair, flush contact ignored, screw threads reported as expected, red dots |
| Exploded view | **new** ✓ | Analyze → Explode / Collapse (fastened stacks spread along the stack, screws back out) |
| BOM / parts list | **new** ✓ | Parts library → Parts list (count, mass) |
| Measure | **new** ✓ | Analyze → Measure: persistent rulers, corner and hole-centre snap, ΔX/ΔY/ΔZ, face gap and angle; Set moves a part to a typed distance |
| Section view | **new** ✓ | Analyze → Section: grabbable cut plane (snaps to axes), orange cut faces (`ParametricVR/SectionCut` shader) |
| Mass properties | ✓ | Real density per part; mass in the parts list |
| Appearance / physical materials | **new** ✓ | Part → Paint: 12 colours, 15 materials that also set density; saved with the workspace |
| Version history / autosave | **new** ✓ | Files → Version / Versions (last 20), autosave every 2 min |
| FEA / CFD | ✓ | Benchmarked solvers (Feature 27) |
| STEP / STL exchange | ✓ | |
| Variables / configurations | P | Library size presets act as configurations; arithmetic and relative entry (+5, *2, (20+5)*2); no global variables yet |

## 2. Best-of features blended in this version

| Pattern (source tools) | What ParametricVR does |
|---|---|
| Held cut plane, draw, push to depth (Gravity Sketch edge tool, SpaceSuit CAD) | Sketch tool (support-hand plane, grips on 2-D shapes, depth arrow, add or cut) |
| Off-hand trigger as precision modifier (Gravity Sketch, ShapesXR) | Left trigger snaps the sketch plane flush to a face and coarsens snaps |
| The dimension label is the editor (ShapesXR Measure) | Grabbable grips, stick fine-tune, numpad only on click (owner HSET-02) |
| Snap feedback you feel (Arkio, Gravity Sketch) | Haptic ticks on contact, mesh and fasten |
| Icon-first menus, one word, colour by role (Maquette, ShapesXR, Gravity Sketch, Meta guidance) | Icon palette, icon quick wheel, part-picture library; blue view, purple create, amber edit, green run, red delete |
| Hold-flick-release tool wheel ≤ 8 slots (ShapesXR, Shapelab) | Quick wheel: Select, Push/pull, Sketch, Fasten, Mate, Parts, Gears, Robotics |
| Hole Series / Bolted Connection (SOLIDWORKS, Inventor) | Fasten tool through a part stack |
| Physical Dynamics / contact sets (SOLIDWORKS, Fusion) | Solid held parts (toggle Solid / Ghost) |
| Toolbox / Content Center with mate data (SOLIDWORKS, Inventor) | Library families carry sizes and a "mates with" line |
| Gear generators and motion links (Inventor, Solid Edge) | Gear families + mesh check + ratio readout |

## 3. Recommended next (assistant recommendations, pending owner review)

1. Constrained sketch solver with auto-constraints (Fusion AutoConstrain, Creo predictive) behind the existing sketch grips.
2. Feature timeline with roll-back, suppress and failure repair (Creo, Fusion), built on the per-feature "enabled" values.
3. Measure tool with persistent rulers, section plane, exploded view (Gravity Sketch, CADDY, VRED).
4. Wrist-twist View / Session rings and context buttons that change with what you hold (Gravity Sketch V01/V04).
5. Mate connectors / snap frames on library parts (Onshape) so parts snap to holes and shafts when released.
6. Revolve and loft drawing modes in the sketch tool; type-anytime values and voice for the active drag (SketchUp).
7. Interference report between placed parts; global variables and configurations.

Pain points the reports flag (and the mitigations already in place): arm fatigue (stick fine-tune, ray work), freeform without precision (exact backend CAD and STEP), menu clutter (≤ 8 wheel slots, icon tiles), typing in VR (voice, numpad on demand), lost work (local saves, open formats), OCCT topological naming (features addressed by planes, points and normals rather than face indices).

## 4. Full triage of every best-of idea (owner follow-up 2026-12-06: "don't limit yourself to just a dozen ideas")

Assistant triage, not owner decisions. **new** = built in this version (implementation evidence; offline compile and
play-mode checks written, not yet verified in the headset) · ✓ already present · P partial · planned · deferred (large or
needs owner input). D = desktop report §3, S = direct-modelling report §3, V = VR report §3.

| # | Idea | Status | ParametricVR |
|---|---|---|---|
| D1 | Feature drag handles with snapping rulers | ✓ + **new** | Grabbable grips; persistent rulers |
| D2 | Freehand-to-constrained profile cleanup | **new** | A closed freehand loop close to a rectangle (any rotation), triangle, pentagon, hexagon or circle becomes that shape; B within 2 s keeps the stroke |
| D3 | Lockable, direction-aware 3-D dimensions | P | Dimension grips per axis |
| D4 | Contextual tool suggestions from the selection | **new** | Selection bar verbs change with the part (screw, gear, any) |
| D5 | One parameter card for every tool | P | Values panel |
| D6 | Radial menus and command search | ✓ / P | Quick wheel; voice as command search |
| D7 | Mate connectors (snap frames on parts) | **new** / P | Pins and bores found from the part's dimensions act as connectors: let go near a match and it seats and mates; no user-placed frames |
| D8 | Magnetic snap assembly | **new** | On release: screws fasten; a pin seats coaxially in a matching bore (≤ 12°, ≤ 4 mm off, ≤ 0.6 mm / 10 % clearance) and gets the inferred mate; a face within 3 mm and 5° of another closes flush. Assemble → Snap on/off |
| D9 | Fasteners make their own holes through the stack | ✓ | Fasten tool |
| D10 | Physical dynamics while dragging, live clearance | ✓ / **new** | Solid held parts; the gap to the nearest part (along the held part's surface normals) shows above it while held |
| D11 | Replicate a component onto matching holes | **new** | Assemble → Fill holes |
| D12 | Joint limits, drives, motion links | ✓ | |
| D13 | Synchronous push/pull with design-intent rules | P → **new** P | Face push/pull; Pull any flat face (§5); no design-intent rules |
| D14 | Pattern recognition, Select Similar | **new** / deferred | Part → Similar |
| D15 | Simultaneous sheet metal | deferred | |
| D16 | Shared variables, configurations | **new** / P | Variables ("wall = 12", wall*2, width/2), linked dimensions update together; Create → Variables; voice. No configurations |
| D17 | Engineering generators with checks | ✓ | Gears, mesh check, ratios |
| D18 | Timeline with rollback | **new** | History |
| D19 | Convergent mesh + B-rep | P | STEP/STL import, reference meshes |
| D20 | Live simulation while editing | P | FEA/CFD on demand |
| D21 | Live section planes and measuring | **new** | Section, Measure |
| D22 | Version history (branch, compare) | **new** / deferred | Versions + autosave; branch/compare deferred |
| D23 | One toolset for the assistant and MCP | P | Existing MCP server |
| D24 | Sub-D freeform | deferred | |
| S1 | Type-anytime value for the live operation | P | Voice; numpad on click |
| S2 | Colour-coded inference, lockable directions | **new** | A held part moving within 4° of a design axis snaps to it and shows the axis colour; right stick click locks the move to that axis |
| S3 | Hover-acquired tracking points | deferred | |
| S4 | Throwaway construction lines | planned | |
| S5 | Gumball with extrude / cut / copy | **new** / P | Gizmo slides and turns; extrude and cut stay in the sketch tool |
| S6 | One context-inferred Pull tool | ✓ | Push/pull |
| S7 | "Up To" existing geometry | **new** | While the sketch depth is pulled, it lands exactly on any part face parallel to the plane across the shape (within 6 mm of hand travel; haptic click; marks on the depth line); the part's far face is "through" (voice: "through all") |
| S8 | Drill-in selection | deferred | |
| S9 | Holes as live objects | **new** | Join / Cut / Intersect |
| S10 | Plane from a face, midplane | ✓ / **new** | Left trigger on a face, then onto a parallel face: the plane sits halfway |
| S11 | Duplicate-and-repeat | **new** | Copy, move the copy, Copy again repeats the step |
| S12 | Fill / delete-and-heal | **new** P | Click a hole, slot, pin or sketched shape → Remove (§5); no healing of imported faces |
| S13 | Move a face, the feature follows | **new** P | Pull a flat face out or in (§5); faces are not yet rotated or replaced |
| S14 | Corner-grip box scaling | ✓ | Grips |
| S15 | Arithmetic and relative entry | **new** | +5, *2, /2, (20+5)*2 in |
| S16 | Snap-base pick during a move | deferred | |
| S17 | Context-default command | P | |
| S18 | Lightweight editable history | **new** | History |
| S19 | Copy along a path | **new** | Create → Path copy: draw the path in the air, set the count, copies turn with the path |
| S20 | Push mode: extrude vs extend | deferred | |
| S21 | Tape measure that drives geometry | **new** | Ruler → Set |
| S22 | Precision drag strength | ✓ | Stick fine-tune 0.1 mm |
| S23 | Live analysis while editing | P | |
| S24 | Flick-release radial menus | ✓ | Quick wheel |
| V01 | Wrist-twist quick access | **new** | Turn the left controller palm-up in front of you: six picture buttons above it (undo, redo, measure, section, explode, save) |
| V02 | Hold-flick-release tool wheel | ✓ | |
| V03 | Rotating palette faces | deferred | |
| V04 | Buttons that change with what you hold | **new** / P | Selection bar is contextual; controller buttons fixed |
| V05 | Selection action bar with leader line | **new** | Picture buttons above the selected part, tied by a line |
| V06 | The dimension label is the editor | ✓ | |
| V07 | Off-hand trigger as precision modifier | ✓ | Sketch tool |
| V08 | Snap feedback you feel | ✓ | Haptic ticks |
| V09 | Snap radius follows magnification | **new** | Measure snaps by reach at the hand |
| V10 | Held plane, preview, commit cut | ✓ | Sketch tool |
| V11 | Placeable grids, rulers, jigs | P | |
| V12 | Persistent measurements | **new** | Rulers |
| V13 | Section box / plane | **new** | Section |
| V14 | Explode an assembly | **new** | Explode toggle; or both hands on one part or group: spread them to explode in proportion, bring them together to collapse, let go to keep (a hand-over without spreading still works) |
| V15 | Gizmo on demand | **new** | Part → Gizmo, or bar → Move: grip arrows (1 mm, 10 mm) and knobs (15°, 5°) |
| V16 | Sweep / needle selection | **new** | Multi on: hold the trigger in empty space and sweep the ray across parts |
| V17 | Two-hand world, 1:1 detent, saved views | **new** / P | Files → Views: four saved views that glide back; 1 : 1 |
| V18 | Unlimited undo, autosave, history scrub | **new** / P | Autosave, versions; undo keeps 24 steps |
| V19 | One-handed reel while holding | **new** | Right stick pushes a held part away or pulls it in |
| V20 | Primitive families with sliders | ✓ | |
| V21 | Mirror / radial symmetry shown | P | |
| V22 | Real-scale design in passthrough | ✓ | Passthrough is on; 1 : 1 view |
| V23 | Keyboard and voice for numbers | P | Voice, numpad |
| V24 | Learnable controls | **new** | Files → Hints labels on the controllers |
| V25 | Spatial voice notes | deferred | |

## 5. Second pass after building with the app (owner request 2026-12-06)

The owner asked: "Revisit the research on other tools. After testing this all yourself, which features from the other tools that haven't been incorporated would have been most useful. Please add them in."

**What the assistant ran into.** These are assistant observations, not owner decisions. The air-motor parts were built through the app's own controls (`AirMotorByTools`: button presses, controller clicks on parts, numpad digits), and every menu button was pressed (`MenuCrawl`). Things that were missing or slow:
- A ring groove: there was no revolve-cut. Built the same day as **Groove**.
- A full-round end. Also built that day.
- Rounding a whole rim took one click per edge.
- A misplaced or wrongly sized hole could only be fixed through History.
- An existing face could only be extended by sketching a shape on it.
- No hole had a seat for a screw head.

The research reports already ranked each of these as standard or best-of features.

| Added (2026-12-06) | Source tools in the reports | ParametricVR |
|---|---|---|
| **Pull a face** (press-pull / offset face, also on imported parts) | Fusion Press Pull, Onshape Move/Offset Face, SpaceClaim Pull, SketchUp Push/Pull, Solid Edge/NX Pull Face; desktop matrix "push/pull, move/replace/delete face (also on imports)" ✓ in nearly every tool | Pick a flat face → **Pull** → type how far (− pushes in). The whole face moves, holes and all, as an exact CAD feature; the bar's − value + changes the distance (`pull` operation) |
| **Round / bevel every edge of a face** | Fusion and Onshape fillet by face; Plasticity loop and face selection | Pick a face → **Round** or **Bevel**. Every edge where the face meets another at an angle is done in one pick; smooth joins and seams are left (`edges: "face"`) |
| **Click a feature to edit or remove it** | Desktop "select the geometry, edit the feature" in every history-based tool; SpaceClaim Fill and Onshape Delete Face (S12) | Click the wall or floor of a hole, slot, pin or sketched shape. The bar shows its values (tap one to type) and **Remove**, which suppresses it; History or Undo brings it back. Patterned copies are still edited from History |
| **Counterbore and countersink holes** | Hole Wizard (SOLIDWORKS), Hole tool (Fusion, Onshape, Inventor, Creo, NX); desktop matrix ✓ in 9 of 10 tools | Holes page → **Hole · plain / counterbore / countersink**. The head is 2 × the hole and, for a counterbore, as deep as the hole is wide; all editable (`hole_type`) |
| **Ring groove (revolve-cut)** and full-round ends | Revolve-cut (every desktop tool); SOLIDWORKS full-round fillet | **Groove** on a round face; a round of exactly half a bar's width |

Also from testing: the edge snap's floor went from 3 mm to 1.5 mm, so a face between two close edges can still be picked. The edge finder's triangle normals no longer use Unity's `normalized`, which returns zero for small triangles in metres. Before that fix, almost every edge of a backend-made crank read as sharp, and clicking its hole picked an edge instead of the hole.

Still open from the triage, and why:
- Constrained sketch solver (largest; deferred).
- True delete-and-heal of faces on imported parts (S12). Pull covers moving faces; healing needs face removal in the kernel.
- Construction lines (S4).
- Type-anytime value (S1). The bar's numpad and voice cover most of it.
- Drill-in selection (S8).
- Branch / compare versions (D22).
- Sheet metal (D15).
- Sub-D (D24).

Common features from §1 added since: loft and revolve drawing modes, 2-D drawings (A3 SVG from the exact solid: three views, isometric, overall dimensions, hole callouts, title block), global variables. Still open: constrained sketch solver (deferred), feature dimensions and tolerances on drawings.

## 6. Owner requests, 2026-12-06 (HSET-20 to HSET-27)

Added from the owner's own list, not from the survey ranking. Implementation evidence; not yet verified in the headset.

| Feature | Common in | ParametricVR |
|---|---|---|
| Shell / hollow with chosen open faces and wall thickness | SolidWorks, Fusion, Onshape (Shell) | **new** ✓ Hollow on the bar: picked faces open, none sealed; exact on any solid; Wall stays editable |
| Ask before flipping a cut to an extrude | (cut-from-face direction prompt) | **new** ✓ Extrude / Keep cut question when a cut is pulled out |
| Voxel clay sculpting blended with exact features | Shapelab, Medium, Gravity Sketch (sub-D) | **new** ✓ Clay over the CAD shape, six brushes, live mirror, exact holes / pins / sketched shapes / mirror / hollow on clay |
| Coloured 3MF for a slicer | Fusion, Onshape, Shapr3D (3MF export) | **new** ✓ One object per part with its colour, mm, Z up, opened in Bambu Studio on the PC |
| Parts from a supplier page, with prices | McMaster-Carr / Misumi plug-ins, Onshape parts libraries | **new** ✓ Store page → library family with stated dimensions; weekly prices and history; cheapest-first comparison; spec sheet (PDF text, or AI for drawings) |
