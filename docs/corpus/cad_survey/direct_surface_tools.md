# Direct-modelling, surface, conceptual and hobby CAD tools: survey for ParametricVR

**Status:** Assistant research, 2026-12-06. These are recommendations, not owner-confirmed requirements. The owner asked for research into the top CAD tools, including reading their manuals and reviews, and for a blend of their best features. This file covers direct-modelling, surface, conceptual and hobby tools whose ideas translate to hands-in-space modelling. Mechanical parametric CAD and VR tools are covered in sibling surveys.

**Tools covered:** SketchUp (desktop 2026/2027), Rhino 8 with Grasshopper, Ansys SpaceClaim/Discovery, Plasticity (26.x), Moment of Inspiration (MoI), Tinkercad, Blender as a precision modeller (with the CAD Sketcher add-on), Womp and Vectary. Fusion and Onshape appear only for contrast.

**How to read the claims.** Each claim carries a source tag such as `[SU-2]`. The tags resolve in the per-tool source lists at the end of each section. A tag's evidence level is one of:
- **doc**: an official manual or help page that was opened and read in this session.
- **snip**: an official page that was found only through search-result text, without opening the page (it blocked the fetch or was not opened).
- **tut**: a third-party tutorial or training article that was read.
- **rev**: reviews or forums (G2, Capterra, Product Hunt, McNeel Discourse, Blender Artists), read directly or through the site's own aggregated summary.
- **(GK)**: the assistant's background knowledge, **not verified in this session**. Treat these claims as leads to confirm.

No software was installed or run. No accounts were used. Nothing was tested hands-on.

---

## 1. Per-tool profiles

### 1.1 SketchUp (Trimble), desktop 2026/2027

| Aspect | Findings |
|---|---|
| Paradigm | Direct face/edge modelling on a surface mesh. You draw edges, closed loops become faces, and you push or pull the faces into volume [SU-1][SU-2]. Loose geometry is "sticky": edges and faces merge with anything they touch, so the user wraps objects in Groups or Components to isolate them [SU-6]. |
| Signature tools | **Push/Pull:** click a face, move, click. Pushing into the solid cuts, and pushing until the face meets a parallel opposite face cuts a through-hole. Double-clicking another face repeats the last distance there, and Ctrl/Option+double-click stacks another identical extrusion [SU-2]. **Follow Me** sweeps along a path. **Offset** (GK). **Tape Measure** has measure, guide-line and guide-point modes, cycled with Ctrl [SU-8]. **SketchUp 2027 "Procedures"** (release notes dated 2026-10-21) add **Copy Along** (copies along a path, with the path and spacing staying editable), procedural Follow Me, procedural Solid Tools, **Explode to Inputs**, and **AutoFit Live Components** that resize to fit a face they are dropped on [SU-5]. |
| Snapping/inference/precision | This is the reference **inference engine**. **Point inferences** cover endpoint, midpoint, intersection, centre, and points on a face or edge. **Linear inferences** cover the red/green/blue axes, parallel and perpendicular to an edge, and lines from a point. **Shape inferences** catch a square or the golden section. Each inference has its own colour and screen tip, and the drawing line takes the colour of the axis it aligns to [SU-1]. **Locks:** Shift locks the current inference. The arrow keys lock axes (Up = blue, Left = green, Right = red), and Down toggles a parallel/perpendicular lock. Shift+Alt locks to the inferred face plane [SU-1]. Inferences turn magenta inside a group or component [SU-1]. **Measurements box:** after starting any tool, you just type. It accepts units (`10mm`, `10"`), absolute `[x,y,z]` and relative `<x,y,z>` coordinates, and array syntax `3x`/`3*` (external copies) or `3/` (copies spaced between the original and the first copy) [SU-1][SU-3][SU-10]. The last push/pull value stays editable "until you select something else" [SU-2]. |
| Transform widgets | No gumball in the core product (GK). Move, Rotate and Scale are separate tools driven by inference and typed values [SU-3]. |
| Selection model | Edges and faces are selectable natively (GK). Groups and components define the object level [SU-6]. |
| Booleans / holes as objects | **Solid Tools:** Outer Shell, Union, Subtract, Trim (Subtract that keeps the cutter), Intersect, Split. A "solid" is any entity with a finite closed volume, and Solid Inspector helps fix leaks. Only Outer Shell is in the free tier [SU-4]. **Procedural Subtract/Intersect** (2027) produce a non-destructive procedural component that preserves both input solids. Entity Info can swap the subtraction order or stop preserving the inputs [SU-4][SU-5]. Push-through holes are the classic "hole" workflow [SU-2]. |
| Curves/surfaces/SubD | No true curves: circles and arcs are faceted polygons, the most frequent reviewer complaint. Organic shapes need plugins [SU-9]. |
| Arrays | Move/Rotate copy plus `Nx` or `N/` typed after the copy [SU-3][SU-10]. Copy Along a path (2027) [SU-5]. |
| Dimensions/measuring | Tape Measure, guides and dimensions (GK: dimensions annotate geometry but do not drive it). |
| History/undo | Undo stack only (GK). The 2027 procedural components keep their inputs editable [SU-5]. |
| Libraries/components | Components share a definition: editing the definition updates every instance, and **Make Unique** splits one instance off [SU-7]. 3D Warehouse is the content library (GK). Live Components are parametric [SU-5]. |
| Reviewers praise | Ease of use and ease of learning come out on top. G2 shows about 4.5/5 from about 1,310 reviews, and Capterra lists about 1,048 [SU-9]. |
| Reviewers complain | Hard to get "real precision", "clunky" next to dedicated CAD, and limiting for 3D-printing tolerances. Curves are faceted. Large models lag. Rendering needs plugins. Some report bugs and crashes [SU-9]. |

Sources:
- SU-1 (doc): <https://help.sketchup.com/en/sketchup/introducing-drawing-basics-and-concepts>
- SU-2 (doc): <https://help.sketchup.com/en/sketchup/pushing-and-pulling-shapes-3d>
- SU-3 (doc): <https://help.sketchup.com/en/using-measurements-box>
- SU-4 (doc): <https://help.sketchup.com/en/sketchup/modeling-complex-3d-shapes-solid-tools>
- SU-5 (doc): SketchUp 2027.0 release notes, <https://help.sketchup.com/de/release-notes/sketchup-desktop-20270>
- SU-6 (snip/rev): <https://help.sketchup.com/en/sketchup/grouping-geometry> and <https://forums.sketchup.com/t/planes-of-objects-stick-together/1755>
- SU-7 (snip): <https://help.sketchup.com/en/sketchup/changing-single-component-instance>
- SU-8 (snip): <https://help.sketchup.com/en/using-guides>
- SU-9 (rev): <https://www.g2.com/products/sketchup/reviews> and <https://www.capterra.com/p/211798/SketchUp/reviews/>
- SU-10 (snip): <https://prod-aws-help.sketchup.com/article/3000092>

### 1.2 Rhino 8 (McNeel) with Grasshopper and SubD

