# Desktop mechanical parametric CAD survey

**Status: assistant research, 2026-12-06. Not owner decisions.** This report covers one strand of the owner's request to "research all the top CAD tools ... read their manuals ... read the reviews ... blend the best features". Other reports in this folder cover direct, surface and hobby modellers and VR tools. Recommendations here are proposals for review. They are not confirmed requirements and do not describe implemented behaviour.

**Scope:** SOLIDWORKS, Autodesk Fusion, Onshape, Autodesk Inventor, Siemens Solid Edge, PTC Creo, Siemens NX, CATIA / 3DEXPERIENCE (brief), FreeCAD and Shapr3D.

**Method:** official help centres, release notes and vendor blogs were read through web fetch and search. Independent reviews came from G2, Capterra, TrustRadius and AWS Marketplace summaries, plus vendor user forums and trade press. No software was installed, nothing was downloaded and no sign-in was used.

**Evidence labels.** `[SW4]` and similar codes point to the source list at the end. **(K)** marks the assistant's background knowledge of long-established features that was not re-verified in this session. **Vendor claim** marks marketing statements, especially AI or percentage claims, that no independent test supports.

**Verification limits:** many primary pages refused automated reading. These included help.solidworks.com (navigation shell only), G2, Capterra, autodesk.com blogs, ptc.com marketing pages, support.shapr3d.com and the FreeCAD wiki (bot protection). For those pages, search-engine extracts of the page were used, which is weaker evidence than a full read. Reddit threads could not be read directly, so vendor forums stand in for "user forum" evidence. Review sites mix old and new reviews; ratings and counts are approximate snapshots.

---

## 0. Why this matters for ParametricVR

