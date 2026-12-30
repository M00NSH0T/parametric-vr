# CAD gap review: common CAD features against what ParametricVR does today

Status: **assistant review, 2026-12-14. Findings and priorities are assistant recommendations, not owner decisions.**
Owner request: "review the user manuals for the most popular CAD software and ensure that all the common features are
truly present so I don't need to keep going in and finding these gaps one at a time".

Compared: SolidWorks, Autodesk Fusion, Onshape, Autodesk Inventor, FreeCAD, Shapr3D (desktop); Gravity Sketch and
ShapesXR (VR interaction). This builds on the [earlier survey](CAD_FEATURE_SURVEY.md) and does not repeat its tool profiles.

## Summary

ParametricVR has most *feature commands* a hobby or light engineering user expects (extrude, cut, revolve, loft, sweep,
shell, round, bevel, holes, booleans, history, mates, section, measure, drawing). The gaps are in three places:

1. **There is no real sketch.** A sketch is one closed shape (circle, rectangle, polygon or freehand loop) placed at a
   fixed point. There are no lines, arcs, trim, offset, projected edges, construction lines, constraints or dimensions
   to edges. Every desktop tool reviewed treats these as the base of part modelling.
2. **Nothing refers to existing geometry.** Features store absolute coordinates in the part's frame. Snaps use the whole
   part's bounding box, not the face or its edges. A hole placed "10 mm from this edge" does not stay there when the
   part changes, and a flange made by an earlier feature offers no edges to snap to.
3. **Imported and assembled work is thin.** An imported STEP becomes a display mesh that no exact feature can touch;
   there are no hide/show, distance or angle mates, user joint limits, reference planes, or feature reorder.

The earlier survey marked about a dozen rows ✓ that are Partial by the test "does it work on any face, of any part,
and survive later edits" (listed in [Where the earlier survey overstated](#where-the-earlier-survey-overstated)).

## How this was checked

- **Verified in code:** the file:line was read in the working tree on 2026-12-14 (branch `feature/contact-wing-hinge`,
  with uncommitted changes, so line numbers may shift). Paths are under `unity-app/Assets/Scripts/` or `backend/app/`.