| Aspect | Findings |
|---|---|
| Paradigm | NURBS curve/surface/polysurface modeller with mesh and SubD geometry types. It is history-free by default, with an optional **Record History** [RH-6] and visual programming in **Grasshopper** [RH-2]. |
| Signature tools | **Gumball** (below). **PushPull** (new in 8) extrudes a polysurface face to add or remove volume. The preview turns red when the result removes volume. Curves lying on a face define regions to push. Options are Extrude (the face moves and its neighbours stay) versus Extend (the neighbours lengthen), Direction and Loose [RH-3]. Also new in 8: **ShrinkWrap** (a watertight mesh around anything, for printing), **Auto CPlanes** that "automatically align to eligible selections", SubD creases, rewritten mesh booleans, and section and clipping tools [RH-2]. |
| Snapping/inference/precision | **Object snaps:** End, Mid, Cen, Int, Perp, Tan, Quad, Knot, Vertex, Near and Point. Reference snaps are Along, AlongParallel, Between, From, PerpendicularFrom and TangentFrom. There are OnCurve, OnSurface and OnMesh snaps, plus Project (to the CPlane) and Disable. Snaps are either persistent or one-shot, and a one-shot snap overrides the persistent ones. Constraints are Ortho, distance (type a radius and the cursor stays on that circle), angle, and Planar [RH-4]. **SmartTrack:** hover briefly over an End, Mid, Cen, Point or Vertex snap to capture a "smart point" (tap Ctrl to capture other points manually, and tap twice to clear). Tracking lines appear when the cursor lines up with a captured point, including ortho, tangent, perpendicular and parallel. With one active smart point you can type a distance or `@x,y` [RH-5]. **Guides** are infinite construction lines shown only while picking points [RH-5]. |
| Transform widgets | The **Gumball** has move arrows, rotate arcs, scale handles, plane handles, an **extrude dot**, a **cut handle** (cuts or unions with intersecting objects, and Ctrl makes a boss) and a menu ball. Click a handle to type an exact distance, angle or factor. Alt-drag copies. Shift scales uniformly. Ctrl-drag relocates the gumball without moving the object. It aligns to the CPlane, the object, the world or the view. **Drag Strength** (default 100%) scales the motion for fine placement. **Snappy dragging** uses object snaps while dragging [RH-1]. |
| Selection model | Ctrl+Shift+click picks a sub-object (face, edge or vertex). Selection filters by points/vertices, curves/edges and surfaces/faces (F5 toggles the sub-object filter). Double-clicking an adjacent SubD face selects a whole row [RH-8]. |
| Booleans | Union, Difference, Intersection and Split, all history-enabled [RH-6]. |
| Curves/surfaces/SubD | Full NURBS (GK). SubD supports push-and-pull editing and creases, converts to "manufacturable solids" (ToNURBS), and offers ExtrudeSubD, Bridge, InsertEdge, Reflect, Inset, Bevel and MergeFaces [RH-7]. |
| Arrays | Array and other history-enabled commands; curve and polar variants (GK) [RH-6]. |
| Dimensions | Annotation dimensions are history-enabled [RH-6]. They do not drive geometry (GK). |
| History/undo | **Record History** links outputs to inputs, so editing a loft's curves updates the loft. The link breaks easily: control-point-editing the child, deleting the parent, moving parent and child together, or joining. **BrokenHistoryWarning** can warn when a link breaks. History costs resources, so McNeel advises recording selectively [RH-6]. Grasshopper is the full procedural/parametric path. Its Kangaroo live physics solver ships with Rhino's Grasshopper (since Rhino 6) [RH-11]. |
| Libraries | Blocks (GK). Food4Rhino plugin ecosystem [RH-11]. |
| Reviewers praise | Flexibility for complex shapes and freeform surfacing. Add-ins and Grasshopper. Reliable fabrication output [RH-9][RH-10]. |
| Reviewers complain | Learning curve and price. Mixed Rhino 8 performance reports [RH-9]. Fillets are "finicky", and shapes are "not easily adjustable" for fast concept work [RH-10]. |

Sources:
- RH-1 (doc): <https://docs.mcneel.com/rhino/8/help/en-us/commands/gumball.htm>
- RH-2 (doc): <https://www.rhino3d.com/8/new/>
- RH-3 (doc): <https://docs.mcneel.com/rhino/8/help/en-us/commands/pushpull.htm>
- RH-4 (doc): <https://docs.mcneel.com/rhino/8/help/en-us/user_interface/object_snaps.htm>
- RH-5 (doc): <https://docs.mcneel.com/rhino/8/help/en-us/options/modeling_aids_smarttrack.htm>
- RH-6 (doc): <https://docs.mcneel.com/rhino/8/help/en-us/commands/history.htm>
- RH-7 (doc): <https://www.rhino3d.com/features/subd/>
- RH-8 (snip): <https://docs.mcneel.com/rhino/8/help/en-us/commands/selectionfilter.htm> and <https://www.rhino3d.com/docs/guides/user-guide/selection/>
- RH-9 (rev): <https://www.softwarereviews.com/products/rhino-8> and <https://discourse.mcneel.com/t/reviews-of-rhino-8/168981>
- RH-10 (rev): <https://discourse.mcneel.com/t/rhino-vs-plasticity-for-entertainment-industry-concept-art/176267>
- RH-11 (snip): <https://food4rhino.com/en/app/kangaroo-physics>

### 1.3 Ansys SpaceClaim / Discovery (direct modelling)

The current Ansys help is under a `/secured/` path. Only its table of contents could be read [SC-6]. Tool behaviour therefore comes from training articles. Some of those use DesignSpark Mechanical, which is built on SpaceClaim technology (GK), and some date from 2016.

| Aspect | Findings |
|---|---|
| Paradigm | History-free B-rep direct modelling. You select geometry and a few multi-purpose tools infer the intent. It is used heavily to clean up imported CAD and prepare models for simulation [SC-7]. |
| Signature tools | **Pull** offsets, extrudes, revolves, sweeps and drafts faces, and rounds, chamfers, copies and pivots edges. Each pull raises the dimension by one: a point becomes a curve, a curve a face, a face a solid. There is **no separate fillet command**: dragging an edge inward makes a round, and a popup switches it to a chamfer or a variable radius. Alt-click sets the axis or path for revolve or sweep. "Up To" extrudes to another face or axis, with an add or cut choice [SC-1]. Selecting a face and then a "driving" edge makes Pull infer a pivot about that edge [SC-2]. **Move** has a move handle with 3 axis arrows (and rotation, GK). Its anchor can sit on a chosen face, and "Up To" aligns one face to a partner face, point or edge, which assembles parts axis by axis [SC-3]. The help lists move patterns and symmetric moves [SC-6]. **Fill** removes a feature and lets the surrounding faces extend to heal it. It works on rounds, chamfers (with a group-select of "equal chamfers"), holes (select the rim, then Enter) and pins [SC-4]. **Combine** picks a target, then a cutter. The target splits, you box-select the pieces to delete, and Merge joins solids [SC-5]. Other tools are **Blend**, **Replace** (swap a face for another or align faces) and **Tweak Face** (control curves) [SC-6]. |
| Snapping/precision | While you drag, the current value and the change appear as fields. Tab switches between them so you can type the exact amount [SC-1]. A Ruler option shows a dimension during Pull/Move [SC-2]. |
| Transform widget | Move handle, which can be anchored and oriented to an edge [SC-3][SC-9]. |
| Selection | Ctrl-click adds to the selection. Alt-click picks the control curve [SC-1]. "Select similar" groups such as equal chamfers [SC-4]. |
| Booleans | Combine (target/cutter/merge) [SC-5]. Not non-destructive (GK). |
| Curves/surfaces | B-rep solids and surfaces, Blend and Tweak Face [SC-6]. No SubD (GK). |
| Arrays | Patterns through Move [SC-6]. |
| History | None (direct). The **lack of parametric capability is the top complaint** [SC-7]. |
| Discovery extras | A GPU "live" solver updates results as you change geometry, materials or conditions [SC-8]. |
| Reviewers praise | Ease of use, fast edits and cleanup of imported CAD. G2 shows about 4.1/5 from 58 reviews, and Software Advice 4.6 from 158 [SC-7]. A Discovery reviewer called it fast and live for early simulation [SC-8]. |
| Reviewers complain | No parametric history. Some find it less intuitive than SolidWorks for complex parts. Interface, price and high hardware needs [SC-7]. In Discovery, rebuilding a part from dimensioned drawings by direct manipulation is "cumbersome" [SC-8]. |