| ParametricVR requirement | Most relevant desktop precedent (section 3 item) |
|---|---|
| HSET-02 grabbable dimension handles, thumbstick fine-tune, numpad fallback | Instant3D handles and rulers (#1), lockable direction-aware 3D dimensions (#3), Parameter Cards (#5) |
| HSET-04 collidable parts, intelligent mates, screws that add their own holes | Mate connectors (#7), magnetic/AI snap mates (#8), Hole Series + Smart Fasteners / Bolted Connection (#9), physical dynamics (#10), replicate (#11) |
| HSET-05 layered extrudes, hand-drawn paths, plane → profile → push/pull cut | Sketch-on-face from contextual suggestions (#4), AutoConstrain/predictive constraints for freehand profiles (#2), extrude drag arrow with draft (Shapr3D), direct push/pull (#13) |
| DIM-01…05 on-part dimensions, voice, units | #1, #3, #5, global variables (#16) |
| CAD-ADV-01 linked mirror | Associative mirror (Inventor 2026), symmetry recognition (#14) |
| MECH-02/03/05 hole patterns, pin-in-bore mates, drives | #7, #9, #11, #12 joint limits/drive/motion links, #17 engineering generators |
| Feature 09/20 imports, camera acquisition | Synchronous edits on dumb geometry (#13), pattern/symmetry recognition (#14), convergent mesh + B-rep (#19) |
| Feature 25 AI/MCP | #22 one toolset shared by the in-app assistant and a public MCP server |
| PLAY-06 polished menus | #4 contextual tools, #5 Parameter Cards, #6 radial/marking menus |

**Kernel note:** FreeCAD uses the OpenCascade (OCCT) kernel (K), as ParametricVR's build123d backend does. FreeCAD's long struggle with the *topological naming problem* is therefore directly relevant. Downstream features (fillets, sketches on faces) silently re-target or break when an upstream edit renumbers faces and edges [R5]. FreeCAD 1.0 shipped a mitigation algorithm but "not yet bug-free" [R1, R5]. This should shape how ParametricVR stores references (see pain point P6).

---

## 1. Per-tool profiles

### 1.1 SOLIDWORKS (Dassault Systèmes; renamed "SOLIDWORKS Design" in 2026 [SW2])

- **Core modelling:** history-based FeatureManager tree with rollback bar; full solid feature set (extrude, revolve, sweep, loft/boundary, fillet, chamfer, shell, draft, rib, Hole Wizard, cosmetic threads, patterns, mirror, multibody) (K). Fillet and Chamfer can be *pinned* to stay active for repeated use (2025 FD02) [SW2]. Reference points can be placed by numeric XYZ [SW2]. 2027 adds chord-width fillets, stamp-on-bend sheet metal and Escape out of Delete Face/Knit [SW13, sponsored].
- **Direct edit (Instant3D):** drag handles on features and sketches. Rulers appear while dragging: off the ruler the drag is free, over the ruler it snaps to ruler increments. Revolves, drafts and rotating Live Section Planes get an angular ruler. A handle turns black when the entity is constrained or unsupported. Holding Alt snaps the drag to a face [SW4]. Move/Delete Face exist for direct edits (K).
- **Sketching and constraints:** relations plus Smart Dimension, automatic relations while drawing (K). Shift while drawing a rectangle gives a square with equal-length relations (2025 SP2) [SW2]. Multi-entity relations (2027) [SW13]. LEO "sketch error analysis" (2026 FD04) [SW12].
- **Assembly / mates:**
  - Standard mates: coincident, parallel, perpendicular, tangent, concentric, lock, distance, angle. Advanced: limit, linear coupler, path, profile center, symmetric, width. Mechanical: cam-follower, gear, hinge, rack-and-pinion, screw, slot, universal joint [SW5].
  - **SmartMates with AI fastener recognition** (2025 SP3) recognises nuts, bolts and washers on insert and mates them automatically. It is on by default; hold Alt while dragging to suppress it [SW1]. In 2026 it also works for non-native files [SW2].
  - **Magnetic mates:** the Asset Publisher defines a ground plane and connection points on a part. During a drag, connection points show as purple dots joined by a purple line to the point they will snap to, and `[`/`]` cycle the candidate points [SW6].
  - **Smart Fasteners:** Toolbox fasteners auto-inserted into Hole Wizard holes, simple holes and cylindrical cuts, mated concentric + coincident, with optional washer/nut stacks, following hole patterns [SW7].
  - **Hole Series:** one assembly operation cuts matching holes *in every component crossing the hole axis* (the parts need not touch). Middle-part holes auto-size from the start hole with Close/Normal/Loose fit. Fasteners auto-size, and their length updates when washers or nuts are added [SW8].
  - **Move Component** options: *Collision Detection* (stop at collision), *Physical Dynamics* (a dragged part pushes the parts it touches according to their degrees of freedom) and *Dynamic Clearance* (live minimum distance, optional stop at a set clearance) [SW9].
  - Selective loading of large assemblies and a Performance Assistant [SW2, SW13]. Fastener Pattern Assistant (FD03 beta) offers to pattern clustered fasteners [SW12].
- **Drawings / MBD:** associative drawings and MBD/DimXpert (K). AI drawing generation from 2025 FD01; the 2027 version picks views, dimension placement and section cuts [SW2, SW13 vendor claim]. Also magnetic lines for notes and dimension breaks [SW2].
- **Simulation / CAM / other:** Simulation, Flow Simulation, Motion, Electrical and CAM add-ins (K). SOLIDWORKS Visualize replaces PhotoView 360 [SW2]. Reviewers note that simulation is not in the basic licence [SW14].
- **Data, history, collaboration:** PDM vault and the 3DEXPERIENCE cloud connection (K). Bulk background STEP import (2026) [SW2]. No native real-time co-editing (K).
- **Parameters / configurations:** configurations; design tables in embedded Excel; equations and global variables (`$VALUE@name@EQUATIONS`); equations enabled or disabled per configuration through a design-table column [SW10].
- **Standout UX:**
  - Per-environment **S-key shortcut bar** at the cursor; tapping S twice opens command search.
  - **D key** pulls the context toolbar to the cursor.
  - Up to **12 right-drag mouse gestures** [SW11].
  - A *feature filter* highlights related features in the viewport, and users can add their own command-search terms [SW2].
- **AI:** LEO and AURA "virtual companions"; 2027 "agentic workflows" chain several skills from one prompt [SW12, SW13]. These are vendor claims, and the FD03 AI items are beta. No official SOLIDWORKS MCP server was found; community COM-based projects exist [X1].
- **Reviewers praise:** ease of use, robust modelling, large community and support (G2 about 4.4–4.5 from roughly 600 reviews) [SW14]. Comparison reviewers rate its feature set and integrations above Onshape and Fusion [X2].
- **Reviewers complain:** lag and crashes on large assemblies, sometimes with data loss; high hardware requirements; licence cost and complex licence management; PDM hard to use; simulation sold separately [SW14]. Users also object to being pushed onto the 3DEXPERIENCE platform [SW15].

### 1.2 Autodesk Fusion

- **Core modelling:** one design environment with parametric (timeline) and direct modes. Switching a design to Direct mode **deletes the timeline**; "Capture Design History" restarts it with a single Base Feature [F5]. Press Pull offsets faces or edits geometry directly (K).
  - **Form (T-spline) workspace:** push and pull faces, edges and vertices "like clay". Edit Form moves, rotates and scales; Insert Point and Subdivide refine the cage. A closed form becomes a solid when finished, an open form a surface [F4].
- **Sketching:** constraints and dimensions (K). **AutoConstrain** (AI, Automate tab) aims to fully constrain a sketch and fixes small gaps, off-axis lines and near-tangent arcs [F8, vendor claim, search extract only].
- **Assembly / joints:**
  - Seven joint types: rigid, revolute, slider, cylindrical, pin-slot, planar and ball [F1, F2]. **Joint** positions the parts; **As-Built Joint** keeps parts where they are.
  - Joint origins come from snap points (vertices, edge midpoints, face centres) or are centred between two faces [F2].
  - Motion limits take min, max and a *rest* position, with per-axis Animate [F1].
  - **Motion links** couple joints by ratio. **Contact sets** stop parts on touch and are compute-heavy. **Drive Joints** sets values or uses a manipulator. **Motion Study** gives keyframed kinematics across several joints [F3].
- **Configurations:** a configuration table where each row is a variant, parameter columns, per-feature suppression columns, and configuration rules (paid tier) [F6].
- **Drawings:** associative drawings (K). Base view creation up to 30 % faster (Oct 2026) [F8, vendor claim].
- **Simulation / CAM / other:** integrated CAM, simulation, generative design, electronics and rendering (K). The free personal licence limits CAM, electronics, documentation, collaboration and file types [F11].
- **Data / collaboration:** cloud documents with automatic versions (users complain that every save creates a version) [F10].
- **AI:**
  - Autodesk Assistant (March 2026 preview) creates basic geometry, applies Extrude, Fillet, Chamfer, Hole, Shell and Split, and edits parameters. In October 2026 it began writing configuration rules from natural language [F8, vendor claim].
  - **Fusion MCP Server** turns a running desktop session into an MCP endpoint (Preferences > API). **Fusion Compute MCP** runs cloud sessions for agents (public beta) [F9].
- **Standout UX:** context-sensitive right-click **marking menu** (radial menu with flick gestures); **S-key toolbox** with command search [F7].
- **Reviewers praise:** all-in-one CAD/CAM, value, free personal tier (K; Capterra about 4.5) [F10, F11].
- **Reviewers complain:** price rises and confusion over locked renewal prices [F10]. Forum threads report crashes, broken timelines (yellow/red features), slow load and save, cloud dependence and an inconsistent UI [F10].

### 1.3 Onshape (PTC)

- **Core modelling:** browser/cloud-native; multi-part Part Studios (K). **FeatureScript** custom features are written in a Feature Studio and appear and behave like built-in features. They run sandboxed, update when their code is committed, and can be published to a public library [O6].
- **Sketching:** inference-driven sketches; numeric fields accept expressions and trig functions [O1].
- **Assembly / mates:**
  - Mates join **mate connectors**, which are local coordinate frames.
  - Mate types: fastened, revolute, slider, planar, cylindrical, pin-slot, ball, parallel, tangent, width and group [O1].
  - While mating, **implicit connectors** appear on hover at face/sketch centroids, midpoints, vertices, circle centres and virtual sharps. Shift locks the inference.
  - *Flip primary axis* and *reorient secondary axis (90° steps)* fix the orientation. Offsets and limits can be set, and Animate plays one degree of freedom once, back and forth or looped.
  - Mates solve simultaneously (order does not matter), and mate health is colour-coded [O1].
  - Mate connectors defined in a Part Studio are reusable on every instance and can be patterned with the part [O2].
  - Gear and rack-and-pinion relations are enforced in Animate [O1].
  - **Replicate** copies a seed instance onto matching hole faces or edges, but supports only one external mate per seed [O11].
  - Interference detection in Part Studios and Assemblies [O9]. Several exploded views per assembly, with explode distances that can follow configuration variables [O9].
- **Sheet metal:** folded model, flat pattern and bend table **side by side and editable at once**, with cross-highlighting and an immediate warning when the flat pattern cannot work [O8].
- **Configurations / variables:** one Configuration panel with *list* (named rows), *checkbox* (suppression) and *configuration-variable* (ranged) inputs. Variable Studios share variables across tabs [O5].
- **Simulation / other:** linear static and modal FEA on assemblies, with mates becoming connections (Professional/Enterprise plans) [O10]. CAM Studio and Render Studio (K).
- **Data / history / collaboration (its signature):**
  - Every change by every user is recorded. Versions are read-only snapshots; branching creates a workspace. Any two points in history can be compared, and merges flag feature-level conflicts [O3].
  - Simultaneous editing appears in real time, and **Follow Mode** lets one user watch a collaborator's view and dialogs. Onshape recommends at most four simultaneous editors and does not support simultaneous drawing edits [O4].
- **AI:** AI Advisor inside the CAD environment (Oct 2025), without generative design [O12]. **FeatureScript MCP Server** (Onshape Labs, Aug 2026): an agent writes, runs, inspects and repairs FeatureScript, and the result is a reusable parametric feature [O7].
- **Reviewers praise:** no data loss, unlimited history, runs on any hardware [O13].
- **Reviewers complain:** internet dependence and latency, no offline mode, large-assembly slowness, no large-assembly mode, drawing tools that need work [O13].

### 1.4 Autodesk Inventor

- **Core modelling:** history-based parametric modelling (K). Inventor 2026 modernised sheet metal with in-canvas direct manipulation, added irregular spacing for patterns and an **associative component mirror** that tracks source changes, and made files smaller [I5]. 2027 adds a Slot command [I6].
- **Assembly:** constraints and joints (K). "Place and Insert" command (2026.2) [I5]. **Content Center** standard-part library, which in 2027 can publish whole assemblies [I6].
  - **Bolted Connection Generator:** pick placement (two linear edges, concentric circular edge, or points) and hole type. The fastener list is filtered to fit, the generator proposes the next logical part (a washer after a bolt), and it inserts into every patterned hole by default [I2].
  - **Frame Generator** builds frames from Content Center profiles [I3].
- **Design Accelerator (standout):**
  - Generators: bolted connections, shafts, splines, keys, disc/linear cams, spur/bevel/worm gears, bearings, V-belts, synchronous belts, roller chains, pins and O-rings.
  - Calculators: plain bearings, power screws, press fits, tolerances/fits, welds, solder joints, hubs, beams, plates and brakes.
  - A calculation that fails turns red [I1].
- **Automation:** iLogic rules, parameters and forms [I4]; 2027 adds no-code **Codeblocks** for iLogic [I6]. Model States table with a visual diff (2026.1) [I5].
- **Simulation / CAM:** stress analysis, dynamic simulation, Nastran, Inventor CAM (K; Nastran mentioned in [I6]).
- **AI:** Autodesk Assistant inside Inventor. The **Inventor Public MCP Server** (2027.2) is a local server that lets MCP agents (the page names Cursor, Claude Code and GitHub Copilot) inspect and change the open model with *the same tools the built-in Assistant uses* [I6].
- **Standout UX:** marking menus (K, [I7]).
- **Reviewers praise:** iLogic, the large Content Center, intuitive modelling, easy parametric assemblies (Capterra 4.5/277, G2 4.4/437) [I8].
- **Reviewers complain:** crashes with large assemblies, mating that "always seems glitchy", no real-time collaboration, memory hunger, learning curve [I8].

### 1.5 Siemens Solid Edge (synchronous technology)

- **Core modelling:** synchronous (direct) and ordered (history) features in one model.
  - **Live Rules / Design Intent** infer relations to keep during an edit (concentric, parallel, tangent, coplanar, perpendicular and more advanced ones).
  - The panel is colour-coded: green means on and used, red off but would change the result, orange on with no effect. Rules can be toggled individually.
  - Practitioners stress that rules mainly *expand the face selection* rather than add stored relations [E1, E2].
  - The **Steering Wheel** is the beginner tool for moving faces [E2]. Practitioners advise keeping rounds as ordered features at the end, because fillets complicate synchronous edits [E1].
- **3D driving dimensions (PMI):**
  - Dimensions sit on the model: blue ones are free, red ones locked.
  - The edit handle shows an **arrow at the end that moves and a dot at the end that stays fixed**. Clicking either end, or which side of the value the cursor is on, sets the direction.
  - Locked dimensions can move the measured side, the origin side or both symmetrically [E3].
- **Assembly:** **Magnetic Snap Assembly** (2026, AI) creates several mates in one placement, inferring them from adjacent planar and cylindrical faces, straight and circular edges, and coordinate systems [E4].
- **Drawings:** AI Automatic Drawings that are roughly 70–80 % complete (views, dimensions, template) [E4, vendor claim].
- **Other:** sheet metal Tab and Slot, walkthrough design review [E4]; simulation, CAM Pro, generative design (K).
- **AI:** Design Copilot, a retrieval-based chat assistant in the user's language [E4].
- **Reviewers praise:** fast edits from synchronous modelling; some find the UI simple (G2 about 4.3/579) [E5].
- **Reviewers complain:** a steep learning curve, especially synchronous modelling for users from history-based CAD; slow very large assemblies; weak links to modern collaboration/PLM [E5].

### 1.6 PTC Creo

- **Core modelling:** a mature history kernel plus **Flexible Modeling**.
  - Move or edit any geometry, including imported geometry.
  - **Pattern recognition** (identical or similar, restrictable by sketch) and **symmetry recognition** (seed surface plus plane, or two seeds) turn dumb geometry into editable groups. A move or radius edit on one member *propagates* to all recognised members [C2].
  - Freestyle/Style surfacing (K). Creo+ (2024–26) added corner blends, Pattern 3D Curve and feature presets for Boolean/Split [C1].
- **Sketching:** **Predictive Constraints** (Oct 2026) [C1].
- **Assembly:** **Predictive component placement for fasteners** (Oct 2026), deactivate component, stop regeneration in progress, geometry search tool [C1].
- **MBD:** GD&T Advisor; ISO GPS 14405 modifiers; ISO 5459:2024 datums [C1].
- **Simulation / generative:** Creo Simulation Live (Ansys-powered, real-time), Creo Ansys Simulation (fatigue, random vibration, bolt preloads), Creo Flow Analysis, and generative design extended to assemblies, multiphysics and thermal [C1].
- **Collaboration:** Creo+ real-time collaboration with branches, comments and branch-specific locks [C1].
- **Failure handling:** when regeneration fails, Creo enters Resolve mode, and a Failure Diagnostics window names the failed features and why [C3].
- **AI:** Creo AI Assistant (Sep 2025); Creo Assist model analysis and file attachments (Oct 2026) [C1].
- **Reviewers praise:** modelling depth, handling of large assemblies [C4].
- **Reviewers complain:** non-intuitive UI and complex menus, a steep learning curve compared with SOLIDWORKS, some unexplained crashes [C4].

### 1.7 Siemens NX (Designcenter NX)

- **Core modelling:** **synchronous modelling** on any geometry: Move Face, Pull Face (adds topology), Replace Face, and Relate commands (make coplanar, perpendicular, fixed) [N4]. **Convergent modelling** puts facets/mesh, surfaces and solids in one model, so scan data can feed the design [N3]. Topology optimisation, lattices and implicit modelling [N1].
- **AI (most mature "predictive UI"):**
  - **Command Prediction** and **Selection Prediction**.
  - **Select Similar Faces** (with an Identical option), PMI Prediction, and bulk blends or chamfers across similar regions.
  - A natural-language **Copilot** that links straight to commands [N1, N2]. An AI sketch-time saving "up to 30 %" is a vendor claim [N3].
- **Simulation / CAM:** Simcenter integration, Performance Predictor, NX CFD Designer (2025) [N1, N2]; NX CAM (K).
- **Collaboration:** Teamcenter integration [N5].
- **Reviewers praise:** efficiency, Teamcenter integration, sheet metal, synchronous modelling [N5].
- **Reviewers complain:** "not user-friendly", complexity, a long learning curve; unpublished and high price [N5].

### 1.8 CATIA / 3DEXPERIENCE (brief)

- **Core:** hybrid Part Design and Generative Shape Design (wireframe plus surfaces), the high-end surfacing reference (K). **Knowledgeware**: rules, checks, optimisations, templates and the EKL language. Engineering Rules Capture templates and newer "generative engineering rules" produce context-aware rules during modelling [A1].
- **Cloud siblings:** SOLIDWORKS xDesign (browser parametric with subdivision, sheet metal, frames and moulds) and xShape (browser sub-D: push, pull, crease, smooth, convert to solid) [A2]. A reseller notes that sub-D edits feel hard to predict and that **axis locking** restores parametric-style control [A2].
- **Reviewers praise:** surfacing, large and complex assemblies, PLM integration [A3].
- **Reviewers complain:** resource demands, a long learning curve, tool placement and navigation, cost, crashes while saving [A3].

### 1.9 FreeCAD (open source; OCCT kernel)

- **Core modelling:** Part Design (pad, pocket, revolution, groove, loft, pipe, fillet, chamfer, draft, thickness, hole with modelled threads), Python scripting everywhere (K). 1.0 (Nov 2024) mitigated toponaming [R1]. 1.1 (Mar 2026) added **transparent previews** of additive and subtractive features, **interactive draggers** for fillet and chamfer, a Transform tool with draggers, snapping and precise input, **Clarify Selection** (makes occluding geometry transparent and lists what can be picked) and a new datum system [R2].
- **Sketching:** 1.0 brought on-view dimension entry while drawing, a context-aware Dimension tool, Offset/Scale/Rotate and constraint copy/paste [R1].
- **Assembly:** built-in Assembly workbench (Ondsel solver) with fixed, revolute, cylindrical, slider, distance, gear and belt joints; parametric exploded views and BOM [R1, R3]. 1.1 adds "Insert new part" and "Create Simulation" joint animation [R2].
- **Drawings / other:** TechDraw; FEM (CalculiX, K); CAM workbench with simulator; BIM/IFC [R1].
- **Variables:** Spreadsheet cell aliases usable in any expression; **VarSet** objects for variables (1.0) [R4].
- **Reviewers praise:** free, open, scriptable (K, [R6]).
- **Reviewers complain:** steep learning curve, dated and clunky UI, friction when switching workbenches, slowness on complex models [R6].

### 1.10 Shapr3D (iPad, Mac, Windows, visionOS; direct-parametric)

- **Core modelling:** Parasolid kernel; history-based parametric since 2024 [H1].
  - Tools: Extrude (drag the arrow or type a value, with an optional draft angle), Revolve, Sweep (twist and scale), Loft, Shell, Offset Face, Replace Face, Chamfer/Fillet, Union/Subtract, Split by curves, linear and circular patterns, Wrap & Emboss (26.30), Thread (26.210) [H2, H4, H7].
  - No dedicated Hole tool was found [H7].
- **Sketching:** constraints solved by Siemens D-Cubed 2D DCM. Auto-constraining can be toggled. Blue means under-defined and green fully defined. Only constraints valid for the current selection are offered. Dimensions are set by dragging or typing [H1].
- **Standout UX:**
  - **Adaptive UI** suggests tools from the selection: a face gives Offset Face, a profile gives Extrude, a body gives Move/Rotate [H2].
  - Tool choices are previewed on hover [H5].
  - **Parameter Cards** put a tool's essential parameters on the canvas. A second tap opens the full card, which can be dragged anywhere. Values change by scrubbing or with +/−. Tapping empty canvas confirms. Every parameter is stored in history, and the same card reopens when that history step is edited. The stated rationale: tools "each had their own logic", so one pattern means users learn it once [H3].
  - 2025 added variables and expressions, dynamic section views, point-to-point/XYZ measurement, snapping across planes, faster sketching and share-by-link [H4].
- **Assembly:** no native joints or motion; users request them. SOLIDWORKS assemblies can be imported [H7].
- **XR:** a native visionOS app. Full editing needs a keyboard and trackpad. Models are placed at 1:1 scale, and sessions can be shared, including over the local network [H5].
- **Reviewers praise:** intuitive; Pencil-native; works offline; broad format support [H6].
- **Reviewers complain:** subscription price; missing assembly tools and materials; not a documentation tool. Older reviews note that the Pencil was required and that some operations fall back to traditional-CAD interaction [H6].

---

## 2. Common features matrix

Legend: **✓** present · **P** partial, add-on, plan-limited or narrow · **✗** absent or not found · **?** not verified. Cells reflect sourced findings from section 1 where those exist and (K) background knowledge otherwise. They are not hands-on tests.

Columns: **SW** SOLIDWORKS · **Fus** Fusion · **Ons** Onshape · **Inv** Inventor · **SE** Solid Edge · **Creo** · **NX** · **CAT** CATIA/3DX · **FC** FreeCAD · **S3D** Shapr3D.

### Sketch
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| 2D sketch with geometric constraints + driving dimensions | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Auto/inferred constraints while drawing | ✓ | ✓ (+AI AutoConstrain) | ✓ | ✓ | ✓ | ✓ (+predictive) | ✓ (+AI) | ✓ | ✓ | ✓ |
| Type dimensions while drawing | ✓ | ✓ | ✓ | ✓ | ✓ | ? | ✓ | ? | ✓ | ✓ |
| Defined/under/over-defined colouring | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| 3D sketch / 3D path curves | ✓ | ✓ | P | ✓ | ✓ | ✓ | ✓ | ✓ | P | ? |

### Features
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| Extrude, revolve, sweep, loft | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Fillet, chamfer | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Shell | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Draft | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P (extrude draft) |
| Rib | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |
| Hole wizard (standard, cbore/csk/tapped) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ |
| Thread (cosmetic or modelled) | ✓ | ✓ | P | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ (2026) |
| Pattern (linear/circular/curve/sketch) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P (linear/circular) |
| Mirror | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Boolean / multibody | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |

### Direct edit, sheet metal, surfacing
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| Push/pull, move/replace/delete face (also on imports) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | P | ✓ |
| On-canvas drag handles on features | ✓ (Instant3D) | ✓ | ✓ | ✓ | ✓ (wheel) | ✓ | ✓ | ? | ✓ (1.1) | ✓ |
| Design-intent rules / pattern & symmetry recognition | P | ✗ | ✗ | ✗ | ✓ | ✓ | ✓ | ? | ✗ | ✗ |
| Direct edits recorded in history (no destructive mode switch) | ✓ | P | ✓ | ✓ | ✓ | ✓ | ✓ | ? | P | ✓ |
| Sheet metal with flat pattern | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P (add-on) | ✗ |
| NURBS surfacing | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | P |
| Sub-D / T-spline freeform | P (xShape) | ✓ | ✗ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |

### Assembly
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| Mates/joints | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ |
| Snap / auto-mate inference on placement | ✓ (Smart/Magnetic/AI) | P | P (implicit connectors) | P | ✓ (Magnetic Snap) | ✓ (predictive) | ? | ? | P | ✗ |
| Mechanical relations (gear, rack, screw, cam) | ✓ | ✓ (motion link) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P (gear/belt) | ✗ |
| Joint limits, animate/drive | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | ✗ |
| Collision/contact while dragging | ✓ | ✓ (contact sets) | ✗ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |
| Motion study / dynamics | ✓ | ✓ | P | ✓ | P | ✓ | ✓ | ✓ | P (1.1) | ✗ |
| Interference detection | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ? | ? |
| Exploded views | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ |
| BOM | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ |
| Standard-part library / toolbox | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P (add-on) | ✗ |
| Fastener automation (holes + hardware stack) | ✓ | ? | P (Replicate) | ✓ | ? | ✓ | ? | ? | ✗ | ✗ |
| Engineering generators (gears, shafts, belts) | P | P | P | ✓ | ✓ | P | P | ? | P | ✗ |
| Large-assembly mode / selective load | ✓ | P | P | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |

### Drawings, inspection, appearance
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| Associative 2D drawings | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| AI/automatic drawing creation | ✓ | P | ✗ | ? | ✓ | ? | P (PMI prediction) | ? | ✗ | ✗ |
| 3D PMI / MBD / GD&T | ✓ | P | P | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |
| Measure | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Live section planes | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Mass properties | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ? |
| Curvature / draft / zebra analysis | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | ✓ |
| Materials, appearance, rendering | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | ✓ |

### Simulation and CAM
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| Linear static FEA | ✓ (add-on) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ |
| Modal / thermal / nonlinear | ✓ | ✓ | P (modal) | ✓ | ✓ | ✓ | ✓ | ✓ | P | ✗ |
| CFD | ✓ | P | ✗ | P | ✓ | ✓ | ✓ | ✓ | P (add-on) | ✗ |
| Generative / topology optimisation | P | ✓ | ✗ | P | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |
| Integrated CAM | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | ✓ | ✗ |

### Data, collaboration, formats
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| Real-time co-editing | P | P | ✓ | ✗ | P | ✓ (Creo+) | P | P | ✗ | P |
| Full version history with branch/compare/merge | P (PDM) | P (versions) | ✓ | P (Vault) | P | P | P | P | ✗ | P |
| Works offline | ✓ | P | ✗ | ✓ | ✓ | ✓ | ✓ | P | ✓ | ✓ |
| STEP/IGES/STL/3MF/DXF exchange | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Mesh/scan + B-rep together | P | ✓ | P | P | P | P | ✓ (convergent) | P | P | ? |
| Kernel (K) | Parasolid | ShapeManager | Parasolid | ShapeManager | Parasolid | Granite | Parasolid | CGM | **OCCT** | Parasolid |

### Parameters, automation, design intent
| Feature | SW | Fus | Ons | Inv | SE | Creo | NX | CAT | FC | S3D |
|---|---|---|---|---|---|---|---|---|---|---|
| Global variables + expressions | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ (2025) |
| Configurations / family tables | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | ✗ |
| Rules / automation language | ✓ API | ✓ API + rules | ✓ FeatureScript | ✓ iLogic | ✓ API | ✓ relations | ✓ NX Open | ✓ EKL | ✓ Python | ✗ |
| Built-in AI assistant | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✗ | ✗ |
| Vendor MCP / agent interface | ✗ (community only) | ✓ | ✓ (Labs) | ✓ | ? | ? | ? | ? | ✗ | ✗ |
| History tree: rollback, reorder, suppress | ✓ | ✓ | ✓ | ✓ | ✓ (ordered) | ✓ | ✓ | ✓ | ✓ | ✓ |
| Feature-failure diagnostics | ✓ | P | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P | ? |
| Reference frames (planes, axes, mate connectors) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | P |

**Takeaway:** the "table stakes" a credible mechanical CAD tool needs are the rows that are ✓ almost everywhere:

- constrained sketches with typed dimensions;
- extrude, revolve, sweep and loft;
- fillet, chamfer, shell and draft;
- standard holes and threads, patterns and mirror, booleans;
- push/pull direct edits recorded in history;
- mates/joints with limits and gear relations;
- interference checking, exploded views and BOM;
- a standard-parts library;
- measurement and section views;
- variables, configurations, a history tree with rollback, and STEP exchange.

ParametricVR already covers part of the feature row (fillet, chamfer, taper, thread, hole, pocket, boss, profile, sweep, mirror), plus joints, gears and a parts library. Its largest gaps against this baseline:

- a constrained 2D sketch solver;
- revolve, loft, shell, draft and rib;
- general linear/circular patterns;
- an editable feature timeline with rollback and failure repair;
- interference, exploded view and BOM;
- configurations/variables;
- standards-based holes and fasteners that cut through stacks.

---

## 3. Best-of list for a VR CAD tool

Ordered by expected value to ParametricVR's confirmed goals. Each item gives what the feature does, which tool does it best, why it matters, and a one-line controller idea.

1. **Feature drag handles with snapping rulers.**
   - *What:* grab a feature's arrow or ring to change its depth, angle or position. A ruler appears; away from the ruler the drag is free, over it the drag snaps to increments; constrained handles show as locked.
   - *Best:* SOLIDWORKS Instant3D [SW4]; FreeCAD 1.1 draggers [R2]; Shapr3D extrude arrow [H2].
   - *Why:* it is HSET-02's core interaction and keeps exact values inside a direct gesture.
   - *VR:* grab the handle with grip. A ruler extrudes from the handle axis; moving the hand toward the ruler snaps to its ticks, moving away gives a free drag. The holding hand's thumbstick steps one tick.

2. **Freehand-to-constrained profile cleanup.**
   - *What:* infer horizontal/vertical, tangent, coincident and equal constraints; close tiny gaps; straighten nearly-straight lines.
   - *Best:* Fusion AutoConstrain [F8]; Creo Predictive Constraints [C1]; Shapr3D auto-constraining [H1].
   - *Why:* HSET-05 wants freehand cut profiles that become exact and editable. Raw controller strokes are noisy.
   - *VR:* draw a stroke on the aligned plane; on release it "beautifies" into lines and arcs with constraint glyphs. Tap a glyph to remove it, or tap "Raw" to keep a spline.

3. **Lockable, direction-aware 3D driving dimensions.**
   - *What:* dimensions live on the part. An arrow marks the side that moves and a dot the side that stays; flip the direction or pick symmetric; a padlock locks the value.
   - *Best:* Solid Edge PMI dimensions [E3].
   - *Why:* it answers "which face moves?", the main ambiguity in on-part editing (DIM-01/02).
   - *VR:* tap either terminator to make it the moving end, or both for symmetric. A click on the padlock icon locks the value, and locked dimensions turn red.

4. **Contextual tool suggestions from the selection.**
   - *What:* what you select decides the offered tools: face → offset or sketch-on-face, profile → extrude, body → move. Prediction ranks the next likely command.
   - *Best:* Shapr3D Adaptive UI [H2]; NX Command/Selection Prediction [N1]; SOLIDWORKS context toolbar (D key) [SW11].
   - *Why:* short menus suit VR, where every menu level costs arm travel and reading in a headset (PLAY-06).
   - *VR:* a 3–5 item ring blooms at the pointed-at face; trigger picks the top suggestion and the stick cycles the others.

5. **Parameter Cards: one consistent card for every tool.**
   - *What:* the essential parameters appear on canvas, with a full card on demand. Values are scrubbed or typed. Tapping empty space confirms. The card is stored in history and reappears when that step is edited.
   - *Best:* Shapr3D [H3].
   - *Why:* users learn one pattern for all tools; it also fixes Shapr3D's own earlier complaint that parameters were only visible in history.
   - *VR:* a card hovers beside the selection. Twist the controller to scrub a field (detent haptics). The numpad opens only when the value is tapped, which matches HSET-02.

6. **Radial (marking) menus with flick gestures and command search.**
   - *What:* a context radial menu; experts flick toward a direction without waiting for the menu to draw; a single key opens search.
   - *Best:* Fusion marking menu and S-key toolbox [F7]; SOLIDWORKS 12-direction mouse gestures and S-key bar [SW11].
   - *Why:* muscle memory replaces reading, and search or voice covers the long tail.
   - *VR:* hold B and flick the controller in one of eight directions to run a command; double-tap B for voice or text search.

7. **Mate connectors: reusable snap frames on parts.**
   - *What:* local coordinate frames on parts. Mates align frame to frame and the mate type decides the free degrees of freedom. Hover shows implicit candidates (centroids, circle centres, midpoints, vertices); Shift locks the inference; flip and 90° reorient are one click each.
   - *Best:* Onshape [O1, O2]; Fusion joint origins [F2].
   - *Why:* this is the cleanest mental model for HSET-04 and MECH-03 pin-in-bore detection. Frames defined once on library parts work in every assembly.
   - *VR:* bring two parts together and candidate frames glow; the nearest pair previews the mate as a ghost. Click the thumbstick to flip the axis, push it sideways to rotate 90°.

8. **Magnetic / AI snap assembly.**
   - *What:* dragging a part near another previews and applies several mates at once (concentric + coincident and so on), inferred from adjacent faces and edges. Fasteners are recognised and mated on insert.
   - *Best:* Solid Edge Magnetic Snap Assembly [E4]; SOLIDWORKS magnetic mates and SmartMates with AI fastener recognition [SW1, SW6].
   - *Why:* HSET-04 asks that "mates are fixed in an intelligent way". A preview line before release builds trust.
   - *VR:* while carrying a part, a line joins the two snap points and the mate glyphs float between them. Release to accept; hold the side grip while releasing (SOLIDWORKS uses Alt) to place without mates.

9. **Fasteners that make their own holes through the stack.**
   - *What:* place one fastener, and matching clearance or tapped holes are cut in every part crossing its axis. Holes auto-size by fit class (close/normal/loose). The washer/nut stack is added, the length updates, and the fastener repeats on patterned holes.
   - *Best:* SOLIDWORKS Hole Series + Smart Fasteners [SW7, SW8]; Inventor Bolted Connection Generator [I2].
   - *Why:* it is literally HSET-04 ("placing a screw adds the holes automatically").
   - *VR:* pick an M3 screw from the palette and point at a face. A ghost axis shows every part it will pierce, with a fit chip; trigger to commit. Holes and nut appear, and the length rounds to a stock size.

10. **Physical dynamics while dragging, with collision stop and live clearance.**
    - *What:* a dragged part pushes the parts it touches according to their degrees of freedom; optional stop at contact; live minimum-clearance readout.
    - *Best:* SOLIDWORKS Physical Dynamics, Collision Detection and Dynamic Clearance [SW9]; Fusion contact sets [F3].
    - *Why:* HSET-04 "parts are collidable"; it also makes mechanisms tangible in VR.
    - *VR:* already natural with PhysX. Add a "stop at contact" toggle and a floating clearance readout between the held part and its nearest neighbour.

11. **Replicate a seeded component onto matching holes.**
    - *What:* place one bolt, then copy it with its mate onto all matching hole faces.
    - *Best:* Onshape Replicate [O11]; Inventor inserting into every patterned hole [I2].
    - *Why:* chassis, quad-arm and board-standoff mounts repeat fasteners (MECH-02). Avoid Onshape's one-mate limit, which users hit with stacked hardware [O11].
    - *VR:* after placing one fastener, a "fill similar" chip lights every matching hole; sweep the controller to include or exclude them.

12. **Joint limits, drive, motion links and motion study.**
    - *What:* min, max and rest limits; drive a joint by value or manipulator; couple joints by ratio; keyframed studies over several joints.
    - *Best:* Fusion [F1, F3]; Onshape Animate (single, reciprocate, loop) [O1]; SOLIDWORKS mechanical mates [SW5].
    - *Why:* MECH-05 drives and the reference mechanisms need fast "does it move right?" checks before full physics.
    - *VR:* grab a joint's ring handle and turn it; limits show as coloured arcs. Draw a line between two joints to link them and say the ratio.

13. **Synchronous push/pull on any geometry, guided by design-intent rules.**
    - *What:* move, offset or replace faces on native or imported solids. Rules (concentric, coplanar, parallel, tangent, symmetric) automatically bring related faces along and can be toggled; colours show which rules are acting.
    - *Best:* Solid Edge Live Rules [E1, E2]; NX synchronous modelling [N4]; Creo Flexible Modeling [C2].
    - *Why:* VR users will grab faces, not edit history. It also makes imported STEP and supplier parts editable (Feature 09).
    - *VR:* grab a face to push or pull it. Faces the rules will carry glow, and a small chip row (◎ ═ ∥ ⌒ ⟷) on the wrist toggles each rule.

14. **Pattern and symmetry recognition on "dumb" geometry, plus Select Similar.**
    - *What:* select one hole and similar or identical holes are found; edit one and all of them update. Symmetry is recognised about a plane.
    - *Best:* Creo Flexible Modeling [C2]; NX Select Similar Faces / Identical [N1].
    - *Why:* imported and scanned parts arrive without history; this restores editable intent and supports linked symmetry (CAD-ADV-01).
    - *VR:* point at a hole and hold the trigger; similar holes light up in a ripple. Release to select them all and edit the shared diameter on one dimension.

15. **Simultaneous sheet metal: folded, flat and bend table at once.**
    - *What:* three live views with cross-highlighting, edited in any of them, with an immediate warning when the flat pattern cannot be made.
    - *Best:* Onshape [O8].
    - *Why:* useful for chassis and brackets (laser-cut or bent printed parts). In VR, the flat pattern can lie on a virtual table.
    - *VR:* the flat blank lies on the bench beside the folded part; drag a bend line on the flat and the folded part re-folds live.

16. **Shared variables, configurations and a variant switcher.**
    - *What:* named variables with expressions used across parts; configurations as list rows, checkboxes (suppression) or ranged variables; design-table style variants.
    - *Best:* Onshape configuration inputs and Variable Studio [O5]; SOLIDWORKS design tables [SW10]; Fusion configuration table [F6].
    - *Why:* parts-library variants (screw lengths, motor sizes; HSET-03), voice edits of one variable (DIM-03), and mechanism families.
    - *VR:* a variant strip of thumbnails on the part's card; swipe to switch. Saying "set wall thickness to 2 mm" updates every feature that uses the variable.

17. **Engineering generators with built-in calculation checks.**
    - *What:* make gears, shafts, belts, chains, keys and pins from engineering inputs; checks turn red when the design fails.
    - *Best:* Inventor Design Accelerator [I1].
    - *Why:* MECH work (gear trains, belt drives, shafts) needs correct geometry *and* validity. ParametricVR already has `gearing.py`, which could grow into this.
    - *VR:* pick two shafts, choose "gear pair" and say "3 to 1". The module and tooth count auto-fit the centre distance, and a red badge appears if tooth stress is exceeded.

18. **Timeline with rollback, edit-in-place and failure diagnostics.**
    - *What:* an ordered history that can be rolled back, reordered and suppressed. Failed features are flagged, with diagnostics and a repair mode.
    - *Best:* Creo Resolve mode and Failure Diagnostics [C3]; Fusion timeline [F5]; SOLIDWORKS rollback bar (K).
    - *Why:* ParametricVR's 24-step workspace undo is not a feature history. OCCT renumbering will break references (pain point P6), so users need to *see and fix* failures.
    - *VR:* a timeline rail under the part with one bead per feature; scrub to roll back. A red bead explains the failure ("edge lost after Pocket 2") and offers to re-pick the edge.

19. **Convergent mesh + B-rep modelling.**
    - *What:* use facets/scans together with solids, adding exact features to mesh bodies.
    - *Best:* NX [N3]; SOLIDWORKS 2027 point-cloud import [SW13].
    - *Why:* camera acquisition (Feature 20) and STL imports produce meshes; users want to drill a hole in a scanned bracket without full reverse engineering.
    - *VR:* a scanned part accepts holes, bosses and cuts from the normal tools; exact features show as crisp, mesh as soft-shaded.

20. **Real-time ("live") simulation feedback while editing.**
    - *What:* stress colours update continuously as geometry changes.
    - *Best:* Creo Simulation Live (Ansys-powered) [C1]; NX Performance Predictor [N1].
    - *Why:* ParametricVR has FEA (Feature 18). Live feedback during a handle drag is the VR-native way to use it.
    - *VR:* while dragging a rib's thickness handle, a coarse stress heat map updates on the part, and the full solve runs on release.

21. **Live section planes and measuring.**
    - *What:* a draggable cutting plane, rotated with a triad and an angular ruler; point-to-point and XYZ measurement.
    - *Best:* SOLIDWORKS Live Section Planes [SW4]; Shapr3D dynamic section views and measurement [H4].
    - *Why:* the inside of an assembly is otherwise hard to see in VR, and measurement checks fit.
    - *VR:* pull a "glass sheet" out of the palette and hold it with two hands to cut the model; a tape between the two controller tips reads distance.

22. **Full version history with branch, compare and Follow Mode.**
    - *What:* every change recorded; named versions; branch and merge; compare any two points; watch a collaborator's view.
    - *Best:* Onshape [O3, O4].
    - *Why:* VR sessions are experimental, so cheap branching invites play. A ghost overlay comparison suits 3D, and Follow Mode suits co-presence.
    - *VR:* "Compare to version…" ghosts the old geometry in blue and the new in orange. Following a collaborator shows their head and ray, so you can stand where they stand.

23. **One toolset shared by the in-app assistant and an external MCP server.**
    - *What:* the built-in assistant and external agents call the *same* typed tools on the open model. Custom features can be generated in a sandboxed language.
    - *Best:* Inventor Public MCP Server [I6]; Fusion MCP and Compute MCP [F9]; Onshape FeatureScript MCP [O7].
    - *Why:* this is the same architecture as AI-MCP-01/02. The vendors' choice to sandbox generated features rather than run arbitrary code supports AI-MCP-04.
    - *VR:* voice commands go to the same tools an external agent uses, and every AI action previews as a ghost with Accept/Undo.

24. **T-spline / sub-D freeform with axis locking and conversion to solid.**
    - *What:* cage-based freeform editing; finish to a solid that works with normal features; axis locks for control.
    - *Best:* Fusion Form [F4]; xShape [A2].
    - *Why:* ShapesXR/Gravity Sketch-style shaping (covered in the VR survey) needs a route into exact CAD.
    - *VR:* edit the cage with both hands, then "Make solid", after which normal holes and fillets apply.

---

## 4. Pain points to avoid (from reviews and forums)

| # | Pain point | Evidence | Design response for ParametricVR |
|---|---|---|---|
| P1 | Crashes and lag on large assemblies, sometimes losing work | SOLIDWORKS [SW14], Inventor [I8], Fusion [F10], Creo [C4] | Journal every operation for crash recovery; budget frame time and simplify far parts; keep heavy rebuilds off the headset (backend), and never block the render thread on a rebuild. |
| P2 | Steep learning curve, complex and non-intuitive menus | Creo [C4], NX [N5], CATIA [A3], FreeCAD [R6], Solid Edge [E5] | Progressive disclosure: contextual suggestions (#4), one card pattern (#5), flick menus (#6); a few "golden path" tools before expert tools. |
| P3 | Inconsistent UI between tools or workbenches | FreeCAD workbench switching [R6]; Fusion "cluttered, inconsistent" [F10, X3]; Shapr3D's stated reason for Parameter Cards [H3] | One interaction grammar for every tool (select → ring → card → handles → confirm), with no mode-switching "workbenches". |
| P4 | Hidden parameters (only visible in a history panel) | Shapr3D before Parameter Cards [H3] | Every editable value is reachable from the part: on-part dimension or card, never history-only. |
| P5 | Unclear direct-edit behaviour: which faces follow, which side moves | Solid Edge synchronous confusing for history users [E5]; Live Rules guidance [E1]; NX Move Face behaviour described differently by sources [N4] | Show the outcome before release: glow carried faces, arrow/dot dimension ends (#3), ghost preview. |
| P6 | Broken references and timelines when upstream geometry changes (topological naming) | FreeCAD (OCCT, same as ParametricVR) [R1, R5]; Fusion yellow/red timeline features [F10] | Reference datum frames and named features rather than raw face/edge indices; attach sketches to datum planes or mate connectors [R5]. Re-resolve references by geometric signature and surface failures with a one-tap re-pick (#18). |
| P7 | Destructive mode switches | Fusion: switching to direct modelling deletes the timeline [F5] | Record direct edits as features; never discard history silently. |
| P8 | Glitchy, laborious mating | Inventor reviewer [I8]; Onshape Replicate one-mate limit [O11] | Snap with a preview (#7, #8), clear DOF glyphs, replication that handles hardware stacks. |
| P9 | Cloud and connectivity dependence, latency, no offline mode | Onshape [O13]; Fusion cloud complaints [F10] | Stay local-first on Quest/LAN; work offline with templates; sync later. |
| P10 | Slow save/load and version spam | Fusion "new version every save", slow load/save [F10] | Automatic micro-versions collapsed under named versions; incremental saves. |
| P11 | Cost, paywalled modules, licence friction, forced platform moves | SOLIDWORKS licence and platform push [SW14, SW15]; Fusion price changes and personal-tier limits [F10, F11]; NX price [N5]; Shapr3D subscription [H6] | Do not split core modelling, analysis or export into upsells; keep open export (STEP/STL/3MF) so users own their data. |
| P12 | Heavy hardware requirements | SOLIDWORKS [SW14]; CATIA [A3]; Inventor memory [I8] | Headset renders simplified previews (GLB) while the backend keeps exact B-rep, as now; level of detail for big assemblies. |
| P13 | Interaction that falls back to desktop idioms for some tasks | Shapr3D older reviews: some operations "more akin to a traditional CAD system"; Vision Pro needs keyboard and trackpad for full editing [H5, H6] | Every operation completes with controllers and voice; keyboard optional. |
| P14 | Unpredictable freeform edits | xShape sub-D [A2] | Axis and plane locks and symmetry by default in freeform modes. |
| P15 | Weak collaboration in desktop tools | Inventor "no real-time collaboration" [I8]; Solid Edge PLM integration [E5] | Plan for shared sessions and Follow Mode early (#22), even if delivery is later. |
| P16 | AI features oversold or unstable | SOLIDWORKS FD03 AI items in beta and subject to removal [SW12]; vendor % claims [E4, N3] | AI actions must preview, be undoable and report errors explicitly (AI-MCP-03). Measure claims rather than market them. |

---

## 5. What was and was not verified

- **Read in full (fetched):**
  - Onshape help on mates, mate connectors, and versions and history.
  - Fusion help on As-Built Joint.
  - Inventor help on Design Accelerator and the 2027.2 AI enhancements (MCP).
  - The Creo+ release notes (first 100 k characters), the NX AI blog, Solid Edge synchronous/Live Rules and 2026 AI blogs.
  - FreeCAD 1.0 release news; Shapr3D constraints, Parameter Cards, the 2025 recap and the Vision Pro announcement.
  - The SOLIDWORKS 2026 "20 top enhancements" blog, the sponsored SOLIDWORKS 2027 overview, the Onshape FeatureScript MCP blog, and Develop3D on Shapr3D.
- **Search-engine extracts only** (the page blocked automated reading):
  - All help.solidworks.com topics (Instant3D, mates, magnetic mates, Smart Fasteners, Hole Series, Physical Dynamics, design tables, mouse gestures).
  - G2, Capterra and TrustRadius review summaries; autodesk.com blogs (AutoConstrain, Assistant, October 2026 update).
  - FreeCAD wiki pages (Assembly, VarSet, spreadsheets, toponaming) and support.shapr3d.com articles.
- **Not verified:**
  - Matrix cells marked (K) or "?".
  - Exact current menu names (several help pages were from older releases, 2017–2022).
  - Any performance, AI-quality or percentage claim.
  - Reddit threads (not readable).
  - Hands-on behaviour of any product. No product was run.
- **Currency:** checked against releases up to SOLIDWORKS 2026 FD04 and the 2027 preview, Fusion October 2026, Inventor 2027.2 (Nov 2026), Creo+ October 2026, NX December 2025, Solid Edge 2026, FreeCAD 1.1 (Mar 2026) and Shapr3D 26.x.

---

## Sources

**SOLIDWORKS**
- **SW1** SmartMates with AI Fastener Recognition (2025 SP3) — https://help.solidworks.com/2025/English/WhatsNew/c_wn2025_assembly_smartmates_ai.htm
- **SW2** 20 Top Evolutionary Enhancements in SOLIDWORKS 2026 — https://blogs.solidworks.com/products/solidworks/20-top-evolutionary-enhancements-in-solidworks-2026
- **SW3** Dassault Systèmes announces SOLIDWORKS 2026 — https://www.3ds.com/newsroom/media-alerts/dassault-systemes-announces-solidworks-2026-ai-powered-design-and-collaboration-generative-economy
- **SW4** Instant3D Rulers — https://help.solidworks.com/2017/English/SolidWorks/sldworks/c_instant3d_rulers.htm
- **SW5** Types of Mates — https://help.solidworks.com/2021/english/SolidWorks/sldworks/r_Types_of_Mates_SWassy.htm ; GoEngineer, Introduction to SOLIDWORKS Mates — https://www.goengineer.com/en-us/blog/introduction-to-solidworks-mates
- **SW6** Magnetic Mates — https://help.solidworks.com/2021/english/SolidWorks/sldworks/c_magnetic_mates_intro.htm ; GoEngineer — https://www.goengineer.com/en-us/blog/solidworks-magnetic-mates-explained ; SOLIDWORKS blog — https://blogs.solidworks.com/tech/2019/03/assemble-components-in-a-flash-with-magnetic-mates.html
- **SW7** Smart Fasteners Overview — https://help.solidworks.com/2017/English/SolidWorks/sldworks/c_Smart_Fasteners_Overview.htm
- **SW8** Hole Series Overview — https://help.solidworks.com/2025/English/SolidWorks/Sldworks/c_Hole_Series_Folder.htm ; Hole Series Smart Fasteners PropertyManager — https://help.solidworks.com/2025/English/SolidWorks/Sldworks/r_hole_series_smart_fastener_pm.htm
- **SW9** Physical Dynamics — https://help.solidworks.com/2020/english/SolidWorks/sldworks/t_Physical_Dynamics_SWassy.htm ; Collision Detection — https://help.solidworks.com/2018/English/SolidWorks/sldworks/t_Collision_Detection_SWassy.htm ; Dynamic Clearance — https://help.solidworks.com/2018/English/SolidWorks/sldworks/t_Dynamic_Clearance_SWassy.htm
- **SW10** Design Table Configurations — https://help.solidworks.com/2025/English/SolidWorks/Sldworks/c_Design_Table_Configurations.htm ; Design Tables and Equations — https://help.solidworks.com/2018/English/SolidWorks/Sldworks/c_equations_and_design_tables.htm
- **SW11** Mouse Gestures — https://help.solidworks.com/2023/english/SolidWorks/sldworks/c_mouse_sestures.htm ; Shortcut Bar (S key) — https://blogs.solidworks.com/products/solidworks/technical-tip-the-shortcut-bar-s-key
- **SW12** What's New in SOLIDWORKS AI R2026x FD03 — https://blogs.solidworks.com/products/solidworks/whats-new-in-solidworks-ai-r2026x-fd03 ; SOLIDWORKS Design FD04 — https://www.solidworks.com/product/solidworks-design/software-embed
- **SW13** What's new in SOLIDWORKS 2027 (Develop3D, sponsored) — https://develop3d.com/sponsored/whats-new-in-solidworks-2027/
- **SW14** G2 SOLIDWORKS reviews — https://www.g2.com/products/solidworks/reviews ; Capterra SolidWorks Premium reviews — https://www.capterra.com/p/93121/SolidWorks-Premium/reviews/
- **SW15** SOLIDWORKS forum, frustrations with 3DEXPERIENCE — https://forum.solidworks.com/forum-solidworks/7l9K6_RJSnSbO5_dwmYjqA/a-list-of-frustrations-with-the-3dexperience-3dx-platform-from-a-solidworks-user-perspective ; Beyond PLM — https://beyondplm.com/2025/01/30/how-to-make-solidworks-users-happy-again/

**Autodesk Fusion**
- **F1** Create an as-built joint — https://help.autodesk.com/cloudhelp/ENU/Fusion-Assemble/files/ASM-CREATE-AS-BUILT-JOINT.htm
- **F2** Joint Origin reference — https://help.autodesk.com/cloudhelp/ENU/Fusion-Assemble/files/GUID-DF48D1FE-01AF-473E-B1D9-C634EFC4C053.htm ; Joint types — https://help.autodesk.com/cloudhelp/ENU/Fusion-Assemble/files/GUID-8818AE31-958A-4A59-989B-9875A174C67A.htm
- **F3** Contact sets — https://help.autodesk.com/cloudhelp/ENU/Fusion-Assemble/files/ASM-CONTACT-SETS.htm ; Motion studies — https://help.autodesk.com/cloudhelp/ENU/Fusion-Assemble/files/GUID-1B0EEBBF-3923-47E3-BB58-E5955D9EA738.htm ; Joint motion limits — https://help.autodesk.com/cloudhelp/ENU/Fusion-Assemble/files/GUID-543C82D9-F1E8-42B3-9C34-31BB108AFAA3.htm ; Create realistic motion — https://www.autodesk.com/learn/ondemand/tutorial/create-realistic-motion-in-assemblies
- **F4** Form overview — https://help.autodesk.com/cloudhelp/ENU/Fusion-Sculpt/files/GUID-39A52CE7-F03B-43D4-AE06-4F6B84121CD1.htm ; Edit Form — https://help.autodesk.com/cloudhelp/ENU/Fusion-Sculpt/files/FRM-MODIFY-EDIT-FORM.htm
- **F5** Modeling modes — https://help.autodesk.com/cloudhelp/ENU/Fusion-Designs/files/ASM-DESIGN-MODELING-MODES.htm ; Use the Timeline — https://help.autodesk.com/cloudhelp/ENU/Fusion-Designs/files/ASM-USE-TIMELINE.htm
- **F6** Configuration Table — https://help.autodesk.com/cloudhelp/ENU/Fusion-Configurations/files/CFG-CONFIGURATIONS.htm ; Suppression — https://help.autodesk.com/cloudhelp/ENU/Fusion-Configurations/files/CFG-SUPPRESSION.htm
- **F7** Marking menu reference — https://help.autodesk.com/cloudhelp/ENU/Fusion-GetStarted/files/GUID-6514ABC1-CB75-4F0B-AB0E-316FAD36BA93.htm
- **F8** Fusion Year in Review 2025 — https://www.autodesk.com/products/fusion-360/blog/autodesk-fusion-year-in-review-2025/ ; October 2026 update — https://autodesk.com/products/fusion-360/blog/october-2026-major-product-update-whats-new ; Autodesk Assistant — https://www.autodesk.com/products/fusion-360/blog/autodesk-assistant-enters-a-new-era/ (search extracts only)
- **F9** Fusion MCPs Overview — https://help.autodesk.com/cloudhelp/ENU/Fusion-MCP/files/FMCP-OVERVIEW.htm ; Fusion Compute MCP — https://help.autodesk.com/cloudhelp/ENU/ADSKMCP-FusionComputeMcp/files/ADSKMCP_FusionComputeMcp_autodesk_fusion_compute_mcp_html.html
- **F10** Price increase thread — https://forums.autodesk.com/t5/fusion-design-validate-document/projected-price-increase/td-p/12375961 ; Long list of bugs/issues — https://forums.autodesk.com/t5/fusion-support-forum/long-list-of-bugs-issues/m-p/13165808 ; Slow load and save — https://forums.autodesk.com/t5/fusion-support/unacceptably-slow-load-and-save-times/td-p/11541418 ; Capterra Fusion pricing/reviews — https://www.capterra.com/p/178416/Fusion-360/pricing/
- **F11** Fusion for Personal Use vs Fusion — https://www.autodesk.com/products/fusion-360/blog/fusion-for-personal-use-vs-autodesk-fusion/

**Onshape**
- **O1** Mates — https://cad.onshape.com/help/Content/Assembly/mates.htm
- **O2** Mate Connector (Part Studio) — https://cad.onshape.com/help/Content/PartStudio/mate_connector.htm
- **O3** Versions and history — https://cad.onshape.com/help/Content/Document/versions_and_history.htm ; Branching and merging — https://onshape.com/en/features/branch-merge-cad
- **O4** Collaboration — https://cad.onshape.com/help/Content/Collaboration/collaboration.htm ; Follow Mode — https://cad.onshape.com/help/Content/follow_mode.htm
- **O5** Configurations — https://cad.onshape.com/help/Content/PartStudio/configurations.htm ; Variable Studio configurations — https://cad.onshape.com/help/Content/VariableStudio/variable_studio_configurations.htm ; Variable Studio guidelines — https://www.onshape.com/en/resource-center/tech-tips/guidelines-for-variable-studio-automatic-insert
- **O6** Add Custom Features — https://cad.onshape.com/help/Content/PartStudio/add_custom_features.htm ; FeatureScript — https://www.onshape.com/featurescript
- **O7** FeatureScript MCP Server — https://www.onshape.com/en/blog/featurescript-mcp-server-enables-text-code-cad
- **O8** Inside cloud-based simultaneous sheet metal — https://www.onshape.com/en/resource-center/tech-tips/inside-cloud-based-simultaneous-sheet-metal ; A modern approach to sheet metal — https://www.onshape.com/en/blog/a-modern-approach-to-sheet-metal-design
- **O9** Interference detection — https://cad.onshape.com/help/Content/View/interference_detection.htm ; Exploded views — https://www.onshape.com/en/blog/why-onshapes-exploded-views-top-all-else-in-cad
- **O10** Simulation — https://cad.onshape.com/help/Content/simulation.htm ; Modal simulation — https://cad.onshape.com/help/Content/modal_simulation.htm
- **O11** Replicate — https://cad.onshape.com/help/Content/Assembly/replicate.htm ; Forum, replicate assemblies — https://forum.onshape.com/discussion/10456/replicate-assemblies
- **O12** AI Advisor embedded (Digital Engineering 24/7) — https://www.digitalengineering247.com/article/onshape-ai-advisor-now-embedded-directly-in-the-design-environment ; AI Advisor guide — https://www.onshape.com/en/blog/ai-advisor-guide-cad-pdm
- **O13** G2 Onshape reviews — https://www.g2.com/products/onshape/reviews ; Capterra — https://www.capterra.com/p/164681/Onshape/reviews/ ; AWS Marketplace reviews — https://aws.amazon.com/marketplace/reviews/reviews-list/prodview-gfo3byzfcm43o?page=1

**Autodesk Inventor**
- **I1** About Design Accelerator — https://help.autodesk.com/cloudhelp/2020/ENU/Inventor-Help/files/GUID-24104648-BE41-49C7-9DD0-1AF2BAFC102E.htm
- **I2** To Create and Insert Bolted Connections — https://help.autodesk.com/cloudhelp/2026/ENU/Inventor-Help/files/GUID-6E1D4624-B605-4AB1-9DBA-E981495B4933.htm
- **I3** Frame Generator overview — https://help.autodesk.com/cloudhelp/2026/ENU/Inventor-Help/files/GUID-953F560A-C2D3-4031-8348-762054C7C779.htm
- **I4** What is iLogic — https://www.autodesk.com/blogs/design-and-manufacturing/what-is-ilogic-in-autodesk-inventor/
- **I5** What's New in Inventor 2026 — https://help.autodesk.com/cloudhelp/2026/ENU/Inventor-WhatsNew/files/INV-What-s-New-in-Inventor-2026.htm ; Inventor 2026 What's New blog — https://www.autodesk.com/blogs/design-and-manufacturing/autodesk-inventor-2026-whats-new/ ; Inventor 2026.2 — https://www.autodesk.com/blogs/design-and-manufacturing/inventor-2026-2-whats-new/
- **I6** Inventor 2027 What's New — https://www.autodesk.com/blogs/design-and-manufacturing/autodesk-inventor-2027-whats-new/ ; 2027.2 AI Enhancements — https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-WhatsNew/files/INV2027-2-AI-ENHANCEMENTS.htm ; Monoist — https://monoist.itmedia.co.jp/mn/articles/2604/23/news018.html
- **I7** About Marking Menus (Inventor 2026) — https://help.autodesk.com/cloudhelp/2026/ENU/Inventor-Help/files/GUID-4B081B74-45EA-451E-84BE-9FFE0E2ACAE3.htm
- **I8** Capterra Inventor reviews — https://capterra.com/p/236745/Inventor/reviews/ ; G2 — https://www.g2.com/products/inventor/reviews ; TrustRadius — https://www.trustradius.com/products/autodesk-inventor/reviews

**Siemens Solid Edge**
- **E1** Synchronous technology and Live Rules — https://blogs.sw.siemens.com/solidedge/synchronous-technology-and-live-rules/
- **E2** ST8 Design Intent and Live Rules — https://blogs.sw.siemens.com/solidedge/st8-design-intent-and-live-rules/ ; Best way to use synchronous technology — https://blogs.sw.siemens.com/solidedge/what-is-the-best-way-to-use-synchronous-technology/
- **E3** Solid Edge help (mirror), PMI dimensions — https://soliddna.com/SEHelp/ST6/EN/pmi/pmidnab1a.htm ; PMIEditDirectionConstants API — https://docs.plm.automation.siemens.com/docs/se/108/api/SolidEdgeConstants~PMIEditDirectionConstants.html
- **E4** Designcenter Solid Edge 2026 artificial intelligence — https://blogs.sw.siemens.com/solidedge/designcenter-solid-edge-2026-artificial-intelligence/ ; Designcenter Solid Edge 2026 — https://blogs.sw.siemens.com/solidedge/designcenter-solid-edge-2026/
- **E5** G2 Solid Edge reviews — https://www.g2.com/products/solid-edge/reviews ; Capterra — https://www.capterra.com/p/179964/Solid-Edge/reviews/

**PTC Creo**
- **C1** What's New: Creo+ — https://support.ptc.com/help/creo/creo_plus/usascii/whats_new.html
- **C2** About the Symmetry Recognition Feature — https://support.ptc.com/help/creo/creo_plus/usascii/part_modeling/flexible_modeling/about_symmetry_recognition_feature.html ; Working with Patterns tutorial — https://support.ptc.com/help/creo/creo_pma/usascii/tutorials_pma/Patterns_tut.html ; Move feature UI — https://support.ptc.com/help/creo/creo_pma/usascii/part_modeling/flexible_modeling/about_flex_mdl_move_feature_ui.html
- **C3** About Resolving Failures in Regeneration — https://support.ptc.com/help/creo/creo_pma/r9.0/usascii/fundamentals/fundamentals/About_Resolving_Failures_in_Regeneration.html
- **C4** Capterra Creo reviews — https://www.capterra.com/p/164678/Creo/reviews/ ; TrustRadius — https://www.trustradius.com/products/ptc-creo/reviews

**Siemens NX**
- **N1** What's new in NX, AI-enabled design part 2 — https://blogs.sw.siemens.com/nx-design/whats-new-in-nx-ai-enabled-design-part-2/
- **N2** AI-enabled design, December 2025 release — https://blogs.sw.siemens.com/designcenter/ai-enabled-design-whats-new-in-designcenter-nx-december-2025-release/ ; June 2025 release — https://blogs.sw.siemens.com/nx-design/whats-new-june-2025-nx-x-essentials/
- **N3** Convergent modeling interview — https://blogs.sw.siemens.com/nx-design/video-interview-whats-new-to-convergent-modeling/ ; GfxSpeak — https://gfxspeak.com/newswatch/processors-incorporates-paradigms/
- **N4** Designcenter NX synchronous modeling — https://blogs.sw.siemens.com/designcenter/designcenternx-synchronous-modeling/ ; TU Darmstadt CAD tutorial ch. 8 — https://www.iim.maschinenbau.tu-darmstadt.de/CAD-Tutorial/8_synchronous_modeling/index.en.html
- **N5** G2 Designcenter NX reviews — https://www.g2.com/products/nx-cad/reviews ; Capterra — https://www.capterra.com/p/232212/Siemens-NX/reviews/

**CATIA / 3DEXPERIENCE**
- **A1** Templates & Rules Designer — https://3dswym.3dexperience.3ds.com/wiki/catia-user-community/catia-templates-rules-designer_0VRqdKOKRtGB8lrL_OpEUQ ; CERN CAD support (Knowledgeware) — https://cad-support.web.cern.ch/taxonomy/term/86?page=1 ; Generative experience & virtual companions — https://3dswym.3dexperience.3ds.com/wiki/3dexperience-platform-user-s-community/catia-what-s-new-generative-experience-virtual-companions_vneuxLA1Qyqx9lCBqMqBqg
- **A2** What is 3D Sculptor / xShape — https://blogs.solidworks.com/products/solidworks/what-is-3d-sculptor-and-what-happened-to-xshape/ ; Hawk Ridge, sub-D tips — https://hawkridgesys.com/blog/tips-for-sub-d-modeling-in-3dexperience-xshape ; Top 10 xDesign features 2025 — https://blogs.solidworks.com/products/solidworks/top-10-features-in-solidworks-xdesign-in-2025/
- **A3** G2 3DEXPERIENCE CATIA — https://www.g2.com/products/3dexperience-catia ; Capterra CATIA — https://capterra.com/p/100453/CATIA/reviews/

**FreeCAD**
- **R1** FreeCAD 1.0 released — https://www.freecad.org/news/freecad-version-1-0-released/
- **R2** FreeCAD 1.1 released — https://blog.freecad.org/2026/03/25/freecad-version-1-1-released/ ; Release notes 1.1 — https://wiki.freecad.org/Release_notes_1.1 ; AlternativeTo summary — https://alternativeto.net/news/2026/3/freecad-1-1-adds-three-point-lighting-part-design-previews-and-major-fem-upgrades
- **R3** Assembly Workbench — https://wiki.freecad.org/Assembly_Workbench
- **R4** Manual: Using spreadsheets — https://wiki.freecad.org/Manual:Using_spreadsheets ; Std VarSet — https://wiki.freecad.org/Std_VarSet/en
- **R5** Topological naming problem — https://wiki.freecad.org/Topological_naming_problem
- **R6** G2 FreeCAD reviews — https://www.g2.com/products/freecad/reviews ; Capterra — https://www.capterra.com/p/167527/FreeCAD/reviews/ ; Hackaday "Software In Progress" — https://hackaday.com/2025/02/08/software-in-progress

**Shapr3D**
- **H1** CAD constraints — https://www.shapr3d.com/product/cad-constraints ; Siemens D-Cubed blog — https://blogs.sw.siemens.com/plm-components/shapr3d-for-ipad-pro-implements-d-cubed-geometric-constraint-solving/
- **H2** Adaptive user interface — https://support.shapr3d.com/hc/en-us/articles/7873882619548 ; Extrude with Adaptive UI — https://support.shapr3d.com/hc/en-us/articles/13079186051996
- **H3** How Parameter Cards will help you design better — https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better
- **H4** Shapr3D 2025 recap — https://www.shapr3d.com/recap/2025 ; Changelog — https://support.shapr3d.com/hc/en-us/articles/7536511116188-Changelog
- **H5** Introducing Shapr3D for Apple Vision Pro — https://www.shapr3d.com/blog/introducing-shapr3d-for-apple-vision-pro ; Shapr3D on Vision Pro (support) — https://support.shapr3d.com/hc/en-us/articles/14852772513180 ; Develop3D — https://develop3d.com/cad/shapr3d-a-new-perspective-on-spatial-computing/
- **H6** G2 Shapr3D reviews — https://www.g2.com/products/shapr3d/reviews ; Capterra — https://capterra.com/p/184498/Shapr3D/reviews/ ; AEC Magazine review — https://aecmag.com/cad/review-shapr3d/ ; Illustrarch review — https://illustrarch.com/articles/design-softwares/93688-shapr3d-review-architects.html
- **H7** Tools menu — https://support.shapr3d.com/hc/en-us/sections/7768348416028 ; Forum "Motion + Assemblies" — https://discourse.shapr3d.com/t/motion-assemblies/33663

**Cross-tool**
- **X1** CAD MCP server comparison 2026 (Leo AI, a competing vendor) — https://www.getleo.ai/blog/cad-mcp-server-comparison-2026
- **X2** G2 comparison, Onshape vs SOLIDWORKS vs Fusion — https://www.g2.com/compare/onshape-vs-solidworks-vs-autodesk-fusion ; TrustRadius, Onshape vs Fusion — https://www.trustradius.com/compare-products/onshape-vs-autodesk-fusion
- **X3** "From Fusion to Onshape: My CAD Workflow Rebuild" (Printables user article; seen as a search extract only) — https://www.printables.com/article/from-fusion-to-onshape-my-cad-workflow-rebuild-J5EMv45