- **Verified by absence:** a search of all C# and backend source found no implementation. Marked "(search)".
- **Inferred:** follows from code that was read, but the behaviour itself was not run. Marked "(inferred)".
- Nothing was run: no Unity, no backend, no tests, no headset. Headset behaviour is therefore inferred throughout.
- Competitor links: pages marked † were fetched and read; the others appeared in search results on the vendor's
  official help site and were not fetched (FreeCAD's wiki and several Autodesk pages block automated reading).

Status: **Present** = works generally · **Partial** = works in limited cases (stated) · **Missing**.
Priority: **P1** blocks making real parts · **P2** common workflow friction · **P3** nice to have.

## The four problems reported on 2026-12-14

| # | Report | Cause | Evidence | State |
|---|---|---|---|---|
| 1 | After sketching on a thin plate and extruding a flange, the flange's faces cannot be picked | Face picking is switched off whenever the sketch tool is open, and after Done the tool stayed open waiting for the next plane | `Interaction/FeaturePick.cs:403` (`Blocked` includes `SketchTool.Active`); `Interaction/SketchTool.cs:1863-1870` | **Verified.** A fix is already in the working tree (a sketch started from a face now closes after Done). Not headset-tested |
| 1b | Same symptom, second cause | An edge within 1.2 % of the ray's reach (at least 1.5 mm) wins over the face. At 30 cm that is 3.6 mm each side, so a face narrower than about 7 mm (the edge of a thin plate or flange) can never be picked as a face | `Interaction/FeaturePick.cs:161-169` | **Verified in code; effect inferred.** Not fixed. `FacesOnly` exists but is used only by Hollow (`SelectionBar.cs:394`) |
| 1c | Same symptom, third cause | The sketch plane's origin, and a placed hole, jump to the *whole part's* bounding-box centre line when within 8 % of the part's size. On a 200 mm plate a pick up to 16 mm from the centre line moves there, which can be off a small flange | `Interaction/SketchTool.cs:508-509`; `UI/CadToolsPanel.cs:88-92` | **Verified in code; effect inferred.** Not fixed |
| 2 | Save on a fresh blank session overwrote the last project | The open project's name was kept in PlayerPrefs across launches while the workspace started empty | `Core/Projects.cs:49-62`, `77-82` | **Verified.** Fixed in the working tree: `Current` is per run; untitled Save opens the name prompt. Remaining: see Files table |
| 3 | Sketch edge snapping is finicky | Sketch points snap to six lines only: the min, centre and max of the part's bounding box in u and v. Real face edges, hole centres, vertices and midpoints are not snap targets. The snap is off entirely when the plane is not square to the part's axes. Tolerance is 1.5 mm (3 mm with left trigger), measured in part millimetres, so it is under a millimetre of hand travel when the view is not magnified | `Interaction/SketchTool.cs:326-336` (six lines, axis-aligned only), `1243-1247` (tolerance) | **Verified.** On an L-shaped part or a flange, the edges you see are not where the snaps are |
| 4 | No sketch offsets or constraints to edges | Not implemented. The sketch tool has four shape kinds and no entity, relation or reference-dimension types. A feature stores `point_mm` in the part frame | `Interaction/SketchTool.cs:142-146` (all enums); `cad_operations.py:35-37`, `63-73`; `cad_ops_runtime.py:410-446` | **Verified** |

## Gap tables

### Sketching

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| Lines, arcs, points, splines as separate entities forming a profile | All: chained line/arc/spline tools ([Onshape sketch tools](https://cad.onshape.com/help/Content/Sketch/sketch_tools.htm), [FreeCAD Sketcher](https://wiki.freecad.org/Sketcher_Workbench)) | **Missing.** One closed shape per sketch: circle, rectangle (corner radius), regular polygon, freehand loop sent as a polyline. `SketchTool.cs:143`; `cad_ops_runtime.py:424-446` | No L, T, slot-with-arc-ends, bracket outline or any profile mixing straight and curved sides except by freehand (inexact) or several features | P1 |
| Several shapes or holes in one sketch; pick a region | All: nested loops, pick regions ([Onshape extrude](https://cad.onshape.com/help/Content/PartStudio/extrude.htm)†) | **Missing.** One loop, no inner loops (`SketchTool.cs:171-172`) | A plate with four holes is five features | P1 |
| Trim and extend | [Fusion trim/extend](https://help.autodesk.com/view/fusion360/ENU/?guid=SKT-TRIM-EXTEND), [SolidWorks trim](https://help.solidworks.com/2024/English/SolidWorks/sldworks/c_Trim_Entities.htm) | **Missing** (search) | Cannot build a profile from overlapping shapes | P2 |
| Offset entities | [Onshape offset](https://cad.onshape.com/help/Content/Sketch/offset.htm), [SolidWorks offset](https://help.solidworks.com/2024/English/solidworks/sldworks/t_Using_Offset_Entities.htm) | **Missing** (search). Owner report 4 | No "pocket 3 mm inside this outline", no even wall or lip | P1 |
| Project / convert / use edges of the part | [Onshape Use](https://cad.onshape.com/help/Content/sketch-tools-use.htm), [SolidWorks Convert Entities](https://help.solidworks.com/2018/English/solidworks/sldworks/t_Using_Convert_Entities.htm) | **Missing** (search) | Cannot reuse a face outline or a hole as sketch geometry | P1 |
| Construction geometry | [Onshape construction](https://cad.onshape.com/help/Content/Sketch/construction.htm), [Shapr3D](https://support.shapr3d.com/hc/en-us/articles/7874244766748-Make-construction) | **Missing** (search); listed as planned S4 in the survey | No centre lines, bolt-circle guide, or mirror line | P2 |
| Constraints: coincident, parallel, perpendicular, tangent, equal, horizontal/vertical, fix | [SolidWorks relations](https://help.solidworks.com/2018/english/Solidworks/sldworks/c_Description_of_Sketch_Relations.htm), [Onshape constraints](https://cad.onshape.com/help/Content/Sketch/working_with_constraints.htm) | **Missing.** No solver; "constrain" does not occur in `SketchTool.cs`. The survey also lists this as the largest gap | Shapes cannot be tied to each other or to the part | P1 |
| Driving dimensions, including distance from an edge (0 = aligned) that hold when other geometry changes | [Onshape dimension](https://cad.onshape.com/help/Content/Sketch/dimension.htm)†, [SolidWorks Smart Dimension](https://help.solidworks.com/2026/english/SolidWorks/sldworks/t_Dimensioning_a_2D_Sketch.htm) | **Partial.** Size and depth are typed on chips and stay editable as part values. Position is an absolute x, y, z in the part frame (`SketchTool.cs:1696`, `1877`; `cad_operations.py:35`). No dimension to an edge, face or other feature | Widen the plate and the hole stays where it was instead of 10 mm from the edge. Owner report 4 | P1 |
| Snaps and inference (endpoint, midpoint, centre, on-edge, parallel, tangent) with auto-constraints | [SolidWorks sketch snaps](https://help.solidworks.com/2024/english/SolidWorks/sldworks/c_Sketch_Snaps.htm), [Onshape inferencing](https://cad.onshape.com/help/Content/Sketch/automatic_inferencing.htm) | **Partial.** 0.5 mm grid, plus the part's bounding-box min/centre/max lines when the plane is square to the part (`SketchTool.cs:326-336`, `1243-1253`). No snap to real edges, vertices, hole centres or other features. Owner report 3 | Snaps disagree with visible edges on any non-box part | P1 |
| Sketch on any flat face, including faces made by earlier features | All ([Onshape sketch basics](https://cad.onshape.com/help/Content/Sketch/sketch_basics.htm)) | **Partial.** Any face under the ray takes the plane (`SketchTool.cs:437-446`, `503-518`). Limits: narrow faces lose to their edges (1b); origin jumps to the part centre (1c); no snaps to that face's edges | Owner report 1 | P1 |
| Reopen a sketch to edit its shape | All: Edit Sketch from the tree | **Partial** (inferred). Values change by number (click the feature, or History). The shape kind, freehand points and plane cannot be changed after Done; no graphical re-edit | A wrong outline means Remove and redraw | P2 |
| Sketch text, slots, ellipses, mirror and pattern inside a sketch | Common sketch tools in all six | **Missing** (search). Slots exist only as the Holes page's "Cut slot" | | P3 |

### Part features

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| Extrude / cut from a face or sketch | [Onshape extrude](https://cad.onshape.com/help/Content/PartStudio/extrude.htm)† | **Partial.** Works on exact parts and convertible templates (`SketchTool.cs:1693-1711`; `cad_ops_runtime.py:449-474`). Refused on imported meshes. One profile; no draft angle, no symmetric or two-direction, no thin/offset extrude | | P2 |
| End conditions: blind, up to face / next, through all | [SolidWorks extrude](https://help.solidworks.com/2026/english/SolidWorks/Sldworks/r_extrude_propertymanager.htm), [Fusion extrude](https://help.autodesk.com/view/fusion360/ENU/?guid=SLD-REF-EXTRUDE) | **Partial.** Up-to and through are found while dragging, parallel faces only, then stored as a plain depth (`SketchTool.cs:92-139`; `extrude_mm` in `cad_operations.py:69`). Holes store depth 0 = through (`cad_operations.py:38`) | "Through all" on a sketched cut stops being through when the part gets thicker | P2 |
| Revolve (add and cut, on the part) | [Onshape revolve](https://cad.onshape.com/help/Content/PartStudio/revolve.htm)† | **Partial.** Revolve always makes a new part (`cad_operations.py:431`; guide line 56). Revolve-cut exists only as Groove on a cylindrical face (`cad_ops_runtime.py:333`) | No turned boss or countersunk recess on an existing part without a boolean afterwards | P2 |
| Sweep | [Onshape sweep](https://cad.onshape.com/help/Content/PartStudio/sweep.htm)† | **Partial.** Path is drawn by hand in the air; profile is a circle or rectangle only (`cad_operations.py:121-125`; `SketchTool.cs:1500-1506`). No sketched path, no arbitrary profile, no sweep-cut | Fine for pipes and handles; not for a precise rail or gasket groove | P2 |
| Loft | [Onshape loft](https://cad.onshape.com/help/Content/PartStudio/loft.htm) | **Partial.** Up to 8 sections, new part only, no guide curves (`cad_operations.py:453-476`) | | P3 |
| Shell | [Onshape shell](https://cad.onshape.com/help/Content/PartStudio/shell.htm)† | **Present** on exact parts (`cad_ops_runtime.py:149`; picked open faces `cad_operations.py:76-80`) | | - |
| Fillet and chamfer | [Onshape fillet](https://cad.onshape.com/help/Content/PartStudio/fillet.htm), [Shapr3D](https://support.shapr3d.com/hc/en-us/articles/7874402399900-Chamfer-Fillet) | **Present** for constant radius / equal chamfer: picked edges, all edges of a face, or edge classes (`cad_ops_runtime.py:44-91`). Picked edges are found again by nearest point within 3 mm, so they can be lost after an earlier feature changes (`:52-58`). No variable radius, no two-distance chamfer | | P3 |
| Draft | [Onshape draft](https://cad.onshape.com/help/Content/PartStudio/draft.htm)† | **Partial.** "Taper" drafts every vertical flat or cylindrical face about the base plane; no face choice, no neutral plane choice (`cad_ops_runtime.py:92-107`) | Cannot draft one wall or a pocket | P3 |
| Rib | [Onshape rib](https://cad.onshape.com/help/Content/rib.htm), [Fusion rib](https://help.autodesk.com/view/fusion360/ENU/?contextId=MODEL-RIB-CMD) | **Missing** (search; not in the operation list `cad_operations.py:17`) | Ribs need a sketch-and-extrude up to a wall, which itself needs up-to-face on non-parallel faces | P3 |
| Hole wizard: simple, counterbore, countersink, standard sizes, tapped | [SolidWorks Hole Wizard](https://help.solidworks.com/2026/English/SolidWorks/sldworks/c_Hole_Wizard_Overview.htm), [Onshape hole](https://cad.onshape.com/help/Content/PartStudio/hole.htm)† | **Partial.** Plain, counterbore, countersink with editable sizes (`cad_operations.py:42-46`). Standard clearance and tap-drill sizes only through the Fasten tool. Position is absolute and snapped to the bounding-box centre or a 0.5 mm grid (`CadToolsPanel.cs:86-95`). No "pick a screw size" on the Holes page, no hole on a sketch point | | P2 |
| Threads | [Fusion hole and thread](https://help.autodesk.com/cloudhelp/ENU/Fusion-Model/files/SLD-HOLE-THREAD.htm) | **Partial.** External thread only on a cylinder whose diameter matches, starting at the part origin; internal modelled thread only via AI/MCP (`cad_ops_runtime.py:108-117`; guide line 176). No cosmetic thread | | P3 |
| Linear and circular pattern of features | [Onshape linear](https://cad.onshape.com/help/Content/PartStudio/linear_pattern.htm), [circular](https://cad.onshape.com/help/Content/PartStudio/circular_pattern.htm)† | **Partial.** Holes, slots and pins: bolt circle, copies round the part's vertical axis, mirror across centre planes (`cad_operations.py:50-58`). Whole part: row or circle (`cad_ops_runtime.py:184`). A sketched extrude or cut, a round or a groove cannot be patterned; no linear pattern of a feature; no two-direction grid | A row of slots or a grid of holes is made one at a time | P1 |
| Pattern along a path | [SolidWorks curve-driven](https://help.solidworks.com/2019/English/SolidWorks/sldworks/t_curve_driven_pattern_overview.htm), [Onshape curve pattern](https://cad.onshape.com/help/Content/PartStudio/curve_pattern.htm) | **Partial.** Path copy places copies of whole parts along a hand-drawn path (`Interaction/PathCopy.cs`); not features, not linked to the source (inferred) | | P3 |
| Mirror feature or body about any plane or face | [Onshape mirror](https://cad.onshape.com/help/Content/PartStudio/mirror.htm), [SolidWorks mirror](https://help.solidworks.com/2024/english/SolidWorks/sldworks/t_mirroring_features_general.htm) | **Partial.** Whole part about its own XY, XZ or YZ plane with an offset; linked symmetry keeps one side (`cad_ops_runtime.py:34-43`; `cad_operations.py:18-21`). No mirror about a picked face; no mirror of one feature except holes/pins | | P2 |
| Booleans | [Onshape boolean](https://cad.onshape.com/help/Content/PartStudio/boolean.htm)†, [Fusion combine](https://help.autodesk.com/view/fusion360/ENU/?guid=SLD-COMBINE) | **Present** between two exact parts (`cad_operations.py:91-97`, `386`). No "keep tool" option seen (inferred); refused for imported meshes | | P3 |
| Reference planes, axes, points | [Onshape plane](https://cad.onshape.com/help/Content/PartStudio/plane.htm)† (offset, 3-point, mid, angle, tangent), [Fusion construct](https://help.autodesk.com/view/fusion360/ENU/?guid=SLD-CONSTRUCT-TOOLS), [Inventor work features](https://help.autodesk.com/cloudhelp/2026/ENU/Inventor-Help/files/GUID-045A1EA5-DCEF-4998-B832-DB2B2C8CF7F5.htm) | **Missing** as saved objects. The sketch plane can be aimed freely, flush on a face, or midway between two parallel faces (`SketchTool.cs:460-486`), but it is not stored, named, typed as "offset 12 mm from this face", or reusable. No axes or points (search) | Cannot sketch at a set distance from a face or at an angle to it and get back to that plane later | P1 |
| Equations and global variables | [Onshape variable](https://cad.onshape.com/help/Content/PartStudio/variable.htm)†, [Fusion parameters](https://help.autodesk.com/cloudhelp/ENU/Fusion-Model/files/SLD-MODIFY-PARAMETERS.htm), [Shapr3D variables](https://support.shapr3d.com/hc/en-us/articles/18763796906396-Parametric-design-with-variables-and-expressions) | **Present.** Named variables, expressions, links to dimensions of the same part, saved and undoable (`UI/Variables.cs:15-38`; `Core/WorkspaceState.cs:73`, `239`). An expression cannot refer to another part's dimension or to measured geometry (inferred from `Variables.cs:20`) | | P3 |
| Feature tree: edit, rename, delete, reorder, suppress | [SolidWorks FeatureManager](https://help.solidworks.com/2026/English/SolidWorks/sldworks/c_featuremanager_design_tree_overview.htm), [Onshape feature list](https://cad.onshape.com/help/Content/PartStudio/features_and_parts_lists.htm), [Fusion timeline](https://help.autodesk.com/view/fusion360/ENU/?guid=ASM-USE-TIMELINE) | **Partial.** History lists features with values; Suppress / Restore (`UI/PartsLibraryPanel.cs:282-330`). No reorder, no delete, no rename (search). Limit of 24 features per part (`cad_operations.py:186-187`) | A real part reaches 24 features quickly; then nothing more can be added | P1 |
| Rollback bar: insert a feature earlier in history | [SolidWorks rollback bar](https://help.solidworks.com/2026/english/SolidWorks/sldworks/c_rollback_bar.htm) | **Partial.** "Roll back" suppresses later features (`PartsLibraryPanel.cs:319-323`). A feature added while rolled back is appended at the end, not inserted (inferred from `cad_operations.py:185-188`, which always wraps the current build) | | P2 |
| Rebuild errors shown per feature | All: failed features flagged in the tree | **Partial** (inferred). A failed edit keeps the last good shape and reports text (guide line 49, 172); History does not mark which feature failed | | P2 |
| Multi-body parts, split body | Fusion, SolidWorks, Onshape | **Missing** (search). An extrusion that does not touch the part is refused (`cad_ops_runtime.py:466-467`) | | P3 |
| Sheet metal, surfacing | Common in the larger tools | **Missing**; deferred in the survey | | P3 |

### Direct editing

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| Push/pull a face | [Fusion Press Pull](https://help.autodesk.com/cloudhelp/ENU/Fusion-Model/files/SLD-MODIFY-SOLID-BODY.htm) | **Partial.** Flat faces of exact parts only, by a typed distance (`cad_ops_runtime.py:312-330`). Drag grips drive only named template dimensions (`Interaction/FacePushPull.cs:21`) | | P2 |
| Move / rotate / offset a face, works on imports | [Onshape move face](https://cad.onshape.com/help/Content/PartStudio/move_face.htm)† | **Partial.** Offset of flat faces only. No rotate, no curved faces (no "make this hole bigger" on an import). **Not on imported parts:** an imported STEP, STL, OBJ or GLB is a mesh and every exact operation is refused (`UI/CadToolsPanel.cs:289-292`; `IO/ImportManager.cs:105-136`; `step_import.py:13-30`). The guide (line 30) and the survey §5 say Pull works "on imported parts too"; the code does not support that | Supplier STEP files cannot be modified at all | P1 |
| Delete face and heal | [Onshape delete face](https://cad.onshape.com/help/Content/PartStudio/delete_face.htm)†, [SolidWorks delete face](https://help.solidworks.com/2022/english/SolidWorks/sldworks/HIDD_DELETE_FACE.htm) | **Missing** for faces. "Remove" suppresses a feature the app itself made (`FeaturePick.cs:199-202`) | | P3 |

### Assemblies

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| Mate / joint kinds | [Onshape mates](https://cad.onshape.com/help/Content/Assembly/mates.htm): fastened, revolute, slider, cylindrical, pin-slot, planar, ball, parallel; [Fusion joints](https://help.autodesk.com/cloudhelp/ENU/Fusion-Assemble/files/GUID-8818AE31-958A-4A59-989B-9875A174C67A.htm) | **Partial.** Revolute, slider, cylindrical, planar (fixed relationship), plus fastened by the Fasten tool (`Interaction/AssemblySystem.cs:473`; kinds found by search). No ball, pin-slot, parallel, tangent, distance or angle mate | Cannot hold two faces 5 mm apart or at 30° as a mate; Measure → Set moves a part once but does not hold it (`InspectTools.cs:126-134`) | P2 |
| Joint limits | [SolidWorks limit mates](https://help.solidworks.com/2022/english/SolidWorks/sldworks/t_Limit_Mates_SWassy.htm), [Fusion joint limits](https://help.autodesk.com/view/fusion360/ENU/?contextId=ASM-JOINT-LIMIT) | **Partial.** Slider travel from the stroke (`AssemblySystem.cs:474`); a servo is fixed at ±90° (`RobotDrives.cs:99`). No user min/max on a revolute joint (search) | A hinge or lid cannot be given stops | P2 |
| Interference detection | [SolidWorks](https://help.solidworks.com/2021/English/SolidWorks/sldworks/c_Interference_Detection.htm), [Onshape](https://cad.onshape.com/help/Content/View/interference_detection.htm) | **Present** as a point-sampling check on meshes with red markers (`InspectTools.cs:240-313`). No interference volume | | P3 |
| Exploded views | [Onshape](https://cad.onshape.com/help/Content/exploded_views.htm), [SolidWorks](https://help.solidworks.com/2024/english/swconntutorial/t_creating_exploded_view.htm) | **Present** as automatic spread and two-hand explode (`InspectTools.cs:144-175`). No saved or hand-edited steps (inferred) | | P3 |
| BOM | [SolidWorks BOM](https://help.solidworks.com/2026/english/swtutorialonline/t_inserting_BOM.htm) | **Partial.** On-screen parts list with count, mass and price (`PartsLibraryPanel.cs:449-456`). No export to CSV or onto a drawing (search), no part numbers | | P3 |
| Sub-assemblies, patterns of components, replace component | All | **Partial.** Group is a handling group, not a sub-assembly (`Core/SpatialSelection.cs:38-46`); Fill holes repeats a screw. No replace | | P3 |
| Assembly STEP export | All | **Missing** (inferred). STEP export is the selected part only (`IO/ExportManager.cs:72-93`); 3MF and STL carry several parts | Cannot hand an assembly to another CAD tool | P2 |

### Measurement and inspection

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| Measure | [SolidWorks Measure](https://help.solidworks.com/2021/english/Solidworks/sldworks/HIDD_MEASURE.htm), [Shapr3D](https://support.shapr3d.com/hc/en-us/articles/7874465678236-Measure): pick an edge, face or hole and read length, radius, diameter, area, angle | **Partial.** Two-point rulers with corner and hole-centre snap, ΔX/ΔY/ΔZ, face gap or angle (`InspectTools.cs:54-70`, `100-110`). No single-pick edge length, radius, diameter or area; no midpoint or edge snap | "What radius is this?" has no answer | P2 |
| Section view | [SolidWorks section](https://help.solidworks.com/2026/English/SolidWorks/sldworks/HIDD_DVE_DYNAMIC_SECTION.htm), [Shapr3D](https://support.shapr3d.com/hc/en-us/articles/13079202547868-Section-View-and-Isolate) | **Present**: one grabbable plane, cut faces coloured (`Interaction/SectionView.cs:10-17`). One plane only; cannot be set flush to a face or at a typed offset (inferred) | | P3 |
| Mass properties | [Onshape mass properties](https://cad.onshape.com/help/Content/View/mass_properties_tool.htm): mass, volume, area, centre of mass, inertia | **Partial.** Mass only, in the parts list, from mesh volume × density (`AssemblySystem.cs:349-355`, `403-411`). No volume, surface area, centre of mass or inertia readout (search) | Needed for the drone and car work (balance) | P2 |

### Drawings

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| Views | [Onshape drawings](https://cad.onshape.com/help/Content/Drawing/drawing_basics.htm), [FreeCAD TechDraw](https://wiki.freecad.org/TechDraw_Workbench): chosen views, sections, details | **Partial.** Fixed A3 sheet: front, top, right, isometric (`drawings.py:214-379`). One part; no section or detail views, no assembly drawing, no choice of sheet or scale | | P3 |
| Dimensions | [Onshape drawing dimensions](https://cad.onshape.com/help/Content/Drawing/dimensions.htm) | **Partial.** Overall sizes and hole callouts are automatic (`drawings.py:93-150`, `179-193`). No feature dimensions, tolerances or user-placed dimensions (also noted in survey §5) | A drawing cannot fully define a part for a machinist | P2 |
| Export | [Onshape export](https://cad.onshape.com/help/Content/Drawing/exporting_a_drawing.htm), [Fusion](https://help.autodesk.com/view/fusion360/ENU/?guid=DWG-EXPORT-PDF): PDF, DWG, DXF | **Partial.** SVG only (`drawings.py:427-430`). No PDF; no DXF of a face or sketch for laser cutting (search) | | P2 |

### Files and projects

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| New, Open | All | **Present** (`Core/Projects.cs:149`, `177`); both undoable. No warning about unsaved changes on New, Open or Exit app (search: no dirty check; guide line 22) | Work since the last save can be lost by Exit | P2 |
| Save vs Save As; untitled Save acts as Save As | [SolidWorks Save As](https://help.solidworks.com/2024/english/SolidWorks/sldworks/AFX_HIDD_FILESAVE.htm), [Gravity Sketch save menu](https://help.gravitysketch.com/hc/en-us/articles/5912513701789-Save-Export-Menu) | **Present after today's fix** (`Projects.cs:77-82`, `97-104`; Save As never overwrites another project). Two leftovers: voice "save project" and the AI's save write a dated project without asking when untitled (`Projects.cs:84-88`, `Voice/VoiceCommands.cs:88`); voice "load workspace" and the AI's load reopen the *last* project from an earlier run (`Projects.cs:169-175`), after which Save goes to that project. Both are by design but worth an owner look | | P3 |
| Rename, delete, duplicate a project | All | **Partial.** Duplicate by Save As. No rename or delete (search of `Projects.cs` and `PartsLibraryPanel.cs`) | Test projects pile up | P2 |
| Autosave and recovery | [SolidWorks auto-recover](https://help.solidworks.com/2026/english/solidworks/sldworks/HIDD_OPTIONS_BACKUPS.htm), [Gravity Sketch autosaves](https://help.gravitysketch.com/hc/en-us/articles/5902579394461-What-are-AutoSaves-and-where-can-I-find-them) | **Partial.** One `autosave.json` every two minutes for whatever is open, without the project name or AI chat (`Interaction/ProductivityTools.cs:28`, `91-102`). It is offered only on the Versions page (`PartsLibraryPanel.cs:352-356`); nothing offers it at launch after a crash (search) | After a crash the user must know to look in Versions | P2 |
| Versions | [Onshape versions and history](https://cad.onshape.com/help/Content/Document/versions_and_history.htm)† | **Present**: last 20 per project, restore or branch to a new project (`ProductivityTools.cs:13-60`). No compare | | P3 |
| Import formats | [Fusion formats](https://help.autodesk.com/view/fusion360/ENU/?guid=TPD-SUPPORTED-FILE-FORMATS), [Shapr3D](https://support.shapr3d.com/hc/en-us/articles/7874523890076-Supported-file-types) | **Partial.** STL, OBJ, GLB, STEP (`IO/ImportManager.cs:71-77`). STEP arrives as a mesh preview, limited to 20 MiB, not as an editable solid (`ImportManager.cs:107-136`). No IGES, DXF, SVG, 3MF import | See Direct editing | P1 |
| Export formats | Same | **Partial.** STL, STEP (exact parts only, one part), 3MF, SVG drawing (`IO/ExportManager.cs:45`, `72-93`, `116`, `211`; backend `main.py:241-244`). No DXF, OBJ/GLB, IGES | | P2 |
| Units | [SolidWorks units](https://help.solidworks.com/2022/English/SolidWorks/sldworks/HIDD_OPTIONS_UNITS_NEW.htm) | **Present**: mm / inch display, typed units converted (guide "Unit systems"; `Core/DisplayUnits.cs`). An app preference, not saved per project (inferred) | | P3 |

### Undo, selection, visibility, appearance

| Feature | What competitors do | ParametricVR | User impact | Pri |
|---|---|---|---|---|
| Undo / redo | [ShapesXR](https://learn.shapesxr.com/basics/undo-redo): unlimited; [Gravity Sketch](https://help.gravitysketch.com/hc/en-us/articles/5912754499997-Delete-Undo-and-Move-Through-Timeline-History): scrub history | **Partial.** Whole-workspace snapshots, 24 steps, lost when the app closes, not recorded while physics runs (`Core/WorkspaceState.cs:274-279`) | 24 steps go quickly when each grip drag is one | P2 |
| Selection filters (face / edge / vertex / body) | [SolidWorks selection filter](https://help.solidworks.com/2024/English/solidworks/sldworks/r_Selection_Filter_selection.htm) | **Partial.** Edge-or-face is decided by distance from the ray (`FeaturePick.cs:161-169`); a faces-only mode exists but only inside Hollow (`SelectionBar.cs:394-397`). No vertex picking, no user filter | Cause 1b above | P1 |
| Multi-select | [ShapesXR basic manipulation](https://learn.shapesxr.com/objects-manipulation/basic-manipulation), [Gravity Sketch selection](https://help.gravitysketch.com/hc/en-us/articles/11430161933341-Selection-Tool) | **Present** for parts (Multi, sweep, Select similar: `SpatialSelection.cs:17-31`; `PointerManager.cs:116-119`), several edges, several faces. Face and edge picking is off while Multi is on (`FeaturePick.cs:403`). No box/volume select | | P3 |
| Hide / show / isolate, transparency | [Onshape lists](https://cad.onshape.com/help/Content/PartStudio/features_and_parts_lists.htm) (eye toggle), [Shapr3D isolate](https://support.shapr3d.com/hc/en-us/articles/13079202547868-Section-View-and-Isolate) | **Missing** (search for hide, isolate, visibility: none) | Inner parts of an assembly can be reached only by exploding or sectioning | P1 |
| Parts list / tree of the assembly to select from | All | **Missing** as a selectable list (the parts list is a read-only count; inferred from `PartsLibraryPanel.cs:449-460`) | A part inside another cannot be selected | P2 |
| Colours and appearance | Common; per face in SolidWorks, Fusion, Onshape | **Present** per part: colours and materials that set density (`PartsLibraryPanel.cs:436-446`). No per-face colour (inferred) | | P3 |
| VR snapping modes and grid | [ShapesXR snapping](https://learn.shapesxr.com/objects-manipulation/snapping) (world / object / all, adjustable grid, surface magnet), [Gravity Sketch snapping](https://help.gravitysketch.com/hc/en-us/articles/5912976033693-Snapping) | **Partial.** Grip step choice (Analyze → Snap), axis inference, snap on release for pins and faces. Sketch snap step is fixed at 0.5 mm / 1 mm with no setting and no visible grid (`SketchTool.cs:1250-1253`) | | P2 |
| VR measure as an editable object | [Gravity Sketch measurement](https://help.gravitysketch.com/hc/en-us/articles/5912916536605-Measurement-Tool), [ShapesXR measure](https://learn.shapesxr.com/objects-creation/measure-tool) | **Present** (rulers persist and can drive a move) | | - |

## Where the earlier survey overstated

Rows marked ✓ in [CAD_FEATURE_SURVEY.md §1](CAD_FEATURE_SURVEY.md) that are Partial on inspection:

| Survey row | What the code actually supports |
|---|---|
| Extrude / cut from a sketch profile ✓ | One closed primitive per sketch at an absolute position |
| Sweep ✓ | Hand-drawn path, circle or rectangle profile |
| Revolve ✓, Loft ✓ | New part only; no revolve or loft onto or out of an existing part |
| Fillet, chamfer, taper/draft ✓ | Draft is all vertical faces at once |
| Linear / circular patterns ✓ | Whole-part arrays and hole patterns; sketched features cannot be patterned |
| Mirror ✓ | Whole part about its three principal planes |
| Push/pull ✓ "of any part", §5 "also on imported parts" | Exact parts only; imports are meshes and are refused |
| Editable feature history with suppress / rollback ✓ | No reorder, delete, rename or insert; 24-feature limit |
| Mates / joints with limits ✓ | Slider stroke and a fixed servo range only |
| Measure ✓ | Two-point only |
| Mass properties ✓ | Mass only |
| Version history / autosave ✓ | Autosave is one file with no launch recovery |
| STEP / STL exchange ✓ | STEP import is a mesh preview; STEP export is one exact part |
| S10 plane from a face, midplane ✓ | Transient: the plane is not saved or reusable |

## Top 15 to build next (ranked)

Ranked by how often the gap stops an ordinary part from being made, then by how much later work depends on it.

1. **Snap to real geometry in the sketch and hole tools.** Use the picked face's own edges, vertices, edge midpoints
   and hole centres (the edge graph already exists in `FeaturePick.Analyse`), not the part's bounding box. Scale the
   tolerance with reach as face picking does. Fixes report 3 and cause 1c.
2. **Face / edge filter on the selection bar** (and narrow-face handling), so thin plate edges and flanges can be picked.
   Fixes cause 1b.
3. **Position dimensions to edges.** Store a feature's position as distances from two chosen edges or faces of the part
   (0 = flush, or centred), resolved in the kernel at rebuild. This is report 4 and does not need a full solver.
4. **Offset** of a face outline or a sketched shape (pocket inset, lip, even wall).
5. **Project / use edges**: take a face outline, hole or edge into the sketch as geometry.
6. **Multi-entity sketch**: lines and arcs chained into a closed profile, with more than one loop per sketch.
7. **Constraints on that sketch**: horizontal/vertical, coincident, parallel, perpendicular, equal, tangent, fix, with
   driving dimensions. Items 3 to 6 are the steps toward it; a solver library is the likely route.
8. **Saved reference planes**: offset from a face by a typed distance, at an angle, through three points; listed in
   History and reusable.
9. **Imported STEP as an exact solid**, so Pull, holes, cuts and booleans work on supplier parts.
10. **Feature patterns**: linear and circular pattern, and mirror, of any feature including sketched extrudes and cuts.
11. **History editing**: delete, reorder, rename, insert at the rollback point, mark the failed feature, and raise the
    24-feature limit.
12. **Hide / show / isolate and a selectable parts tree.**
13. **Associative end conditions**: through-all and up-to-face stored as such on sketched cuts and extrudes; revolve
    and sweep as add or cut on the existing part.
14. **Assembly basics**: distance and angle mates, user limits on revolute joints, assembly STEP export.
15. **Inspection and output**: single-pick measure (edge length, radius, diameter, area), volume and centre of mass,
    DXF of a face, PDF drawing, BOM export. With these: crash recovery prompt at launch, unsaved-changes warning on
    Exit, project rename and delete.

## Verified and inferred, in one place

- **Verified by reading the code:** all four reported problems and their causes; the sketch tool's shape kinds, snap
  targets and tolerances; absolute feature positions; the kernel operation list and each operation's scope; the
  24-feature limit; History's commands; the undo depth; project Save / Save As / New logic; autosave; import and
  export formats; STEP import as a mesh; refusal of exact features on meshes; mate kinds and limits; measure, clash,
  explode, parts list; drawing format.
- **Verified by absence (search only):** trim, offset, project, construction, constraints, rib, reference axes and
  points, hide/show, project rename/delete, launch recovery, unsaved-changes prompt, DXF/PDF, user revolute limits.
  A search can miss code under an unexpected name.
- **Inferred, not run:** every statement about what happens in the headset; that causes 1b and 1c contribute to
  report 1; that features added while rolled back append; that Path copy copies are unlinked; that units are not
  per project; that rulers and exploded states are not hand-editable.
- **Not checked:** the AI/MCP route (the AI can write arbitrary build123d code, so some Missing items may be reachable
  by asking it); clay sculpt features; physics; FEA/CFD; scanning.
- **Competitor claims** rest on official help pages; only those marked † were read in full.