Sources:
- SC-1 (tut): PADT, "Eric Learns ANSYS SpaceClaim – Post 2", 2016-03-29, <https://www.padtinc.com/2016/03/29/learn-ansys-spaceclaim-02/>
- SC-2 (snip): PADT "Learning More About Pulling", <https://www.padtinc.com/?p=28478>, and an Ansys forum thread, <https://innovationspace.ansys.com/forum/forums/topic/problems-with-the-pull-tool-in-ansys-spaceclaim>
- SC-3 (tut): <https://www.rs-online.com/designspark/first-steps-to-direct-modelling-part-3-look-at-the-move-tool>
- SC-4 (tut): <https://www.rs-online.com/designspark/first-steps-to-direct-modelling-part-4-look-at-the-fill-tool>
- SC-5 (tut): <https://www.rs-online.com/designspark/first-steps-to-direct-modelling-part-5-look-at-the-combine-tool>
- SC-6 (doc, table of contents only): <https://ansyshelp.ansys.com/public/views/secured/corp/v251/en/spaceclaim/index.html>
- SC-7 (rev): <https://www.g2.com/products/ansys-spaceclaim/reviews> and <https://www.capterra.com/p/124168/Ansys-SpaceClaim/reviews/>
- SC-8 (snip/rev): <https://www.ansys.com/products/3d-design/ansys-discovery> and <https://www.capterra.com/p/245795/Ansys-Discovery/reviews/>
- SC-9 (snip): Ansys training slides, <https://docs.google.com/presentation/d/1pgc99hmssMi0CSMd_XFYH2lIIFDsxT9oqYYOUX9hxUc/htmlpresent>

### 1.4 Plasticity (Nick Kallen), 26.x

| Aspect | Findings |
|---|---|
| Paradigm | "CAD for artists": NURBS/B-rep solid modelling on the Parasolid kernel, with a Blender-like on-screen workflow and no feature tree [RH-10][PL-12]. Selection comes first, and selecting a face runs the default **Push Face** command [PL-6]. |
| Signature tools | **Extrude (E):** faces, surface edges and regions make solids, and curves make sheets. Dialog fields cover distance (both sides), angle, thickness, per-face normals ("Individual") and symmetric lock. The boolean is chosen inline: Union, Difference, Intersect, Slice or New Body, plus **Keep Tools** [PL-5]. **Offset/Push Face:** a "Grow" mode decides how concave neighbours follow (Moving, Fixed or None), and a "Dependant Offset" matches and intersects another face [PL-6]. **Cut** splits a solid or sheet with a curve or face, with an extend option and a screen-space direction [PL-9]. Fillet is chosen by selection type: curves, vertices or edges ("Fillet Shell"). "Remove Fillets from Shell" also exists [PL-13]. **26.2 (2026-10-19)** adds a constraint system (Studio only, not yet saved in files), an Assets library of reusable parts such as bolts, curvature shaders, and **failure highlighting** for Boolean, Hollow and Thicken [PL-11]. |
| Snapping/precision | Rich snap targets. Curves offer CV, End, Middle, Closest, Intersection, X/Y/Z/XY/YZ/ZX, Center, 1/4, 3/4, Perpendicular, Tangent, Tan/Tan and Section. Edges and faces offer Center and section-plane crossings. Holding Ctrl temporarily *enables* snapping, and Shift+X disables snapping or cycles snap types while locked [PL-3]. |
| Transform widgets | The Move/Rotate/Scale gizmo constrains to one axis with X/Y/Z or to a plane with Shift+X/Y/Z. F gives freestyle start/end picks. W cycles the gizmo orientation (Normal, Pivot, CPlane, World) and V places the pivot [PL-7]. New primitives orient to the surface normal [PL-7]. |
| Construction planes | Select a face and press Space to make a CPlane and align the view (Shift+Space keeps the view). A face plus an edge sets the orientation. **Two opposite faces give a midplane.** 2–4 points work too. CPlanes are temporary until saved [PL-4]. |
| Selection model | Modes are 1 control point, 2 edge/curve, 3 face/region, 4 solid/sheet and Tab for all [PL-2]. Alt+click picks edge loops and Ctrl+Alt+click edge rings. Faces offer related faces and **parallel faces**, including parallel cylinders. Ctrl+1…5 **converts the selection** (to points, edges, faces, solids or the group). **Ctrl+T reselects the inputs of the last operation**, and repeating it steps back through earlier operations [PL-1]. |
| Booleans/holes | Inline booleans in Extrude, plus a Boolean command. Keep Tools retains the cutter [PL-5]. |
| Curves/surfaces | NURBS curves with CV editing. xNURBS fill surfaces. Bridge curves. Continuity tools [PL-11] (GK for detail). |
| Arrays | Curve, radial and rectangular arrays. Mirror. Duplicate. Copy/Paste with placement [PL-8]. |
| Dimensions/measuring | Measure Distance, Dimension and Section Analysis [PL-8]. |
| History | No feature tree [RH-10]. Reviewers call the lack of parameter-driven tools "disappointing" [PL-12]. |
| UI | A customisable **Radial Menu** (`.radial.json`) is centred on the cursor. Hold the key, hover and release to run an item. Menus can nest [PL-10]. Command Palette [PL-8]. |
| Reviewers praise | "Intuitive design", "good for beginners", "excels at hard surface modelling" (Creative Bloq, 2025-08-07) [PL-12]. Faster than Rhino for concept iteration [RH-10]. |
| Reviewers complain | "Limited feature set", "struggles with complex designs", poor rendering, and no parameter-driven tools [PL-12]. Newer, with fewer features than Rhino [RH-10]. |

Sources:
- PL-1 (doc): <https://doc.plasticity.xyz/plasticity-essentials/selecting-objects>
- PL-2 (doc): <https://doc.plasticity.xyz/plasticity-essentials/plasticity-interface/selection-mode>
- PL-3 (doc): <https://doc.plasticity.xyz/plasticity-essentials/plasticity-interface/snap>
- PL-4 (doc): <https://doc.plasticity.xyz/plasticity-essentials/plasticity-interface/construction-plane>
- PL-5 (doc): <https://doc.plasticity.xyz/solid/extrude>
- PL-6 (doc): <https://doc.plasticity.xyz/solid/offset-face>
- PL-7 (doc): <https://doc.plasticity.xyz/common/move>
- PL-8 (doc): <https://doc.plasticity.xyz/common>
- PL-9 (doc): <https://doc.plasticity.xyz/solid/cut>
- PL-10 (doc): <https://doc.plasticity.xyz/plasticity-essentials/radial-menu>
- PL-11 (doc): <https://doc.plasticity.xyz/whats-new>
- PL-12 (rev): <https://www.creativebloq.com/3d/3d-software/forget-what-you-know-about-cad-plasticity-has-made-3d-modelling-fun-again>
- PL-13 (doc): <https://doc.plasticity.xyz/solid/fillet>

### 1.5 Moment of Inspiration (MoI), V4

