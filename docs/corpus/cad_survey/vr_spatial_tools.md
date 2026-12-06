# VR, XR and spatial design/CAD tools: survey and feature blend

Reviewed 2026-12-06 by an assistant research agent, for the owner's request to "research all the top CAD tools ... in VR ... read their manuals ... read the reviews ... blend the best features". This file covers **VR/XR/spatial tools only**. Desktop CAD is covered by sibling reports in this folder.

It extends [ShapesXR and Gravity Sketch references](../INTERACTION_REFERENCES.md). Patterns already recorded there (S01–S04, G01–G06) are referred to by ID and not repeated. New blendable patterns in this file are numbered **V01–V25**.

**Status:** research findings plus assistant recommendations. Nothing here is an owner decision. No app was installed or used hands-on; no account was used. Mappings to Parametric VR controls are proposals that need owner review before they enter [Technical requirements](../TECHNICAL_REQUIREMENTS.md) (Features 23, 24 and 27 in particular).

## Evidence grades and limits

Each source in the [Sources](#sources) list carries a grade. Inline citations use source keys such as [GS1].

| Grade | Meaning |
|---|---|
| D | Official documentation, read directly |
| D\* | Official documentation known only from search-engine excerpts, because the page refused automated reading (Adobe helpx and several Autodesk pages returned HTTP 403) |
| R / R\* | Independent review or hands-on article, read directly / known from a search excerpt |
| V | Vendor marketing, press release, store listing, or vendor-sourced case study |
| U | User or aggregate opinion (store ratings, forum or G2 posts); small samples |
| I | Assistant inference or proposal |

**Could not verify:** Meta Horizon Store review text and Reddit threads (not readable by the tools used; store star ratings come from search excerpts); the full text of the DESIGN 2024 comparative study [RS1] (abstract only; the PDF was not downloaded); any hands-on behaviour of Siemens/Sony, Workshop XR or Onshape Vision beyond vendor pages; Substance 3D Modeler button-by-button mappings (403, excerpts only); exact icon artwork in any app (the docs describe functions, not icon visuals). Product guides change; dates are given where known. Two fetched pages contained text addressed to automated agents (a search result asking for an extra HTTP request, and developer-tool setup steps on a Meta page); they were ignored.

## 1. Tool profiles

### 1.1 Gravity Sketch (Quest standalone, PC VR, desktop "Screen" app)

- **Purpose:** concept and industrial/product design; used by footwear, automotive and animation studios [GS15 V, GS12 R].
- **Paradigm:** 3D strokes and NURBS-style surfaces (revolve, quilt, bridge presets), SubD meshes, primitives in shape families that convert to SubD with creased hard edges (6.7), and beta cage editing of imported meshes [GS3 D, GS9 V; G06]. Not parametric/history CAD [GS14 U].
- **Controls and menus:** dominant trigger draws/selects (half-press previews a point); grip grabs/moves/rotates/scales; stick resizes the grab sphere and stroke; a red button undoes, or deletes what you are holding. Off-hand: half-pulled trigger locks an axis/plane; grip moves you through the sketch; stick steps through recent history; blue button opens the General/Edit menu, purple opens the Creation menu. A **Group** button appears on the controller only while you hold several objects, **Break** while you hold a group [GS1 D]. A wrist twist of the off-hand shows the Quick Access menu: inward (palm down) for in-sketch navigation (Find My Sketch, Vertical Lock, Mirror, Home Orientation, Grid, Layers, clock); outward (palm up) for session actions (Export, Share, Save, Screenshot, Exit to Lobby, Help) [GS2 D]. Buttons are colour-coded: blue menu/edit, purple creation, red delete/undo [GS1 D]. Bump controller bottoms to swap handedness [GS1 D]. Tools/menus stay hidden until called [GS18 R\*].
- **Precision:** grid that applies to every tool, with selectable density [GS6 D\*]; point snapping to geometry, splines and floor with red target points [GS5 D]; measurement tool with live readouts, snapping endpoints and a unit preference [GS4 D\*]; Smart Move two-hand alignment; bounding-box snapping to axes and floor; section-view box (April 2024) [GS3 D, GS11 D\*]; number-pad editing of "contextual measurements" and local origin/axes display (6.7) [GS9 V]. Rebuilt edge cut (6.7.1): a small blade close to the controller, a dotted preview line before commit, click-release for precise cuts or click-hold for freeform, vertex snapping that tightens with zoom, and off-hand trigger to enable midpoint/vertex snapping [GS10 V]. Labs: scale a grabbed object with the stick on one controller [GS8 D].
- **Navigation and scale:** both grips scale/rotate the world; "1:1 scale" is a named state; "swimming" (scale up, then down) for long moves; saved Viewpoints [GS3 D]. Sketch scale is not model scale (G04).
- **Collaboration:** collab rooms; Screen Collab joins from PC/Mac; Review Mode locks editing; laser pointer; 1:1 AR passthrough review with model/scene lock [GS3 D]; QR-code spatial alignment rebuilt in 6.7 [GS9 V]; passthrough depth occlusion on Quest 3/3S (Labs) [GS8 D]; screen redlining beta with numbered callouts [GS10 V].
- **Import/export:** OBJ, FBX (mesh, NURBS+mesh, full data), IGES for NURBS only; import OBJ/FBX/GLB; presets for Blender, KeyShot, VRED. Official guidance: FBX works poorly with Alias/SolidWorks and OBJ not with SolidWorks [GS7 D\*]. STEP export was not confirmed.
- **Comfort:** a reviewer found it "physically tiring" but engaging [GS12 R].
- **Praised:** fast, intuitive, strong two-handed spatial handling [GS12 R, GS13 R\*].
- **Complaints:** many controls to learn; precise construction hard; Pro-only NURBS export in 2020 [GS12 R]; no constraint/parametric history [GS14 U].

### 1.2 ShapesXR (Quest; web editor)

- **Purpose:** collaborative spatial design and interaction prototyping for XR apps; storyboards in Frames [SX1 D].
- **Paradigm:** procedural shapes with bend, size, thickness, corner, chamfer and back-face properties; draw, text, paint; imported assets. Not a production modeller [SX4 D, SX12 R\*].
- **Controls and menus:** hold A/X on the dominant controller to show the Toolbar, point at a tool, release to activate [SX2 D]. B/Y toggles the transform gizmo [SX3 D]. Undo/redo buttons on the off-hand [SX6 D]. Selection opens an Object Inspector with an icon action bar (Copy, Paste, Group/Ungroup, Lock, Cut, Delete) and a "..." overflow; hovering the inspector draws a line to its object [SX4 D]. Movement: off-hand grip drags the world (hand-over-hand with both), both grips rotate/scale, stick up teleports, left/right turns [SX10 D].
- **Precision:** world/object snapping with a step value [SX3 D; S03]; gizmo in local or world frame [SX3 D]; Measure tool with Direct (hand) or Ray mode switched by the stick; off-hand trigger axis-snaps (to the object's local axes when the ruler starts on an object, else world axes). A ruler's length changes by grabbing an endpoint, **pointing at its label and moving the stick left/right, or clicking the label to type on a numpad**; units metres or feet [SX5 D].
- **Collaboration:** 15–20 users; join by code or link; spatial voice with adjustable falloff; avatars labelled with their frame; click a label to teleport there; in sessions, undo affects only your own actions [SX7 D, SX6 D]. Holonotes record voice plus avatar motion as spatial comments; delete by grabbing and throwing away [SX9 D]. MR passthrough, spatial anchors and shared anchors [SX1 D].
- **Import/export:** 3D models, images, sound, YouTube, Figma frames with live sync; export glTF and USDZ only; Unity and Unreal routes [SX1 D, SX8 D].
- **Praised:** live avatars/hands make collaboration feel shared; good for UI-interaction prototyping; reliable passthrough [SX11 V].
- **Complaints:** typing text with controllers is poor (users asked for speech-to-text); editing needs a headset; prototyping-grade precision only [SX12 R\*/U].

### 1.3 Arkio (Quest, PC VR, mobile, desktop; now browser-first)

- **Purpose:** quick collaborative architectural massing and review [AK2 R].
- **Paradigm:** custom volumetric kernel built to run booleans on Quest; mostly rectilinear primitives; cut voids into solids; select edges/faces by touching them [AK1 R, AK2 R]. Arkio 3.0 (2026) is a browser AI design tool on a volumetric "FlexCell" engine; its site says a VR version of 3.0 is "coming soon" [AK4 V].
- **Controls and menus:** twist the left wrist for a floating menu that can be repositioned; sub-menus can be **pulled out** into the workspace [AK1 R]. Experimental hand tracking [AK5 V].
- **Precision:** object snapping on by default; **the controller vibrates when crossing snap points**; coordinates of the selection always shown [AK1 R]; "snap and slide" sizing; exact dimensions were a future goal in 2021 [AK3 R].
- **Navigation:** shrink the world to a tabletop or walk at 1:1; scale, zoom, pan, teleport [AK1 R, AK3 R].
- **Collaboration:** up to 24 people across VR, PC and mobile; room name and password, no account; jump to a colleague's view or gather everyone; text/voice notes and issues [AK1 R, AK6 V].
- **Import/export:** Revit (plug-in, back as native families), Rhino, SketchUp, BIM 360, OBJ, CSV; 3.0 hands off Revit, Rhino, SketchUp, OBJ, GLB [AK1 R, AK4 V].
- **Comfort:** Quest 2 battery 2–3 h and a small optical sweet spot [AK1 R].
- **Praised:** the reviewer "absolutely love[s]" the UI; stable; history mode makes mistakes recoverable; easy to learn [AK1 R].
- **Complaints:** controller modelling has a learning curve; primitives only; heavy models strain Quest (about 400 k polygons in 2021) [AK1 R, AK2 R].

### 1.4 MakeVR Pro (Sixense/Viveport, 2017; delisted)

- **Purpose:** precision solid modelling for makers and 3D printing [MV1 V].
- **Paradigm:** solids on the ACIS CAD kernel; combine/cut; surface deformation [MV1 V, MV4 V].
- **Controls:** two-handed "walking" interface: both hands shrink the world or enlarge the model; a virtual yardstick helps judge scale; each tool has a short in-VR tutorial [MV1 V].
- **Precision (the standout):** snap grids and rulers in inch or metric with custom ticks (for example 1/32 in or 1 mm); mirror across a grid; radial grids (45 degrees by default); **"jigs" built by chaining grids and rulers** [MV1 V].
- **Export:** STL to your printer or Shapeways; STL import was view-only [MV1 V].
- **Reception and status:** G2 4.6 from 15 reviews, one noting a limited tool set [MV3 U]; "no longer available on the Steam store" [MV2 V]. The Make: article is labelled sponsored.

### 1.5 Adobe Substance 3D Modeler (PC VR and desktop; successor of Oculus/Adobe Medium)

- **Purpose:** concept sculpting and hard-surface kitbashing for artists [AM5 R].
- **Paradigm:** signed-distance-field clay plus mathematical primitives; booleans and stamps; adaptive export mesh density [AM5 R, AM8 D\*].
- **Controls and menus:** hands are named **tool hand (T)** and **support hand (S)** instead of left/right, with mirrored layouts for left-handers [AM1 D\*]. The support controller's bottom button opens the Palette; the tool hand aims and triggers; tool stick right expands the Actions menu, whose grouped actions are context-sensitive to the current layers (symmetry has its own group) [AM1 D\*, AM3 D\*]. Grab one object with the tool trigger; tool stick up/down scales it while moving [AM1 D\*]. Version 1.14 freed the support trigger as a modifier [AM6 D\*]. Put the headset on to enter VR; Esc returns to desktop [AM4 D\*, AM5 R].
- **Precision:** mirror symmetry; radial symmetry/repetition with a count control (a release note warns radial symmetry can slow clay updates) [AM3 D\*, AM9 D\*].
- **Platform:** PC only, no standalone headset [AM4 D\*].
- **Import/export:** FBX, OBJ, USD, STL and STEP listed by the reviewer [AM5 R].
- **Praised:** VR integration, reliable booleans and stamps, export control [AM5 R].
- **Complaints:** boolean hard-surface workflow takes adjustment; less capable than ZBrush; weaker on large scenes; subscription only [AM5 R].

### 1.6 Oculus Medium / Adobe Medium (PC VR; evolved into Modeler)

- Clay sculpting; tool menu on the main hand; the support hand toggles options such as subtract or lock to a plane; hand trigger rotates/scales the scene; stamps and material layers; a grid floor stays at the feet [MD1 R]. Menus open close to the user, use a laser cursor, and **hide when you look away**; each tool has its own audio cue [MD1 R]. Ten tutorials [MD2 R\*]. Complaints: unusual interface to learn, trigger selection of menu items less precise than a button, no multiplayer at launch [MD1 R]. Adobe described Medium as evolving into Modeler [AM7 R\*].

### 1.7 Shapelab (Leopoly; PC VR, desktop, and Shapelab Lite/Max on Quest 3/3S/Pro)

- **Paradigm:** polygon sculpting with dynamic topology, multiresolution, voxel blocking ("dual engine"), remeshing and detail transfer [SL1 V]. Described as primarily organic [SL2 V].
- **Menus:** a Quick Access Wheel pie menu (expanded in 2025) and quick cursor repositioning [SL3 R\*]; a 2021 user asked to detach a menu box from the controller [SL6 U]; gizmo overhauled for VR and desktop [SL2 V].
- **Precision:** grid and angle snapping, constraints, non-uniform scaling by gizmo or transform tab, mirror, subtract/intersect, kitbash library of fixed and parametric primitives [SL2 V].
- **I/O:** FBX, OBJ, GLB, STL; SL3D project files [SL1 V]. Cable recommended over Air Link for PC VR [SL1 V].
- **Reception:** smooth in VR, but a small brush library [SL7 U]; about 4.2–4.5 stars on Meta listings [SL5 U].

### 1.8 Masterpiece Studio Pro and Masterpiece X

- **Studio Pro (PC VR, delisted):** sculpt, texture, rig, skin and animate in VR, with mirror, snapping grid, angle snapping and guides; machine-learning auto-rig/skin; Steam rating Mixed (28 reviews) [MP1 V/U].
- **Masterpiece X (Quest):** remix community models (shape, texture, rig, animation) and text-to-3D generation with paid credits; AI Remesh, AutoUV, AutoRig; GLB export [MP2 R, MP4 R\*]. Meta's own listing says it does not suit creators who want elaborate control; about 2.8–3.0 stars [MP3 V/U]. Lesson: AI generation plus one-click cleanup is welcome, but users still want direct control.

### 1.9 Siemens NX / Designcenter Immersive Designer with the Sony XR HMD

- **Purpose:** engineering CAD in XR, one click from the desktop session, no data preparation [NX1 V].
- **Paradigm:** full NX in 3D, with live synchronous-modelling edits to shape, placement and appearance; kinematic reviews at human scale [NX1 V].
- **Controls:** Sony **ring controller** on the off-hand fingers for moving/manipulating objects, **pointing controller** in the dominant hand for stable precise pointing, plus keyboard [NX2 V]; mouse/keyboard and multiple virtual monitors [NX1 V]; hand and eye tracking; video see-through; **flip-up visor** to glance at the real desk without recalibrating [NX2 V]. The ring also helps hand tracking during manipulation [NX4 R\*].
- **Limits:** the headset works only with this software [NX5 V]; at CES 2024 it was tethered by USB-C to a laptop [NX3 R\*]. No independent design review found.

### 1.10 Shapr3D on Apple Vision Pro

- Same parametric modelling as other Shapr3D platforms, running natively; **full editing needs a Bluetooth keyboard and mouse/trackpad**, gestures give viewing and limited edits [S3D2 V, S3D3 V]. Models placed at 1:1 were convincing; one host edits while others watch live; same-room headsets share over the local network [S3D1 R]. Reviewer complaint: passthrough felt like "looking at the world through a filter" [S3D1 R].

### 1.11 Autodesk VRED (PC VR/MR; automotive visual review)

- Three interactions on any controller: trigger pointer, stick teleport, a menu button; a tooltip mode shows what each button does; bindings are configurable in OpenXR preferences [VR2 D\*, VR3 D\*]. The xR Home Menu is an icon panel: variant sets, viewpoints, controller/hand switch, hand poses, teleport-on-geometry vs ground, calibrate ground, VR/MR switch, clear view, share pointer; Python-added tools include clipping plane, measure, flashlight, gather users and MR place; X returns to the previous panel; entries are scriptable [VR1 D].

### 1.12 Autodesk Workshop XR (Quest; AEC review)

- Revit/Navisworks models in VR at human scale; issues created in the headset sync to Forma/Autodesk Construction Cloud; a Quest is needed to start a session, others join from a headset or web browser [WX1 V, WX2 V]. Only vendor-sourced feedback found.

### 1.13 PTC: Onshape Vision (Apple Vision Pro) and Creo AR Design Share

- **Onshape Vision:** review, not modelling: send a document from a paired iPad/iPhone, manipulate with hands, eyes and voice, scale to desk or life size, comment back into Onshape, see edits in near real time [PT1 V, PT2 V].
- **Creo AR Design Share:** AR experiences published from Creo/Windchill and viewed by link [PT3 V]. PTC showed a prototype with iPad CAD edits appearing live in Vision Pro [PT4 V]. No PTC/Onshape Quest app found.

### 1.14 Microsoft Maquette (PC VR, 2019; discontinued)

- Spatial prototyping with primitives, a UI icon library, text, hull/volume/tube brushes and parametric objects; **needle selection**, gimbal positioning, bounding-box manipulation, an orientation tool, **rotational and surface snapping**, nested grouping, lock object, swimming navigation and teleport; an icon-based Select menu on the hand; FBX/GLB/glTF export with a Unity add-on that keeps hierarchy and materials [MQ1 D]. Steam "Very Positive" [MQ3 U]. Development stopped; source not released; still downloadable [MQ1 D, MQ2 R].

### 1.15 Google Blocks, now Open Blocks (PC VR, Quest)

- Low-poly modelling with **six tools** (shape, stroke, paint, modify, grab, erase); left-hand panel of tools, turned to reveal a 25-colour palette; the left hand "sets the reference system" for the right; left stick undo/redo; middle triggers move/zoom; select by drawing a line through shapes; about a five-minute tutorial with contextual tooltips and icons; OBJ export [BL1 R, BL5 R\*]. Complaints: too simple, no single-axis scale or loop cuts [BL1 R]. Google stopped work and open-sourced it in July 2024; the Icosa Foundation ships Open Blocks in early access [BL2 V, BL3 R\*]. Google Poly, the linked model-sharing service, shut down on 30 June 2021 and downloads then stopped [BL4 D\*].

### 1.16 Tilt Brush, now Open Brush

- The palette is on the off-hand "wand" with three faces, rotated by swiping the stick; the painting hand points and triggers; brush size is stick left/right; undo/redo are on the palette controller; tap controller bottoms to swap hands; **Beginner mode** keeps only common tools, Advanced adds more; panels float or dock to the wand [OB1 D\*, OB2 D\*]. Google open-sourced it in January 2021 when it stopped development [OB3 R\*]. Quick tools and the admin panel are already cited in [Interaction references](../INTERACTION_REFERENCES.md).

### 1.17 Newer Quest CAD-adjacent apps (2024–2026)

- **Meta CADDY** (free, built by Meta mechanical engineers): MR CAD viewer using hand tracking only (no controllers); grab, zoom to magnify, an **explode gesture**, cross-sections, user sub-assemblies, measuring digital and real objects, simple drawing, local/networked multi-user; an overlay lists the gestures [CY1 R, CY2 V, CY3 V]. Measuring was "a bit fiddly" [CY1 R].
- **CAD Nodes** (v0.0.7, 2024): procedural node-graph CAD in MR with controllers; reusable node sets; constrained sketches and hand tracking still planned [CN1 V].
- **SpaceSuit CAD** (forum post, 9 Nov 2026): "real parametric CAD on Quest 3": dimensioned sketches, extrude, cut holes, editable feature history; hand pinch/ray/grab plus controllers; a sketchboard and **a dial for exact sizes**; designs at real scale in passthrough beside the object they must fit. Playtest questions were about getting stuck, tracking, text size, seated reach and lag [SS1 U]. Closest public analogue to Parametric VR; very early.

### 1.18 Lessons from discontinued or pivoted tools

| Tool | What happened | Lesson for Parametric VR (I) |
|---|---|---|
| Google Blocks / Poly | Google stopped Blocks; Poly closed 30 June 2021 and downloads ended [BL2, BL4] | Keep work local-first in open formats; never make a cloud service the only copy |
| Tilt Brush | Open-sourced, community fork thrives [OB3] | Open formats and code outlive vendors |
| Maquette | Liked by users, discontinued without source [MQ2, MQ3] | Interop (FBX/GLB/Unity add-on) let users keep their content |
| Oculus Medium | Became Substance 3D Modeler with desktop mode [AM7] | A desktop mode widens the audience and helps precision work |
| MakeVR Pro, Masterpiece Studio Pro | Delisted from Steam [MV2, MP1] | Precision VR CAD without CAD-grade export (STEP) stays a niche |
| Arkio | VR-first product now browser-first with AI; VR 3.0 "coming soon" [AK4] | Collaboration and AI reach users outside the headset; keep a non-headset path (the project's MCP/AI bridge already provides one) |

## 2. Common features matrix

Legend: **Y** documented; **P** partial or limited; **–** documented absent or out of scope; **?** not found in the sources read. Keys refer to the profiles above.

### 2a. Creation and modelling apps

Columns: GS Gravity Sketch, SXR ShapesXR, ARK Arkio (VR), MVR MakeVR Pro, S3M Substance 3D Modeler, MED Medium, SHL Shapelab, MPS Masterpiece Studio Pro/X, MAQ Maquette, BLK Blocks, OBR Open Brush.

| Feature | GS | SXR | ARK | MVR | S3M | MED | SHL | MPS | MAQ | BLK | OBR |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Two-hand world move/scale/rotate | Y | Y | P | Y | ? | Y | ? | ? | P (swim) | Y | ? |
| Return to 1:1 / home view | Y | P (viewpoints) | Y | ? | ? | ? | Y (reset scene) | ? | ? | ? | ? |
| Teleport | Y | Y | Y | ? | ? | ? | ? | ? | Y | ? | ? |
| Off-hand palette or menu | Y | P | Y | ? | Y | Y | P | ? | Y | Y | Y |
| Wrist-twist quick menu | Y | ? | Y | ? | ? | ? | ? | ? | ? | ? | ? |
| Hold-and-release or pie tool menu | ? | Y | ? | ? | ? | ? | Y | ? | ? | ? | ? |
| Grid snapping | Y | Y | P | Y | ? | P (floor) | Y | Y | ? | ? | ? |
| Angle/rotation snapping | P (axis lock) | P | ? | Y (radial grid) | ? | ? | Y | Y | Y | ? | ? |
| Point/surface snapping with visible targets | Y | Y | Y (haptic) | P (alignment) | ? | P (plane lock) | P | P (guides) | Y | ? | ? |
| Mirror / symmetry | Y | ? | ? | Y | Y (+radial) | ? | Y | Y | ? | ? | Y |
| Measurement tool / live dimensions | Y | Y | Y (coords) | P (rulers) | ? | ? | ? | ? | ? | ? | ? |
| Numeric entry (numpad) | Y | Y | – (2021) | ? | ? | ? | ? | ? | ? | – | ? |
| Transform gizmo, local/world | Y (gumball) | Y | ? | ? | ? | ? | Y | ? | Y (gimbal) | ? | ? |
| Parametric primitives with properties | Y | Y | P | ? | Y | P (stamps) | Y | ? | Y | P | – |
| Booleans / cuts on solids | P (edge cut) | ? | Y | Y | Y | P (subtract mass) | Y | ? | ? | ? | – |
| Section / clipping view | Y | ? | ? | ? | ? | ? | ? | ? | ? | ? | ? |
| Layers / groups | Y | Y | ? | ? | Y | Y | P | ? | Y | ? | ? |
| Undo/redo on controller | Y | Y | Y (history mode) | ? | ? | ? | ? | ? | ? | Y | Y |
| Multi-user | Y | Y | Y | ? | ? | – (launch) | ? | ? | ? | ? | ? |
| Spatial comments / voice notes | P (redlines) | Y (holonotes) | Y | ? | ? | P (recorded sessions) | ? | ? | ? | ? | ? |
| MR passthrough | Y | Y | Y | ? | ? | ? | ? | ? | ? | ? | ? |
| Hand tracking | ? | ? | P (experimental) | ? | ? | ? | ? | ? | ? | ? | ? |
| Desktop mode in the same app | Y | P (web editor) | Y | ? | Y | ? | Y | ? | ? | ? | ? |
| CAD-grade export | P (IGES) | – | P (Revit native) | – | P (STEP per review) | – | – | – | – | – | – |
| Mesh export | Y | Y (glTF/USDZ) | Y | Y (STL) | Y | ? | Y | Y (GLB) | Y | Y (OBJ) | ? |
| Handedness swap | Y (bump) | ? | ? | ? | Y | ? | ? | ? | ? | ? | Y (tap) |
| Built-in tutorials | ? | Y (samples) | ? | Y (per tool) | ? | Y | ? | Y | ? | Y | ? |

### 2b. Engineering and review apps

Columns: NXI Siemens Immersive Designer, S3D Shapr3D Vision Pro, VRD VRED, WXR Workshop XR, ONV Onshape Vision, CDY CADDY, CNO CAD Nodes, SSC SpaceSuit CAD.

| Feature | NXI | S3D | VRD | WXR | ONV | CDY | CNO | SSC |
|---|---|---|---|---|---|---|---|---|
| Exact/parametric editing in headset | Y | P (keyboard needed) | – | – | – | – | P (early) | P (early) |
| Keyboard/mouse in headset | Y | Y | ? | ? | ? | – | ? | ? |
| Dedicated precision input device | Y (ring + pointer) | – | – | – | – | – | – | – (dial UI) |
| Hand tracking | Y | Y | P | ? | Y | Y (only) | – (planned) | Y |
| MR / passthrough | Y | Y | Y | ? | Y | Y | Y | Y |
| Explode / section | ? | ? | P (clip plane) | ? | ? | Y | ? | ? |
| Measure | ? | ? | Y | ? | ? | Y (fiddly) | ? | ? |
| Multi-user / web join | Y | Y | Y | Y (web) | P | Y | ? | ? |
| Issues/comments sync to CAD/PLM | ? | ? | ? | Y | Y | ? | ? | ? |
| One-click from desktop CAD | Y | Y | ? | Y | Y | ? | ? | ? |
| Scriptable menu | ? | ? | Y (Python) | ? | ? | ? | Y (nodes) | ? |

**Reading the matrices:** almost every app shares two-hand world handling, an off-hand menu, snapping, mirror, layers/groups, controller undo/redo and mesh export. Exact numeric dimensions, constraints, section views and CAD-grade (STEP) export are rare among VR-native modellers; the engineering-grade tools (NX, Shapr3D) get their precision by bringing a keyboard/mouse into the headset. The DESIGN 2024 comparison likewise frames VR CAD tools as either creative-industry tools or conventional-CAD mimics, with precision and downstream compatibility as the gap [RS1 R]. Parametric VR's exact backend CAD, STEP export and on-part dimensions already sit in that gap.

## 3. "Best of" features to blend into Parametric VR

Current bindings (from [Workbench guide](../WORKBENCH_GUIDE.md) and `GrabManager.cs`/`VoiceInput.cs`, 2026-12-06): right stick click hold-flick-release = quick wheel; left stick click = palette show/hide; right A hold = voice; left X/Y = undo/redo; right B while holding = cancel/undo the grab; grip on part = 6-DoF move; empty left grip = carry the design space; two empty grips = magnification; HSET-02 grips at span ends, holding hand's stick = 0.1 mm, free right stick = fine-tune the dimension under the ray. Mappings below build on these and are proposals (I).

**V01 Wrist-twist quick access split by intent.** Turning the off-hand wrist shows a small ring of toggles. Best: Gravity Sketch (palm down = navigation; palm up = session) [GS2]; Arkio also uses a left-wrist menu [AK1]. Why: frequent toggles without opening the palette, and "leave/save" kept apart from creation. Mapping: left palm down = View ring (Home/find part, View 1:1, Grid, Mirror plane, Section, MR/VR); left palm up = Session ring (Save, Export, Print, Screenshot, Help, Exit for HSET-01); select with right ray + trigger. With hand tracking, spawn from the wrist and freeze in world space [MG1].

**V02 Hold-flick-release tool wheel.** Best: ShapesXR toolbar (hold A/X, point, release) [SX2]; Shapelab pie wheel [SL3]. Why: tool switching by muscle memory, which the project already has. Mapping: keep right stick click; at most 8 icon slots; releasing in the centre cancels; a short tap repeats the last tool (I).

**V03 Rotating palette faces on the off-hand.** Best: Open Brush (three-face palette rotated by stick swipe) [OB1]; Blocks turns its panel to show colours [BL1]. Why: large menus without a "wall of buttons" (PLAY-01). Mapping: while the palette is visible and no grip is held, left stick left/right flips Create / Part / Assemble / Analyze / Library / Files; right ray + trigger selects. No conflict with HSET-02, which uses the stick only while a handle is held.

**V04 Controller buttons that change with what you hold.** Best: Gravity Sketch (Group appears only while holding several objects, Break while holding a group, the undo button deletes what you hold) [GS1]. Why: the right action at the point of need with no menu. Mapping: while gripping two or more parts, Y = Group; while gripping a part near a valid mate, Y = Mate/Unmate (HSET-04); show the action's icon floating over the physical button. Keep B = cancel grab. Conflict: Y is redo; redo is rarely needed mid-grab, so context wins only while holding.

**V05 Selection action bar with a leader line.** Best: ShapesXR inspector (Copy, Paste, Group, Lock, Cut, Delete, "..." overflow; a line ties the panel to its object) [SX4]. Why: verbs are always in the same place and small. Mapping: appears beside the selection, six icons maximum, ray + trigger.

**V06 The dimension label is the editor.** Best: ShapesXR Measure (grab endpoint; point at label and move the stick; click the label for a numpad) [SX5]; Gravity Sketch number pad on contextual measurements [GS9]. Why: this is exactly HSET-02 and DIM-02/04, and it is independent confirmation of that design. Mapping: grip a span-end handle for coarse moves (1 mm snap); holding-hand stick for 0.1 mm; ray on a label + right stick X to nudge; trigger on a label opens the numpad; ray on label + hold A for voice "set this to 25 mm".

**V07 Off-hand trigger as a universal precision modifier.** Best: Gravity Sketch (half-pull off-hand trigger locks an axis/plane; the edge tool uses it to enable vertex/midpoint snapping) [GS1, GS10]; ShapesXR (off-hand trigger axis-snaps rulers in the object's own axes) [SX5]; Modeler freed its support trigger as a modifier [AM6]. Why: one learned gesture adds precision everywhere; free motion stays the default. Mapping: hold left trigger while dragging a part, handle, sketch point or cut plane = constrain to the part's local axis/plane and turn on aggressive snaps (vertices, edge midpoints, hole axes, face centres); release = free.

**V08 Snap feedback you can feel and see.** Best: Arkio (controller vibrates crossing snap points) [AK1]; Gravity Sketch red snap points [GS5]; ShapesXR candidate points (S03). Why: precision without staring at numbers; supports HSET-04 "easier to mate". Mapping: light haptic tick per snap or per increment on the moving hand; a stronger pulse plus a sound when a mate engages; candidate targets glow.

**V09 Snap radius that follows magnification.** Best: Gravity Sketch edge tool (vertex snapping tightens and scales with zoom) [GS10]. Why: at high magnification small features stay pickable without grabbing neighbours. Mapping: automatic.

**V10 Cut and extrude with a held plane, a preview and a commit.** Best: Gravity Sketch edge cut (small blade near the controller, dotted preview line, click-click for precise or click-hold for freeform) [GS10]; SpaceSuit CAD sketchboard [SS1]. Why: HSET-05 asks to line up a plane with the controller, draw a profile, then push/pull to depth. Mapping: left grip holds the sketch plane at the controller tip (left trigger snaps it flush to the face under it, V07); right trigger click-click places polygon vertices, hold-drag draws freehand, circle/rectangle/polygon icons on the plane; then push/pull with a ghost body showing the depth, holding-hand stick for 0.1 mm; release commits, B cancels.

**V11 Grids, rulers and jigs as objects you place.** Best: MakeVR Pro (inch/metric grids and rulers with custom ticks, radial grids, mirror across a grid, chained jigs) [MV1]. Why: physical-feeling precision without typing; a radial grid is a bolt circle (MECH-02) and a prop/rotor layout. Mapping: Create palette icons Grid, Ruler, Radial grid; place with grip; parts and sketch points snap within the guide's volume; delete like any part.

**V12 Measurements that persist.** Best: Gravity Sketch (live readouts, snapping endpoints) [GS4]; ShapesXR (a list of rulers to hide, teleport to or delete; Direct or Ray mode on the stick) [SX5]; CADDY (measure real objects in MR) [CY1]. Why: clearance checks for screws, mounts and printer fit. Mapping: Measure on the wheel; trigger start and end; stick up/down toggles hand or ray mode; rulers stay until hidden.

**V13 Section box/plane.** Best: Gravity Sketch Section View [GS11]; VRED clipping plane [VR1]; CADDY cross-sections [CY1]. Why: check auto-generated screw holes, bores and mates inside assemblies. Mapping: View ring > Section; grab the plane with grip; holding-hand stick offsets it.

**V14 Explode an assembly by hand.** Best: CADDY explode gesture [CY1]. Why: understand and inspect mechanisms (Feature 26) without breaking mates. Mapping: with an assembly selected, hold left trigger and pull both grips apart to explode (without the modifier, two grips stay magnification); or an Explode slider on the action bar. Display only: mates and physics are unchanged (I).

**V15 Gizmo on demand.** Best: ShapesXR (B/Y toggles a gizmo, local or world, snapping step) [SX3]; Maquette gimbal, bounding-box handles and orientation tool [MQ1]; Shapelab gizmo [SL2]. Why: exact single-axis moves and rotations when free 6-DoF is too loose. Mapping: B with nothing held toggles the gizmo on the selection; trigger-drag handles; V07 modifier for step snapping.

**V16 Sweep or needle selection for dense assemblies.** Best: Maquette needle selection [MQ1]; Blocks selects by drawing a line through shapes [BL1]; Gravity Sketch box/paint select [GS3]. Why: picking screws inside a crowded robot. Mapping: in Multi-select, hold trigger and sweep the ray; everything crossed is added; trigger on empty space clears.

**V17 Two-hand world handling with a 1:1 detent and saved views.** Best: Gravity Sketch (both grips scale/rotate, named 1:1 state, Find My Sketch, Viewpoints) [GS2, GS3]; ShapesXR (hand-over-hand drag, viewpoints) [SX10]; Arkio tabletop vs 1:1 [AK3]; Medium keeps the floor grid at the feet [MD1]. Extends S04/G04. Mapping: keep the current grips; add a haptic detent when magnification crosses 1:1 (I); Home and View 1:1 on the View ring; save/recall viewpoints.

**V18 Unlimited undo, autosave and a history scrub.** Best: ShapesXR (unlimited per-session undo, everything autosaved, your own actions only in sessions) [SX6]; Gravity Sketch off-hand stick steps through history [GS1]; Arkio history mode [AK1]. Why: the confidence to experiment (reviewers single this out). Mapping: X/Y unchanged; hold X + left stick left/right scrubs a visible timeline (I); autosave each committed edit.

**V19 One-handed reel while holding.** Best: Gravity Sketch Labs (stick scales a grabbed object) [GS8]; Modeler (stick scales while moving) [AM1]. For CAD parts, uniform scaling would change real dimensions, so use the stick for **distance** instead (I). Mapping: while holding a part by ray, right stick Y reels it in/out (as HSET-06 does for the printer); dimension changes stay on handles.

**V20 Primitive families with sliders on the part.** Best: Gravity Sketch 6.7 (shape families; sliders for side counts and segments replaced setup menus) [GS9]; ShapesXR shape properties (bend, corner, chamfer) [SX4]; Maquette parametric objects [MQ1]. Extends S02. Mapping: Create shows an icon grid of families (box, cylinder, cone, tube, gear, spring, standoff ...); grip-and-draw to size; sliders and dimension handles appear on the part.

**V21 Mirror and radial symmetry shown as a plane and a count.** Best: Gravity Sketch Mirror toggle [GS2]; Modeler radial symmetry with a count [AM3]; MakeVR mirror across a grid [MV1]. Extends CAD-ADV-01. Mapping: View ring > Mirror shows the plane, grab it to move; a count stepper for radial copies (props, bolt circles).

**V22 Real-scale design in passthrough beside the real object.** Best: SpaceSuit CAD (design at real scale next to the object it must fit) [SS1]; Shapr3D 1:1 placement [S3D1]; CADDY measures physical objects [CY1]; Gravity Sketch AR review with depth occlusion [GS3, GS8]; VRED VR/MR switch [VR1]. Why: mounts for real motors and boards (PLAY-03) and printer placement. Mapping: View ring > MR; measure a real part, then design against it.

**V23 Keyboard and voice for text and numbers.** Best: Siemens (keyboard and mouse with virtual monitors) [NX1, NX2]; Shapr3D (keyboard and trackpad for full editing) [S3D3]; Modeler (headset on = VR, Esc = desktop) [AM4, AM5]. ShapesXR users found controller typing poor and asked for speech-to-text [SX12]. Mapping: keep voice (A) and the numpad; accept a paired Bluetooth keyboard in numeric and name fields (I).

**V24 Learnable controls.** Best: VRED controller-tooltip mode [VR2]; CADDY gesture overlay [CY1]; Open Brush Beginner/Advanced modes [OB1]; MakeVR per-tool mini tutorials [MV1]; Blocks five-minute tutorial [BL1]; Gravity Sketch/Open Brush swap hands by bumping controllers [GS1, OB1]; Modeler "tool hand / support hand" naming [AM1]. Mapping: Session ring > "?" shows callouts on the controller models; bump controller bottoms to swap tool and support hands; a beginner set of tools on first run.

**V25 Spatial voice notes (later).** Best: ShapesXR Holonotes (voice plus avatar motion, thrown away to delete) [SX9]; Arkio voice notes [AK1]; Workshop XR issues synced to the cloud [WX1]. Why: notes to self on a design ("this boss needs M3") and future review. Mapping: Session ring > Note, hold A to record (A is already voice).

## 4. Menu and icon design guidance

The owner wants graphical menus with icons (a gear icon for gears) and few words. Findings from the apps and Meta's guidance:

1. **Fixed hand roles.** The support hand holds menus; the tool hand points and acts (Medium, Modeler, Blocks, Open Brush, Gravity Sketch) [MD1, AM1, BL1, OB1, GS1]. Name them "tool hand" and "support hand" rather than left/right so a handedness swap changes nothing else [AM1].
2. **Few top-level choices.** Blocks shipped six tools [BL1]; Open Brush's Beginner mode shows only common tools [OB1]. Keep the quick wheel at 8 or fewer and the palette at 6 or fewer faces (Parametric VR's palette has six tabs), with deeper items one level down.
3. **Icons first, one word under each.** Show the full name and binding on hover. Maquette shipped a UI-icon library and an icon Select menu on the hand [MQ1]; VRED's home menu is an icon panel [VR1]; ShapesXR's action bar is icons with an overflow "..." [SX4].
4. **Colour by role, consistently.** Gravity Sketch colour-codes buttons: blue menu/edit, purple create, red delete/undo [GS1]. Proposed (I): blue = view/navigation, purple = create, amber = edit/dimension (matches the existing amber dimension grips), green = run/commit/print-done, red = delete/cancel. Parts-library categories get their own tint (HSET-03).
5. **Context-sensitive menus.** Show only actions valid for the selection (Modeler's Actions menu [AM3]; Gravity Sketch's Group button only while holding several objects [GS1]).
6. **Menus come to you and get out of the way.** Medium opens menus near the user and hides them when you look away [MD1]; Gravity Sketch keeps tools hidden until called [GS18]; Arkio and Open Brush let panels be pulled out/floated or docked [AK1, OB1]. The project's pin/float already matches.
7. **Session actions apart from creation.** Gravity Sketch puts Save/Export/Exit on the outward wrist, navigation on the inward one [GS2]. Exit should need a second confirmation (already implemented for HSET-01).
8. **Meta sizing and placement numbers** [MG1]: hit targets at least 48 dp (about 22 mm at touch distance), with the visible button 4–6 dp smaller; at least 12 mm between targets; about 2.5–3 degrees minimum angular size; direct-touch panels 42–46 cm away; ray panels at least 0.8 m (comfortable 0.8–3 m); avoid the 0.5–0.8 m band for mixed panels; frequent items in the lower half; keep panels level (no roll); hover state, pressed state and a short distinct sound on every selection. For hands, do not anchor a menu to a moving wrist; spawn it and fix it in the world [MG1]. Meta deprecated its own wrist buttons [MG2].
9. **Show bindings on the controller.** VRED's tooltip mode and CADDY's gesture overlay [VR2, CY1]. Float the icon of a context action over the physical button (V04).
10. **Generate menus from one tool registry** (I). VRED lets scripts add menu entries [VR1]. In Parametric VR, building the wheel, palette and MCP tool list from one registry keeps UI and AI parity (AI-MCP-02).

**Proposed icon set (I).** Icon motifs, not artwork:

| Area | Items and proposed icon |
|---|---|
| Parts library | Gears: gear. Screws/bolts: hex-head screw. Nuts/washers: hex nut. Bearings: ring of balls. Shafts/pins: rod with chamfer. Springs: coil. Brackets/mounts: L-bracket with holes. Standoffs: hex standoff. Wheels: tyre. Props: three-blade propeller. Motors: can with shaft. Servos: servo body with horn. Pistons/cylinders: cylinder with rod. Boards: chip on PCB. Cameras: lens. Sensors: emitter with arcs. Batteries: cell. |
| Create | Box, cylinder, cone and tube silhouettes; sketch: pencil on a square plane; extrude: arrow out of a face; cut: blade into a face; sweep: profile on a curve; revolve: profile around a dashed axis; text: "T" |
| Modify | Fillet: rounded corner; chamfer: bevelled corner; mirror: two halves with a dashed line; radial copy: dots on a circle; helix/thread: coil; taper: trapezoid; hole: circle with a crosshair |
| Assemble/analyse | Mate: two parts and a link; explode: parts drifting apart; section: plane through a cube; measure: caliper; physics: ball over a ramp; FEA: beam with a colour gradient; CFD: streamlines |
| Session | Save: down-arrow into a tray; export: arrow out of a box; print: 3D printer; camera acquire: camera with scan brackets; help: "?"; exit: door with an arrow |

## 5. Pain points to avoid

| Pain point | Evidence | Mitigation for Parametric VR |
|---|---|---|
| Arm fatigue ("gorilla arm") and long sessions | Gravity Sketch "physically tiring" [GS12]; mid-air CAD gestures cause fatigue [RS3]; Quest 2 battery 2–3 h [AK1] | Bring the model to the hands (world grab, V17); work at chest height; ray and stick fine-tune instead of held-out arms; seated mode; a light ring controller is one hardware answer [NX2] |
| Freeform tools without real precision | Precise construction hard in Gravity Sketch [GS12]; no constraints or parametric history [GS14]; DESIGN 2024 names precision and downstream compatibility as the gap [RS1]; an AR-CAD vs SolidWorks study calls for high-precision input [RS2] | Exact backend CAD and STEP (already); V06–V11; free motion by default, constrained with a modifier |
| Hand tracking used for precision | Meta: hands complement controllers but are not meant to replace them for high-precision creative tools [MG4]; CADDY measuring "fiddly" [CY1] | Controllers stay primary for edits; hands for viewing, grabbing and menus; forgiving targets [MG1] |
| Too many controls, unusual schemes | "Many controls to learn" [GS12]; Medium's unusual interface [MD1]; controller modelling learning curve [AK1] | One vocabulary across tools (grip move, trigger act, off-hand trigger precision); tooltips and beginner set (V24) |
| Imprecise menu selection | Medium: trigger selection less precise than a button [MD1] | Big targets with hover state and sound [MG1]; select on trigger release with a highlight |
| Menu clutter / wall of buttons | Owner PLAY-01; Blocks' six-tool success [BL1] | Wheel of 8 or fewer, six palette faces, context menus (V02–V05) |
| Typing in VR | ShapesXR users wanted speech-to-text [SX12] | Voice, numpad on labels, optional keyboard (V06, V23) |
| Lost work and dead services | Poly shutdown ended downloads [BL4]; Maquette closed without source [MQ2]; two apps delisted from Steam [MV2, MP1] | Local-first saves, open formats (STEP/STL/GLB), autosave and unlimited undo (V18), crash recovery |
| Proprietary or mesh-only export | Gravity Sketch FBX/OBJ unsuitable for SolidWorks [GS7]; ShapesXR glTF/USDZ only [SX8]; Masterpiece X GLB only [MP2] | Keep STEP plus STL/GLB; label mesh-only imports (already in G06 mapping) |
| Mode confusion (view scale vs part size; snap vs mate) | G04; Interaction references, assembly physics | 1:1 detent (V17); distinct sounds/haptics for snap vs mate (V08) |
| Standalone performance | Arkio limit about 400 k polygons on Quest [AK2]; radial symmetry slows Modeler [AM9]; Shapelab advises cable over Air Link [SL1] | Preview LODs; heavy CAD/analysis on the backend (already); frame-time checks on Quest |
| Collaboration undo surprises | ShapesXR undo covers only your own actions [SX6] | If multi-user arrives, show per-user history |
| Passthrough legibility | Vision Pro passthrough "through a filter" [S3D1] | High-contrast annotations and labels in MR; test text size in passthrough |
| Paywalls on core output | Gravity Sketch NURBS export once Pro-only [GS12]; Masterpiece X credits [MP2] | Not a product issue today; keep export free of gating |

## 6. Proposed controller map (assistant proposal, pending owner review)

| Input | Current (2026-12-06) | Proposed addition | Pattern |
|---|---|---|---|
| Right trigger | Select / act / place | Click-click vertices; hold-drag freehand in Sketch/Cut; sweep select | V10, V16 |
| Left trigger | (none documented) | Hold = precision modifier: local axis/plane constraint and aggressive snaps | V07 |
| Right grip | Grab part / dimension handle | Unchanged | — |
| Left grip | Grab part; empty = carry design space | Holds the sketch plane in Sketch/Cut | V10 |
| Both grips, empty | Magnification + yaw | Haptic detent at 1:1; with left trigger on an assembly = explode | V17, V14 |
| Right stick click | Hold-flick-release wheel | Tap = repeat last tool | V02 |
| Right stick | Fine-tune dimension under ray; printer distance | Reel a ray-held part in/out | V06, V19 |
| Left stick click | Palette show/hide | Unchanged | — |
| Left stick L/R | Holding-hand 0.1 mm while gripping a handle | With palette shown and no grip: flip palette faces; with X held: history scrub | V03, V18 |
| A (right) | Hold = voice | Ray on a label + A = voice set-this-dimension; Note when selected on the Session ring | V06, V25 |
| B (right) | Cancel/undo while holding | With nothing held: toggle gizmo | V15 |
| X / Y (left) | Undo / redo | Y while holding: context action (Group, Mate/Unmate) | V04 |
| Left wrist twist | (none) | Palm down: View ring; palm up: Session ring | V01 |
| Bump controller bottoms | (none) | Swap tool/support hands | V24 |

Check these against the HSET-02 assistant choices and the quick wheel before implementation; the left trigger and wrist twist are the only fully unused inputs found.

## 7. Questions for the owner

1. Is a wrist-twist View/Session ring (V01) wanted in addition to the palette and quick wheel?
2. Should the left trigger become the single precision modifier everywhere (V07)?
3. Are placeable grids, rulers and radial jigs (V11) wanted, or is snapping to existing geometry enough?
4. Should multi-user sessions or spatial voice notes (V25) be in scope at all? Neither reference app's collaboration was requested so far.

## Sources

Accessed 2026-12-06. Grade after each key.

**Gravity Sketch**
- GS1 D: [Controllers layout](https://help.gravitysketch.com/hc/en-us/articles/9380640515485-Controllers-Layout)
- GS2 D: [Quick access menu](https://help.gravitysketch.com/hc/en-us/articles/22600460586141-quick-access-menu)
- GS3 D: [Glossary](https://help.gravitysketch.com/hc/en-us/articles/19823735929117-gravity-sketch-glossary) (it describes the Quick Access gesture direction differently from GS2)
- GS4 D\*: [Measurement tool](https://help.gravitysketch.com/hc/en-us/articles/5912916536605-Measurement-Tool)
- GS5 D: [Snapping](https://help.gravitysketch.com/hc/en-us/articles/5912976033693-Snapping)
- GS6 D\*: [Grid](https://help.gravitysketch.com/hc/en-us/articles/5912795706397-grid)
- GS7 D\*: [Export best practices](https://help.gravitysketch.com/hc/en-us/articles/5902439321629-Export-Best-Practices), [Export settings](https://help.gravitysketch.com/hc/en-us/articles/6283438761885-Export-Settings), [Exported geometries](https://help.gravitysketch.com/hc/en-us/articles/5912598542365-Exported-Geometries)
- GS8 D: [Current Labs features](https://help.gravitysketch.com/hc/en-us/articles/27153863233693-Current-Labs-features)
- GS9 V: [Gravity Sketch 6.7](https://gravitysketch.com/blog-post/updates/gravity-sketch-6-7/)
- GS10 V: [Screen redlining beta and edge tool (6.7.1)](https://gravitysketch.com/blog-post/updates/screen-redlining-beta-and-edge-tool/)
- GS11 D\*: [April 2024 release notes (Section View)](https://help.gravitysketch.com/hc/en-us/articles/18215334501789-April-2024)
- GS12 R: [Digital Production review, Dec 2020](https://digitalproduction.com/2020/12/09/schwerelos-sketchen-in-vr/)
- GS13 R\*: [Creative Bloq review (Rift)](https://creativebloq.com/reviews/gravity-sketch-on-oculus-rift-review)
- GS14 U: [FitGap profile](https://us.fitgap.com/products/gravity-sketch) (third-party summary)
- GS15 V: [gravitysketch.com llms.txt](https://gravitysketch.com/llms.txt)
- GS18 R\*: [All3DP getting-started guide](https://all3dp.com/2/gravity-sketch-vr-3d-modeling/)

**ShapesXR**
- SX1 D: [Documentation index](https://learn.shapesxr.com/llms.txt)
- SX2 D: [Tools and Toolbar](https://learn.shapesxr.com/objects-creation/tools-and-toolbar)
- SX3 D: [Gizmo](https://learn.shapesxr.com/objects-manipulation/gizmo)
- SX4 D: [Object Inspector](https://learn.shapesxr.com/object-inspector)
- SX5 D: [Measure Tool](https://learn.shapesxr.com/objects-creation/measure-tool)
- SX6 D: [Undo/Redo](https://learn.shapesxr.com/basics/undo-redo)
- SX7 D: [Collaboration](https://learn.shapesxr.com/collaboration)
- SX8 D: [Export as 3D model](https://learn.shapesxr.com/export-and-sharing/export-as-3d-model)
- SX9 D: [Holonotes](https://learn.shapesxr.com/holonotes)
- SX10 D: [Movement/Locomotion](https://learn.shapesxr.com/basics/movement-locomotion)
- SX11 V: [Meta developer blog: Building for a New Reality: ShapesXR](https://developers.meta.com/horizon/blog/shapesxr-mixed-reality-presence-platform/)
- SX12 R\*/U: [Brown VR wiki: ShapesXR](https://www.vrwiki.cs.brown.edu/vr-modeling-software/shapesxr) and search-excerpt summaries of user feedback (the exact page for the speech-to-text request was not isolated)

**Arkio**
- AK1 R: [AEC Magazine review](https://aecmag.com/vr-mr/concept-collaboration-with-arkio-vr-review)
- AK2 R: [Road to VR, June 2021](https://www.roadtovr.com/arkio-vr-architecture-collaboration/)
- AK3 R: [UploadVR](https://uploadvr.com/arkio-architecture-artchitects-vr/)
- AK4 V: [arkio.is (Arkio 3.0)](https://www.arkio.is/)
- AK5 V: [Penn State IMEX listing](https://imex.psu.edu/project/arkio)
- AK6 V: [Meta Store listing](https://www.meta.com/experiences/arkio/2280319701979278/)

**MakeVR Pro**
- MV1 V: [Make: "MakeVR Pro adds precision 3D modeling tools" (sponsored)](https://makezine.com/article/maker-news/ready-maker-one-makevr-pro-adds-precision-3d-modeling-tools/)
- MV2 V: [Steam listing](https://store.steampowered.com/app/569180)
- MV3 U: [G2 reviews](https://www.g2.com/products/makevr-pro/reviews)
- MV4 V: [Vive blog](https://blog.vive.com/us/makevr-pro-expands-virtual-cad-space)

**Adobe Substance 3D Modeler and Medium**
- AM1 D\*: [VR shortcuts and controls](https://helpx.adobe.com/substance-3d-modeler/desktop/getting-started/controls/vr-shortcuts-and-controls.html)
- AM3 D\*: [Actions menu](https://helpx.adobe.com/substance-3d-modeler/interface/actions-menu.html)
- AM4 D\*: [VR quick start guide](https://helpx.adobe.com/substance-3d-modeler/getting-started/vr-quick-start-guide.html)
- AM5 R: [Creative Bloq review, June 2023 (syndicated)](https://www.yahoo.com/lifestyle/adobe-substance-3d-modeler-review-060032564.html)
- AM6 D\*: [v1.14 release notes](https://helpx.adobe.com/substance-3d-modeler/release-notes/v1-14-release-notes.html)
- AM7 R\*: [UploadVR: Medium becomes Substance 3D Modeler](https://uploadvr.com/adobe-substance-3d-modeler-medium/)
- AM8 D\*: [Create with primitives](https://helpx.adobe.com/substance-3d-modeler/create-with-primitives.html)
- AM9 D\*: [v0.14.1 release notes (radial symmetry known issue)](https://helpx.adobe.com/substance-3d-modeler/release-notes/2022-06-22-v0-14-1.html)
- MD1 R: [Road to VR: Oculus Medium review](https://roadtovr.com/oculus-medium-review/)
- MD2 R\*: [UploadVR: Medium review](https://uploadvr.com/medium-review-touch/)

**Shapelab**
- SL1 V: [shapelabvr.com](https://shapelabvr.com/)
- SL2 V: [Features](https://shapelabvr.com/features/)
- SL3 R\*: [CG Channel: voxel sculpting in Shapelab 2025](https://www.cgchannel.com/2025/06/leopoly-adds-voxel-sculpting-to-shapelab-2025/)
- SL5 U: [Meta Store: Shapelab Max](https://www.meta.com/experiences/shapelab-max/25089943080625464/)
- SL6 U: [Steam user review (2021)](https://steamcommunity.com/id/moralenoir/recommended/571890/)
- SL7 U: [G2 reviews](https://g2.com/products/shapelab/reviews)

**Masterpiece**
- MP1 V/U: [Steam: Masterpiece Studio Pro](https://store.steampowered.com/app/1694700)
- MP2 R: [UploadVR: Masterpiece X](https://uploadvr.com/masterpiece-x-generative-ai-quest)
- MP3 V/U: [Meta Store: Masterpiece X](https://www.meta.com/experiences/masterpiece-x/5502306219889537/)
- MP4 R\*: [iTechGuides review](https://www.itechguides.com/products/masterpiece-x/review/)

**Engineering and review tools**
- NX1 V: [Siemens Immersive Designer](https://www.siemens.com/en-us/products/designcenter/nx-cad-software/immersive-engineering-technologies/immersive-designer/)
- NX2 V: [Sony news release, Jan 2024](https://www.sony.co.jp/en/news-release/202401/24-001E/)
- NX3 R\*: [ZDNet CES 2024 demo](https://www.zdnet.com.au/article/i-got-a-rare-demo-of-sonys-new-xr-headset-at-ces-2024-and-heres-what-i-learned/)
- NX4 R\*: [Auganix hands-on](https://www.auganix.org/?p=15198)
- NX5 V: [Siemens and Sony partner page](https://www.siemens.com/en-us/partners/software/sony)
- S3D1 R: [Develop3D: Shapr3D on Vision Pro](https://develop3d.com/cad/shapr3d-a-new-perspective-on-spatial-computing/)
- S3D2 V: [Shapr3D support: Vision Pro](https://support.shapr3d.com/hc/en-us/articles/14852772513180)
- S3D3 V: [Shapr3D for visionOS](https://www.shapr3d.com/products/vision-os)
- VR1 D: [VRED xR Home Menu](https://help.autodesk.com/cloudhelp/2022/ENU/VRED/files/VR-and-VR-Setup/VRED_VR_and_VR_Setup_VR_Menu_html.html)
- VR2 D\*: [VRED using controllers](https://help.autodesk.com/cloudhelp/2022/ENU/VRED-VR-and-VR-Setup/files/VRED_VR_and_VR_Setup_Using_Controllers_html.html)
- VR3 D\*: [VRED OpenXR preferences](https://help.autodesk.com/cloudhelp/2025/ENU/VRED-Basics/files/Preferences/VRED_Preferences_ER_OpenXR_Preferences.html)
- WX1 V: [Autodesk Workshop XR](https://www.autodesk.com/products/workshop-xr/overview)
- WX2 V: [Workshop XR press release](https://adsknews.autodesk.com/en/pressrelease/autodesk-workshop-xr-immersive-design-reviews/)
- PT1 V: [Onshape blog: Vision Pro use cases](https://www.onshape.com/en/blog/apple-vision-pro-cad-app-use-cases)
- PT2 V: [PTC launches Onshape Vision](https://www.ptc.com/en/blogs/corporate/ptc-launches-onshape-vision-apple-vision-pro)
- PT3 V: [Creo AR Design Share](https://www.ptc.com/en/products/cad/creo/augmented-reality)
- PT4 V: [Apple developer news: PTC](https://developer.apple.com/news/?id=erssmso6)

**Discontinued tools**
- MQ1 D: [Microsoft Maquette overview](https://learn.microsoft.com/en-us/windows/mixed-reality/design/maquette)
- MQ2 R: [UploadVR: Microsoft halts Maquette](https://uploadvr.com/microsoft-halts-development-maquette/)
- MQ3 U: [Steam: Maquette](https://store.steampowered.com/app/967490)
- BL1 R: [Skarredghost: Google Blocks review, 2017](https://skarredghost.com/2017/07/10/google-blocks-review-3d-modeling-prototyping-made-easy/)
- BL2 V: [Google Open Source blog: Blocks is open source](https://opensource.googleblog.com/2024/07/google-blocks-is-now-open-source.html)
- BL3 R\*: [UploadVR: Open Blocks early access](https://uploadvr.com/google-blocks-open-source-rebirth-open-blocks-early-access)
- BL4 D\*: [Google Poly shutdown FAQ](https://support.google.com/poly/answer/10192635)
- BL5 R\*: [The Next Web: Blocks launch](https://thenextweb.com/news/googles-new-blocks-app-lets-anyone-create-3d-models-for-vr)
- OB1 D\*: [Open Brush tools, quick tools and menu panels](https://docs.openbrush.app/user-guide/using-the-open-brush-tools-quick-tools-and-menu-panels)
- OB2 D\*: [Open Brush tool panels](https://docs.openbrush.app/user-guide/using-the-open-brush-tools-quick-tools-and-menu-panels/tool-panels)
- OB3 R\*: [TechCrunch: Tilt Brush open-sourced](https://techcrunch.com/2021/01/26/google-open-sources-tilt-brush-vr-software-as-it-shuts-down-the-tools-internal-development)

**Newer Quest apps**
- CY1 R: [MIXED: CADDY hands-on](https://mixed-news.com/en/caddy-hands-on/)
- CY2 V: [Quest store database: CADDY](https://queststoredb.com/app/caddy/24212682218375897)
- CY3 V: [Inside Facebook Mobile podcast: CADDY](https://insidefacebookmobile.libsyn.com/64-caddy-building-the-next-generation-of-cad-software-for-mixed-reality)
- CN1 V: [Quest store database: CAD Nodes](https://queststoredb.com/app/cad-nodes/7693438587338574)
- SS1 U: [Meta community forum: SpaceSuit CAD playtest call, 9 Nov 2026](https://communityforums.atmeta.com/what-i-m-building-27/spacesuit-cad-real-parametric-cad-on-quest-3-looking-for-10-15-minute-playtests-182158)

**Guidelines and research**
- MG1 D: [Meta: Hands UI best practices](https://developers.meta.com/horizon/design/hands-ui-best-practices/)
- MG2 D: [Meta: Wrist buttons (archived, deprecated)](https://developers.meta.com/vr/design/wrist-buttons/)
- MG4 D\*: [Meta: Unity hand tracking overview](https://developers.meta.com/horizon/documentation/unity/unity-handtracking-overview/)
- RS1 R: [Kukreja et al., "A comparative study of VR CAD modelling tools for design", DESIGN 2024 (abstract only)](https://www.cambridge.org/core/journals/proceedings-of-the-design-society/article/comparative-study-of-vr-cad-modelling-tools-for-design/57C41E5365B6A7996F4BC72D5F1B38B4)
- RS2 R\*: [arXiv 2510.12146: AR-CAD vs SolidWorks](https://arxiv.org/html/2510.12146)
- RS3 R\*: [Combining gesture and voice control for mid-air manipulation of CAD (2021)](https://scitepress.org/publishedPapers/2021/101705/pdf/index.html)