| Aspect | Findings |
|---|---|
| Paradigm | NURBS modelling with a deliberately simple, "fluid" UI. You draw the key profile curves, build surfaces or solids (Extrude, Revolve, Loft, Sweep), refine with Booleans, then fillet. MoI contrasts its approach with sub-d's "sculpting" and calls it "faster and more accurate for industrial or semi-mechanical type shapes" [MO-1]. There is no command line: a command-options panel shows a prompt ("Pick start point"), the options, and Done/Cancel. Right-click or Enter repeats the last command, and a "Repeat" checkbox keeps a command running [MO-1]. |
| Snapping/precision | Grid snap. **Straight snap** locks to a line from the previous point (90° by default; MoI suggests leaving it there and using a temporary angle constraint for other angles). Object snap covers end, mid, centre and so on. Alt temporarily disables snapping [MO-1]. **Construction lines:** pressing and dragging (instead of clicking) while MoI asks for a point creates a temporary construction line. Its midpoint and reflected endpoints become snaps, a marker menu offers Relocate, Rotate, Division snap and Project, and the lines are **erased automatically at the end of the command** [MO-1][MO-2]. A surface-normal snap is shown one line at a time "to avoid over-snapping" [MO-2]. **Numeric input:** XYZ, distance and angle fields. Typing either distance or angle activates a constraint, and `<45` sets an angle. **Expressions** such as `15/4*2`, plus relative `+`, `-`, `*`, `/` applied to the current value [MO-1][MO-2]. |
| Transform widgets | The **Edit frame** has four corner scale grips and a rotation grip. Clicking a corner toggles the scale origin between the centre and the opposite corner. Shift gives a 2D scale. **Dragging a corner past the opposite side makes a mirrored copy** [MO-2]. Move, Rotate, Rotate Axis, Scale 1D/2D, Mirror, Align, Orient and Deform commands [MO-3]. |
| Selection model | Multiple selection is always on, with no Shift needed. Hovering shows a yellow glow (will select) or a dark glow (will deselect). In selection mode you can drag an object or point directly. A left-to-right box selects enclosed items and right-to-left selects crossing items. **Drill-in:** the first click selects the solid, a second click on it selects an edge or face, and later picks stay at that sub-object type. Edges win over faces in ambiguous picks [MO-1]. |
| Booleans/holes | Diff, Union, Isect and Merge. **Solid-by-curve booleans:** planar curves cut or intersect solids directly. **Subset booleans:** pre-select specific faces to limit the operation. Intersecting two perpendicular 2D profiles gives a quick blocky 3D form, with **history** so the result updates as the curves change [MO-1]. |
| Curves/surfaces | Control-point and through-point curves. "Drag point on curve" moves nearby CVs in one action. Loft, Sweep, Network, Blend [MO-1][MO-3]. No SubD [MO-1]. |
| Arrays | Grid, Dir, Circular, Curve, Gem [MO-3]. |
| History | Per-object history updates. Loft updates when its input curves are edited, and Mirror makes a linked mirrored copy by default. Copy and Rotate have history off unless enabled [MO-1]. |
| Reviewers | Evidence is thin: G2 has one review, which praises the clean mesh export ("best-in-industry" n-gon meshing is MoI's own claim) and notes missing features [MO-4][MO-5]. |

Sources:
- MO-1 (doc): MoI help PDF (v3 help, still the published PDF), <https://moi3d.com/3.0/docs/moi_help.pdf>
- MO-2 (doc): <http://moi3d.com/4.0/docs/moi_command_reference11.htm>
- MO-3 (doc): <http://moi3d.com/4.0/docs/moi_command_reference.htm>
- MO-4 (doc): <http://moi3d.com/>
- MO-5 (rev): <https://www.g2.com/products/moi3d/reviews>

### 1.6 Tinkercad (Autodesk)

The official help center renders in JavaScript and could not be read. The facts below come from university and maker-space guides and tutorials.

| Aspect | Findings |
|---|---|
| Paradigm | Constructive solid geometry with primitives in the browser. You drag shapes onto a workplane, mark some as **holes**, and group to combine [TC-2]. |
| Signature tools | **Solid vs Hole:** in a union group, holes subtract from solids, and ungrouping restores the parts. **Ctrl+B "bundle" group** moves and resizes shapes together without merging them [TC-2]. **Cruise (C)** slides a shape over another surface to place it. **D** drops to the workplane, **L** aligns, **M** mirrors, **R** places the ruler, **W** moves the workplane [TC-2]. **Workplane** can sit on any face, and Align/Mirror then work relative to it [TC-4]. **Duplicate and repeat:** Ctrl+D remembers the last transform, so the next Ctrl+D repeats the offset or rotation. This is how users make circular arrays [TC-5]. **Sim Lab** adds gravity, materials (rubber, ice, steel, hardwood), throwing, and static/dynamic toggles [TC-6]. |
| Snapping/precision | Snap grid with increments from 0.1 to 5 mm, or off [TC-4]. **Ruler:** shows a selected shape's dimensions and its offset from the ruler origin. Clicking a number and typing resizes or moves the shape [TC-3]. |
| Transform widgets | White corner handles resize X/Y, the top handle resizes Z, and black handles work one axis at a time. Shift scales proportionally. The rotation arcs rotate freely in the outer ring and in fixed steps in the inner ring. Sources differ on the step (20° vs 22.5°). Shift snaps to 45°, or you type an angle [TC-1][TC-5]. A lift cone raises a shape off the workplane (GK). |
| Selection | Whole shapes only (GK). |
| Curves/SubD | None (GK). Shape generators exist (GK). |
| Reviewers praise | Easy, with good tutorials. G2 shows about 4.5/5 from about 119 reviews [TC-7]. |
| Reviewers complain | Too limited for complex or advanced work, and building a wanted shape from boxes and spheres is slow. Steep start on a tablet. Needs an internet connection [TC-7]. Sim Lab is not precise enough for engineering numbers [TC-6]. |

Sources:
- TC-1 (tut): <https://libguides.uthscsa.edu/3Dmodeling/using-shapes>
- TC-2 (tut): <https://scil-wiki.su.edu/books/3d-modeling/page/tinkercad>
- TC-3 (tut, snip): <https://instructables.com/Using-the-Ruler-Tool-in-Tinkercad> and <https://sites.google.com/lisaacademy.org/lisa-academy-maker-space/resources/3d-printing-and-design/lesson-8>
- TC-4 (tut, snip): <https://libguides.uthscsa.edu/3Dmodeling/workplane> and <https://libguides.uthscsa.edu/3Dmodeling/tips>
- TC-5 (tut, snip): <https://sites.google.com/lisaacademy.org/lisa-academy-maker-space/resources/3d-printing-and-design/lesson-6> and <https://instructables.com/Tinkercad-Easy-to-Circle-Array>
- TC-6 (rev/press): <https://thejournal.com/articles/2023/06/29/autodesk-adds-sim-lab-to-3d-design-tool-for-students.aspx> and <https://hackaday.com/2023/04/13/tinkercad-gets-a-move-on>
- TC-7 (rev): <https://www.g2.com/products/Tinkercad/reviews> and <https://www.capterra.com/p/207354/Tinkercad/reviews>

### 1.7 Blender as a precision modeller (with the CAD Sketcher add-on)

docs.blender.org returned HTTP 403 to the fetcher, so manual facts come from search-result text of the official pages.

| Aspect | Findings |
|---|---|
| Paradigm | Polygon mesh modelling with a **non-destructive modifier stack**. Modifiers are evaluated top to bottom, and their order changes the result. Array, Bevel, Boolean and Mirror are "Generate" modifiers [BL-4]. |
| Snapping/precision | Snap targets include vertex, edge, face (nearest or projected) and more. The **snap base** (the point on the moving geometry that snaps) is Active, Median, Center or Volume [BL-1]. **Since 4.0, pressing B during a transform sets the snap base interactively**, which gives fast vertex-to-vertex placement. Users found the timing confusing, since B has to come *after* the transform starts [BL-2]. **Numeric input:** type during any transform. Advanced mode (`=`) accepts expressions, functions and units, Tab moves between axes, and it combines with axis locking [BL-3]. |
| Measure | The Measure tool drags rulers. Ctrl snaps to vertices and edges. **Shift measures face-to-face (wall thickness)**. Clicking a ruler's midpoint turns it into a protractor [BL-5]. |
| UI | **Pie menus:** press the key, flick toward an item and release to run it. Releasing without moving keeps the menu open [BL-6]. |
| CAD Sketcher add-on | A constraint-based 2D sketcher using the **SolveSpace solver**, with tangent, distance, angle and equal constraints. Sketches stay editable, and the geometry is "realised on a mesh body" that can be extruded, booleaned or exported, in a "fully non-destructive workflow" [BL-7]. |
| Reviewers | Precision is possible, but edits are destructive and smoothing changes the surface. It is "no CAD program". The common advice is a hybrid: form in Blender, engineering features in CAD [BL-8]. |

Sources:
- BL-1 (snip): <https://docs.blender.org/manual/en/5.0/editors/3dview/controls/snapping.html>
- BL-2 (snip): <https://developer.blender.org/docs/release_notes/4.0/modeling/> and <https://devtalk.blender.org/t/snapping-precision-modeling-improvements/28435>
- BL-3 (snip): <https://docs.blender.org/manual/en/4.5/scene_layout/object/editing/transform/control/numeric_input.html>
- BL-4 (snip): <https://docs.blender.org/manual/en/dev/modeling/modifiers/introduction.html>
- BL-5 (snip): <https://docs.blender.org/manual/en/dev/editors/3dview/toolbar/measure.html>
- BL-6 (snip): <https://docs.blender.org/manual/en/3.4/interface/controls/buttons/menus.html>
- BL-7 (doc): <https://hlorus.github.io/CAD_Sketcher>
- BL-8 (rev): <https://blenderartists.org/t/how-is-blender-evolving-with-regard-to-3d-printing/1192287> and <https://hackaday.com/2018/11/14/3d-printering-blender-tips-for-printable-objects>

### 1.8 Womp (browser, "Liquid 3D")

| Aspect | Findings |
|---|---|
| Paradigm | Shapes that "blend, merge, and carve naturally" (SDF/CSG, in Womp's own words), "like clay, but parametric". Free browser modelling, freehand strokes that become solids, prompt-based AI generation, and an integrated print service [WO-1]. |
| Signature tool | **Goop.** A per-object strength slider (0 to "200+") sets how much a shape melts into its neighbours, with live feedback. **Positive** shapes blend. **Negative** shapes are a *soft* cut, not a sharp Boolean, and can carry their material onto the cut. Interaction depends on **scene-list order**, and Womp's own guide is inconsistent about whether "above" or "below" applies [WO-2]. |
| Reviewers | Easy for first-timers. Browser lag. The UI is "a little overwhelming" at first. Sculpting is limited [WO-3]. |

Sources:
- WO-1 (doc): <https://womp.com/>
- WO-2 (doc): <https://www.womp.com/blogs/the-ultimate-guide-to-goop-liquid-3d-modeling-thats-changing-everything>
- WO-3 (rev): <https://www.producthunt.com/products/womp/reviews> and <https://www.hackdesign.org/toolkit/womp/>

### 1.9 Vectary (browser)

| Aspect | Findings |
|---|---|
| Paradigm | Browser design, presentation and AR platform. Studio imports GLTF, OBJ, STEP and IGES and renders in real time. Configurators, AR "by link", shared workspaces and an AI concepting Canvas (beta) [VE-1]. Modelling is secondary. |
| Modelling | **Edit mode** works on vertices, edges or faces, **one element type at a time**, with Extrude, Bevel, Bridge, Slide, Cut, primitives and merge [VE-2]. The **Boolean modifier is a list:** the bottom object is the main body, and each object above carries an icon (Union, Subtract or Intersect) that can be clicked to change it. Dragging another object to the bottom makes it the main body. "Convert to geometry" bakes the result [VE-3]. |
| Reviewers | Intuitive and quick to learn. G2 shows about 4.7/5, but from only about 8 reviews. Users want better export, more advanced tools and better browser performance and scene limits, and it needs a connection [VE-4]. |

Sources:
- VE-1 (doc): <https://www.vectary.com/>
- VE-2 (snip): <https://help.vectary.com/documentation/design-process/edit-mode>
- VE-3 (doc): <https://help.vectary.com/documentation/design-process/design-mode/modifiers/boolean>
- VE-4 (rev): <https://www.g2.com/products/vectary/reviews> and <https://makerstack.co/reviews/vectary-review/>

### 1.10 Contrast: Fusion and Onshape

- **Fusion Press Pull** picks its behaviour from the selection: a sketch profile extrudes, an edge fillets, a face offsets. It shows manipulator handles plus exact-value fields, and **it is recorded as a timeline feature** [CT-1]. This is the key contrast with SpaceClaim and Plasticity: the same inferred direct gesture, but captured as editable history.
- **Onshape direct-edit features:** Move Face (translate, rotate or offset, with "Reapply fillet"), Delete Face (heal by extending neighbours, cap, or leave open) and Replace Face. They are pitched for imported parts without history, and **they live in the feature list** [CT-2].

Sources:
- CT-1 (snip): <https://help.autodesk.com/cloudhelp/ENU/Fusion-Model/files/SLD-REF-PRESS-PULL.htm>
- CT-2 (snip): <https://cad.onshape.com/help/Content/PartStudio/move_face.htm>, <https://cad.onshape.com/help/Content/PartStudio/delete_face.htm> and <https://cad.onshape.com/help/Content/PartStudio/replace_face.htm>

---

## 2. Common-features matrix

Legend:
- ✓: confirmed in a source this session.
- (✓): believed present, from background knowledge, not verified.
- ◐: partial or limited.
- ✗: absent, or a reviewer reports it missing.
- (✗): believed absent, not verified.
- –: not established.

Column abbreviations: SU = SketchUp, RH = Rhino 8, SC = SpaceClaim/Discovery, PL = Plasticity, MoI, TC = Tinkercad, BL = Blender (+CAD Sketcher), WO = Womp, VE = Vectary.

| Feature | SU | RH | SC | PL | MoI | TC | BL | WO | VE |
|---|---|---|---|---|---|---|---|---|---|
| Type an exact value during or just after a drag | ✓ | ✓ | ✓ | ◐ dialog fields | ✓ | ✓ | ✓ | – | – |
| Expressions / relative input (`+5`, `*2`, units) | ◐ units | ◐ `@x,y` | – | – | ✓ | ✗ | ✓ | – | – |
| Inference cues (coloured axes, parallel/perpendicular) | ✓ best | ✓ SmartTrack | (✓) | ◐ | ✓ straight snap | ◐ grid + Cruise | ◐ | – | – |
| Object snaps (end/mid/centre/on-face) | ✓ | ✓ | (✓) | ✓ | ✓ | ◐ grid/Align | ✓ | – | – |
| Temporary guide or construction lines | ✓ | ✓ | – | – | ✓ auto-erased | – | – | – | – |
| Axis lock by key or gesture | ✓ arrows | ✓ Ortho | – | ✓ X/Y/Z | ✓ | ◐ handles | ✓ | – | – |
| Transform widget on the selection | (✗) | ✓ gumball | ✓ move handle | ✓ | ◐ edit frame | ✓ handles | (✓) | (✓) | (✓) |
| Extrude/cut directly from the widget | n/a | ✓ | ✓ Pull arrows | ✓ | – | ✗ | (✓) mesh | – | – |
| Face push/pull on solids | ✓ | ✓ | ✓ | ✓ | – | ✗ | ◐ mesh | ✗ | ◐ mesh |
| Drag an edge to fillet/chamfer | (✗) | ◐ command | ✓ | ✓ | ◐ command | ✗ | ✓ Bevel | ◐ Goop blend | ✓ Bevel |
| Sub-object selection (vertex/edge/face) | (✓) | ✓ | (✓) | ✓ | ✓ drill-in | (✗) | (✓) | – | ✓ |
| Smart selection (loops, parallel faces, "similar", convert) | – | ◐ | ✓ equal features | ✓ | ◐ | ✗ | (✓) | – | – |
| Booleans | ✓ (most paid) | ✓ | ✓ Combine | ✓ inline | ✓ | ✓ holes | ✓ | ◐ soft | ✓ |
| Non-destructive cutters / "holes as objects" | ✓ (2027) | ◐ history | (✗) | ◐ Keep Tools | ◐ history | ✓ | ✓ modifier | ✓ negative | ✓ list |
| Sketch on a face, then pull/cut | (✓) | ✓ | ✓ | ✓ | ✓ curve booleans | (✗) | ✓ CAD Sketcher | – | – |
| Exact NURBS/B-rep curves and surfaces | ✗ faceted | ✓ | (✓) | ✓ | ✓ | (✗) | ◐ | ✗ | (✗) |
| SubD | (✗) | ✓ | (✗) | – | ✗ | ✗ | (✓) | ✗ | – |
| Linear/grid/radial arrays | ✓ `3x`, `3/` | ✓ | ✓ Move patterns | ✓ | ✓ | ◐ repeat | ✓ modifier | – | – |
| Array along a path | ✓ (2027) | (✓) | – | ✓ | ✓ | ✗ | (✓) | – | – |
| Linked mirror | – | ✓ history | ◐ symmetric move | – | ✓ | ◐ unlinked | ✓ modifier | – | – |
| Measure tool | ✓ Tape | (✓) | ✓ ruler | ✓ | (✓) | ✓ ruler | ✓ (+thickness) | – | – |
| Driving dimensions/constraints | (✗) | (✗) | ◐ ruler | ◐ Studio 26.2 | ✗ | ◐ ruler edits | ◐ CAD Sketcher | – | – |
| Parametric/procedural history | ◐ 2027 | ◐ History + Grasshopper | ✗ | ✗ | ◐ | ✗ (ungroup) | ◐ modifiers | – | ◐ |
| Components/instances, asset library | ✓ | (✓) | (✓) | ✓ Assets | – | (◐) | (✓) | ✓ | ✓ |
| Workplane/CPlane from a face | ◐ face lock | ✓ Auto CPlane | (✓) | ✓ (+midplane) | – | ✓ | (◐) | – | – |
| Defeature/fill (remove holes or fillets, heal) | (✗) | (◐) | ✓ Fill | ◐ remove fillets | – | ✗ | ✗ | – | – |
| Physics/simulation in the modeller | (✗) | ◐ Kangaroo | ✓ Discovery | (✗) | (✗) | ✓ Sim Lab (basic) | (✓) | (✗) | (✗) |
| Radial/pie menus | (✗) | – | – | ✓ | (✗) | (✗) | ✓ | – | – |
| Browser/collaborative | ◐ web app | (✗) | (✗) | (✗) | (✗) | ✓ | (✗) | ✓ | ✓ |

**Table stakes**, the features every serious tool has:
- exact typed values;
- object snaps;
- some transform widget;
- booleans;
- linear and radial arrays;
- mirror;
- a measure tool;
- groups/instances;
- undo.

**Differentiators** are inference cues, temporary construction lines, context-inferred pull, edge-drag fillets, holes as live objects, drill-in and parallel-face selection, defeaturing, and live simulation.

---

## 3. "Best of": 24 interaction features to blend into ParametricVR

**Controller conventions assumed.** These follow the current build ([workbench guide](../WORKBENCH_GUIDE.md)):

| Control | Current role |
|---|---|
| Trigger | Select or act |
| Grip | Grab a part, handle or face |
| Empty left grip | Carry the workspace |
| Two empty grips | Change magnification |
| Right-stick hold, flick, release | Tool wheel |
| Left-stick click | Palette |
| Sticks left/right/up/down | Cycle or adjust dimensions |
| X / Y | Undo / redo |
| A | Push-to-talk |

**B is unassigned in this proposal; it is treated here as "cancel / step back" (Esc).** Each item lists the requirement it serves. The mappings are proposals for owner review.

**Overloaded-input rules this proposal relies on.** These need owner review and headset testing.
- **B short press = toggle the variant of the current gesture:** hole/solid, fillet/chamfer, step/stretch, scale about corner/centre. **B long press (about 0.5 s) = cancel.** With nothing active, a long press clears transient aids such as captured points and guides.
- **Off-hand trigger is told apart by timing and target:**
  - held *before* a grab starts = copy;
  - pressed *during* a drag while aiming at other geometry = "Up To" target;
  - pressed during a drag on the *held* part = snap base;
  - press-drag in free space while a point is being placed = construction line.
- **The holding hand's thumbstick:** deflection keeps HSET-02's fine steps. A click while gripping toggles precision gearing. The tool wheel still opens only with grip and trigger released.

1. **Type-anytime value for the live operation** (best: SketchUp's Measurements box; also MoI and Blender).
   - *What:* after you start a drag, typing or speaking a number sets that operation's exact value. The value stays re-editable until you start something else, and `Nx` or `N/` turns a copy into an array [SU-2][SU-3].
   - *Why:* this is the fastest path from rough gesture to exact value, and it is HSET-02's "numpad only when needed" done right.
   - *VR:* while you hold a grip mid-pull, a value chip floats beside the hand. Press A and say "twenty-five mil", or tap the chip with the other hand's trigger for the numpad. After release, the chip lingers about 5 s at the hand for re-entry. Voice "times six" or "divide by six" makes an array from the last copy.

2. **Colour-coded inference with lockable directions** (best: SketchUp; also Rhino Ortho).
   - *What:* the hand's motion is classified against world and part axes, plus parallel or perpendicular to a hovered edge. The matching rail lights in the axis colour, and the user can lock it [SU-1].
   - *Why:* free 6-DoF hands are imprecise. Inference supplies precision without modes (UX-07, HSET-05 "faster and more exact").
   - *VR:* while dragging, push the *other* hand's thumbstick to lock: up = vertical (blue), left = part Y (green), right = part X (red), down = parallel/perpendicular to the last hovered edge. Release the stick to unlock. Coloured rails always show, and the lock adds a solid line.

3. **Hover-acquired tracking points** (best: Rhino SmartTrack; also SketchUp's "from point" inference).
   - *What:* dwelling briefly on an endpoint, midpoint or centre "captures" it. Tracking lines then appear whenever the cursor aligns with a captured point [RH-5].
   - *Why:* it aligns features to existing geometry (hole centres, edges) without building helpers.
   - *VR:* touch a point with the off-hand index tip, or ray-dwell about 300 ms, to capture it, shown as a small blue diamond. Up to 4 are captured, and the oldest drops off. A long B press with nothing active clears them, and X/Y stay undo/redo.

4. **Throwaway construction lines** (best: MoI; also SketchUp guides and Rhino guides).
   - *What:* press and drag (instead of click) while a point is being asked for, and you get a temporary line. Its midpoint and ends become snaps, and it vanishes when the command ends [MO-1][MO-2].
   - *Why:* in-air geometry has no paper to draw helpers on. Auto-cleanup avoids clutter.
   - *VR:* during any placement, the off-hand trigger press-drag-release stretches a glowing guide between the hands. It snaps, offers "division" snaps (halves, thirds), and is cleared at commit.

5. **Gumball with built-in extrude, cut, copy and typed values** (best: Rhino Gumball).
   - *What:* a widget on the selection whose arrows move, arcs rotate and squares scale. An extrude dot and a cut handle sit on the arrow. Click to type. Alt copies, Shift scales uniformly. It relocates and aligns to the object, the world or the view. Drag Strength sets the motion ratio [RH-1].
   - *Why:* one widget covers most edits and maps naturally to grabbing handles (HSET-02, UX-04).
   - *VR:* a gumball appears on the selected part or face. Grip an arrow to move, an arc to rotate, the end ball to extrude, the cut tab to cut through. Trigger-tap a handle to type. Hold the off-hand trigger *before* grabbing a handle to drag a copy. Grab the gumball centre with the off hand to relocate it. Stick-click toggles its alignment between part, world and view.

6. **One context-inferred Pull tool** (best: SpaceClaim Pull; also Fusion Press Pull and Plasticity's selection-dependent defaults).
   - *What:* the result follows what you grabbed:
     - a face offsets or extrudes it;
     - an edge pulled *inward* rounds it, with a chamfer toggle;
     - a profile extrudes;
     - a face plus a "driving" edge pivots or drafts;
     - Alt picking an axis revolves;
     - a point pulls into a curve, a curve into a face, a face into a solid [SC-1][SC-2][CT-1].
   - *Why:* fewer tools and fewer mode switches, and the same gesture vocabulary everywhere. This answers HSET-05 "extrusions and cuts are intuitive".
   - *VR:* Push/pull is a single mode. Grip a face and pull for extrude/offset, past the surface for a cut. Grip an edge and push it into the part for a fillet, with B toggling chamfer. Touch an edge with the off-hand trigger first, then pull the face, to pivot about that edge. Ray an axis with the off hand, then pull a profile, to revolve.

7. **"Up To" / match to existing geometry** (best: SpaceClaim Up To; also SketchUp's push/pull inference to a parallel face).
   - *What:* while pulling or moving, pick a target face, edge or point and the extent snaps to it [SC-1][SC-3][SU-2].
   - *Why:* it makes flush faces, aligned parts and through-to-face cuts exact without numbers. It is also the bridge to mating (Feature 17).
   - *VR:* while one hand pulls, aim the other hand's ray at a target and trigger. The extent locks "up to" the target, shown as a dashed link. Releasing the trigger before committing cancels the link.

8. **Drill-in selection plus selection conversion** (best: MoI drill-in; also Plasticity Ctrl+1…5, loops, parallel faces and Ctrl+T).
   - *What:*
     - The first click selects the body. A second click on the same body selects the face or edge under the pointer, and later picks stay at that level [MO-1].
     - Selections convert between levels: faces to edges to body [PL-1].
     - Alt picks loops, rings and **parallel faces** [PL-1].
     - Ctrl+T reselects the inputs of the last operation [PL-1].
   - *Why:* it solves VR's "which element did I mean?" problem without a selection-filter panel (UX-02 ambiguity).
   - *VR:* first trigger = body, second trigger on it = face or edge, and edges win only within a few millimetres. Flick the right stick up or down while something is selected to climb body ↔ face ↔ edge ↔ vertex. Double-trigger on a face = select all parallel or coaxial faces (all bolt holes). A "reselect last inputs" item sits on the wheel.

9. **Holes as live objects** (best: Tinkercad hole shapes; also SketchUp 2027 Procedural Subtract, Vectary's list Boolean and Womp's negative Goop).
   - *What:* any primitive can be a solid or a hole. Grouping subtracts, and ungrouping (or pulling the hole out) restores the parts. Cutters stay editable inputs [TC-2][SU-4][VE-3][WO-2].
   - *Why:* it is the most beginner-proof Boolean model. It matches HSET-04 ("placing a screw adds the holes automatically") and the existing Drill hole/pin features.
   - *VR:* a palette toggle, or a B press while holding a primitive, flips it to "hole" (translucent, striped). Dropping it into a part shows a live cut. The part lists its cutters and you can grab any of them to move or resize. Grip-yanking a cutter out of the part removes the cut. The backend keeps the cutters as features, so build123d rebuilds the subtraction.

10. **Plane from a face, or midplane between two faces** (best: Plasticity Space/midplane; also Rhino Auto CPlanes and the Tinkercad workplane).
    - *What:* select a face and press one key to make the drawing plane. Two opposite faces give a midplane. A face plus an edge sets the orientation [PL-4][RH-2][TC-4].
    - *Why:* HSET-05's cut workflow starts by "lining up a plane". Snapping that plane to faces and midplanes makes it exact, and midplanes give centred and symmetric features.
    - *VR:* the off-hand controller *is* the plane (a paddle). Bring it near a face and trigger to snap it flush, with an offset readout. Snap it between two parallel faces for the midplane. Hold the grip to keep the plane free-floating at the hand pose.

11. **Duplicate-and-repeat** (best: Tinkercad Ctrl+D; also SketchUp `3x`).
    - *What:* duplicate an item, transform it once, and each further duplicate repeats that same delta [TC-5].
    - *Why:* it gives linear, circular and spiral arrays with no array dialog, which suits hands.
    - *VR:* hold the off-hand trigger while grabbing to make a copy and place it. Then a "Repeat" wheel item, or voice "again ×5", reapplies the same move or rotation.

12. **Fill / delete-and-heal** (best: SpaceClaim Fill; also Onshape Delete Face).
    - *What:* remove a round, chamfer, hole or boss, and the surrounding faces extend to close the gap. "Select equal" grabs every matching feature [SC-4][CT-2].
    - *Why:* it simplifies imported STEP for FEA and CFD (Features 18–19) and undoes design decisions without history.
    - *VR:* select the feature, then "pluck": grip it and flick it away from the part. Ghost previews show the healed face before commit. Double-trigger selects all equal features first.

13. **Move a face, and the feature follows** (best: SpaceClaim Move on faces; also Onshape Move Face with "Reapply fillet").
    - *What:* grabbing a hole's cylinder moves the hole. Grabbing a boss face moves the boss. Fillets are re-applied [SC-3][CT-2].
    - *Why:* repositioning features is common and should not need a sketch edit.
    - *VR:* grip a hole's wall and slide it. It stays on the face plane, snaps to centre lines and captured tracking points, and shows live distances to the nearest edges as editable dimensions.

14. **Corner-grip box scaling with mirror-past-zero** (best: MoI Edit frame; also the Tinkercad handles).
    - *What:* corner grips scale about the centre or the opposite corner, and Shift scales in 2D. Dragging past the opposite side makes a mirrored copy [MO-2][TC-1].
    - *Why:* this is HSET-02's "grab opposing handles" generalised. The mirror trick is a free bonus.
    - *VR:* two-handed grip on opposite bounding-box corners stretches the box. Single-hand grip on a corner scales about the opposite corner, and a short B press switches to scaling about the centre. Crossing past the opposite face makes a mirrored copy, with a haptic tick at the crossing.

15. **Arithmetic and relative numeric entry** (best: MoI expressions; also Blender advanced input).
    - *What:* entries such as `15/4*2`, `+5`, `*2`, `/3`, mixed units and `<45` for an angle [MO-2][BL-3].
    - *Why:* engineers think in offsets ("2 mm more") and fractions (imperial).
    - *VR:* add `+`, `−`, `×`, `÷`, `(`, `)` and unit keys to the numpad. Voice "plus two millimetres", "half" and "three eighths inch" go through the same parser (DIM-02/03/05).

16. **Snap-base pick during a move** (best: Blender's B during a transform).
    - *What:* mid-move, choose *which point of the moving object* is the snapping point, then bring it onto a target. This gives vertex-to-vertex placement [BL-2].
    - *Why:* VR grabs hold objects at arbitrary points. Choosing the reference point turns rough placement into an exact one, and it underpins mating.
    - *VR:* while one hand holds a part, the other hand's trigger touches a corner, edge midpoint or hole centre *on the held part* to make it the snap base, shown with a magnet icon. Moving it then snaps that point to targets. Blender users found the timing confusing [BL-2], so allow picking the base before or during the grab.

17. **Context-default command on selection** (best: Plasticity, where selecting a face runs Push Face; also Fusion Press Pull).
    - *What:* selecting an element immediately arms its most likely edit [PL-6][CT-1].
    - *Why:* it removes a step for the most common action.
    - *VR:* a selected face shows its push arrow, a selected edge its fillet grip, a selected hole its diameter and depth dimensions. No tool pick is needed.

18. **Lightweight history: editable inputs and procedures** (best: SketchUp 2027 Procedures with "Explode to Inputs"; also Rhino Record History, MoI history and Blender modifiers).
    - *What:* results remember their inputs (profile curve, path, cutter, mirror source) and regenerate when those change. "Explode" freezes the result. Breaking a link warns the user [SU-5][RH-6][MO-1][BL-4].
    - *Why:* the reviews' biggest complaint about direct modellers is missing parametric history [SC-7][PL-12]. CAD-ADV-01 already wants linked mirror.
    - *VR:* a translucent "inputs" layer shows on demand (palette toggle). Grab a ghosted profile or path to edit it and the solid updates. Edits that would break the link show a warning toast and ask before proceeding.

19. **Copy along a path, curve array** (best: SketchUp 2027 Copy Along; also Plasticity/MoI curve arrays).
    - *What:* copies follow a path with editable spacing, and the path stays editable [SU-5][PL-8][MO-3].
    - *Why:* it suits cable clips, rivets and tread patterns, and pairs with HSET-05 hand-drawn paths.
    - *VR:* draw a path stroke (trigger-hold draw), select the part, then use "Copy along". Spacing is on the thumbstick. Grab path points later to reshape it.

20. **Push mode: extrude vs extend neighbours** (best: Rhino PushPull Extrude/Extend; also Plasticity Grow modes).
    - *What:* pushing a face either moves just that face (a step) or lengthens the adjacent faces (a taller wall) [RH-3][PL-6].
    - *Why:* it disambiguates the most common push/pull surprise.
    - *VR:* while pulling, press B to toggle "step" and "stretch", with the preview updating live. The current mode label shows at the hand.

21. **Tape measure that can drive geometry** (best: Tinkercad's ruler, where you type a measured value to move or resize; also the Blender Measure tool's face-to-face thickness and protractor, and SketchUp guides).
    - *What:* a measurement is also an input. Editing the distance moves the selected object [TC-3][BL-5].
    - *Why:* it closes the loop between inspection and edit, and matches DIM-01's on-part dimensions.
    - *VR:* stretch a tape between both index fingers or controller tips. It snaps to points and faces, and touching two parallel faces gives wall thickness. Trigger the readout to open the numpad, and the *selected* object moves to satisfy the new value. Pin the tape to keep it as a reference.

22. **Precision drag scaling ("drag strength")** (best: Rhino Gumball Drag Strength).
    - *What:* a hand-to-object motion ratio below 100% gives fine placement [RH-1].
    - *Why:* hand tremor sits around a millimetre. HSET-02 snaps to 1 mm, and sub-millimetre work needs gearing.
    - *VR:* while gripping, click the holding hand's thumbstick to toggle a 10:1 reduction. The off-hand grip is not used, because an empty left grip carries the workspace. The ratio shows at the hand, and stick fine-steps (0.1 mm) remain available.

23. **Live analysis while editing** (best: Ansys Discovery live simulation; also Tinkercad Sim Lab's static/dynamic toggles).
    - *What:* stress or flow results refresh as geometry is dragged. Sim objects toggle static or dynamic [SC-8][TC-6].
    - *Why:* the project already has FEA, CFD and physics (Features 17–19), and coupling them to direct edits is a differentiator. Tinkercad's simple static/dynamic toggle is the right UX for physics.
    - *VR:* an "analysis overlay" stays on while you pull, with coarse fast results and a "stale" badge until the full solve finishes (UX-11). Any part gets a pin toggle for static vs dynamic.

24. **Flick-release radial menus, context-aware and customisable** (best: Blender pie menus; also the Plasticity radial menu).
    - *What:* press, flick toward an item, release. Releasing without moving keeps the menu open. Menus nest and are user-definable [BL-6][PL-10].
    - *Why:* the build already uses this (right-stick wheel). The additions are context sensitivity, so a selected edge offers fillet/chamfer/fill, and a user-editable layout.
    - *VR:* keep the right-stick hold/flick/release wheel. Fill it by selection type, allow a second ring for nested menus, and persist the layout per user.

**Lower-priority ideas worth noting.**
- **Soft "goop" blend between bodies** (Womp): the precision equivalent is a union with an automatic blend fillet radius on the seam.
- **Cruise** (Tinkercad): a dragged part slides over other surfaces and stays seated on them. This is useful for placing hardware on curved housings and is essentially continuous surface-snap.
- **Combine with pick-to-delete pieces** (SpaceClaim, MoI Merge, SketchUp Split): slice with the HSET-05 plane, then point at a piece and throw it away.

---

## 4. Pain points to avoid

1. **Sticky or leaky geometry.** In SketchUp, loose faces merge with whatever they touch, and Solid Tools need closed volumes, which leads to Solid Inspector hunts [SU-4][SU-6]. *Avoid:* everything is a solid B-rep body. Merges are explicit. Report non-solid imports clearly (UX-11).
2. **Faceted "curves".** SketchUp approximates circles with polygons, and reviewers single this out [SU-9]. *Avoid:* keep the exact kernel geometry and show tessellation density as a display setting only.
3. **Silent history breakage.** Rhino history breaks if you control-point-edit a child, join or move it, and the warning is optional [RH-6]. *Avoid:* always warn before an edit severs a parametric link, and offer "edit the input instead".
4. **No history at all.** "Lacks parametric capabilities" is SpaceClaim's top complaint, and Plasticity is criticised for having no parameter-driven tools [SC-7][PL-12]. *Avoid:* record direct gestures as features, as Fusion Press Pull and Onshape Move/Delete Face do [CT-1][CT-2].
5. **Modifier-key soup.** Plasticity, Rhino and Blender depend on Ctrl, Alt and Shift chords and single-letter keys [PL-5][RH-1][BL-2]. VR has few buttons. *Avoid:* use context inference (items 6, 8 and 17) and the wheel instead of chorded modifiers. Keep at most one "modifier" (the off hand's trigger) per gesture.
6. **Timing-sensitive modal keys.** Blender's B snap base must be pressed after the transform starts, and users found that confusing [BL-2]. *Avoid:* order-independent gestures.
7. **Over-snapping and invisible snap state.** MoI deliberately shows one normal-snap line at a time "to avoid over-snapping" [MO-2]. Rhino and MoI provide a hold-to-disable key [RH-5][MO-1]. *Avoid:* cap the simultaneous candidates, show the active snap, and give a one-touch disable (UX-07).
8. **Selection ambiguity between edges and faces.** MoI prefers edges and tells users to zoom in to hit faces [MO-1]. Vectary allows only one element type at a time [VE-2]. *Avoid:* proximity-weighted picking, drill-in levels, and the existing magnification.
9. **Primitive-only ceiling.** Tinkercad users struggle to build wanted shapes from boxes and spheres [TC-7]. *Avoid:* keep primitives for beginners, but offer sketch-on-plane and push/pull (HSET-05) and curves early.
10. **Ordering rules hidden in a list.** Womp's Goop and Vectary's Boolean depend on scene-list order, and Womp's own guide contradicts itself on the direction [WO-2][VE-3]. *Avoid:* show cutter-to-target relationships spatially, as links or colour, not as list order.
11. **Commands that need a side panel.** MoI's command-options panel with Done/Cancel prompts works on desktop [MO-1]. In VR, a remote panel costs head turns. *Avoid:* put prompts and Done/Cancel at the hand.
12. **Feature drift and the precision ceiling of mesh tools.** Blender edits are destructive, and smoothing alters the surface. Reviewers advise doing engineering features in real CAD [BL-8]. *Avoid:* never let mesh or scan editing masquerade as dimensioned CAD (UX-11).
13. **Laggy heavy operations.** Browser tools lag (Womp, Vectary) [WO-3][VE-4], and Rhino 8 performance reports are mixed [RH-9]. *Avoid:* do kernel work asynchronously with provisional previews, and keep the frame rate decoupled from kernel latency.
14. **Opaque failures.** Fillets are "finicky" in Rhino [RH-10]. Plasticity 26.2 added failure highlighting for Boolean, Hollow and Thicken [PL-11]. *Avoid:* on a failed fillet, boolean or shell, highlight the offending edges or faces and suggest a valid range.
15. **Cumbersome re-creation from drawings in pure direct tools.** Discovery reviewers report this [SC-8]. *Avoid:* keep the dimension-first entry (typed or voice) alongside free pulling.
16. **Online dependency.** Tinkercad and Vectary need a connection [TC-7][VE-4]. *Avoid:* offline templates and local kernel paths remain important (Feature 03).

---

## 5. Caveats on this survey

- **Access limits:**
  - Current Ansys help pages sit under a "secured" path, so only the SpaceClaim table of contents was read. Pull, Move, Fill and Combine behaviour comes from PADT (2016) and DesignSpark Mechanical tutorials, which may differ from 2025–26 releases.
  - docs.blender.org and developer.blender.org returned HTTP 403. Blender facts come from search-result text of the official pages.
  - Tinkercad's help center is JavaScript-rendered. Its facts come from university and maker guides.
  - The fetch tool cached MoI's official help PDF (the v3 manual, still published) in the session's tool-results folder. Its text was extracted locally to read it. No installer or other file was downloaded.
- **Thin review evidence:** MoI (one G2 review), Vectary (about 8) and Plasticity (one trade review plus forum opinion). G2 and Capterra "pros/cons" are partly the sites' own AI-generated summaries.
- **Recency:** SketchUp 2027 (released 2026-10-21) and Plasticity 26.2 (2026-10-19) are very new. Their features are documented but no reviews of them were found.
- **Mappings:** the VR mappings in section 3 are assistant proposals. They have not been checked against the Quest build, comfort or the existing binding conflicts beyond the workbench guide (UX-09). They need owner review before becoming requirements.
