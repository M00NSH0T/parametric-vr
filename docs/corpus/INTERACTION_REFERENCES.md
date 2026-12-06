# ShapesXR and Gravity Sketch interaction references

Reviewed: 2026-12-04. Basis: official product guides, plus the owner's instruction that Parametric VR should work similarly to ShapesXR and Gravity Sketch while including the additional capabilities already described. This establishes the overall interaction direction. The mappings below are proposed design elaborations; this was a documentation review, not a hands-on product evaluation.

## Intended experience

Users should build and revise designs directly in the space around them: reach for geometry, grasp it, move and turn it, push/pull editable elements, and use spatial precision aids when helpful. Creation, inspection, editing, and assembly should share a coherent controller vocabulary. Exact dimensions, kernel CAD, voice input, geometry-driven mating, physics, FEA, CFD, and camera acquisition extend this spatial workflow.

The references establish interaction examples. Scope for individual tools, exact button assignments, and delivery phases still needs design. The owner has not requested every feature, collaboration system, account model, or file workflow of either reference application.

## Reference patterns and project mapping

The observations in the middle column summarize the linked official guides. The project mappings in the final column are design inferences for Parametric VR.

| Ref | Documented reference behavior | Proposed Parametric VR application |
|---|---|---|
| S01 | ShapesXR supports nearby direct selection/grabbing and distant ray interaction, adjustable selection reach, multiple selection, and in-place duplication. [Basic manipulation](https://learn.shapesxr.com/objects-manipulation/basic-manipulation) | Support direct handling at the workbench, rays for distant targets, visible target feedback, and efficient repeated-part creation. Design selection rules for dense assemblies. |
| S02 | ShapesXR can size a procedural shape through a controller drawing gesture or pull a preset into the scene; properties remain accessible through its inspector. [Shape Tool](https://learn.shapesxr.com/objects-creation/shape-tool) | Let users pull out or spatially size a primitive, then refine its actual dimensions. Map supported gestures to editable CAD parameters and retain typed/voice creation. |
| S03 | ShapesXR offers world/object snapping, visible candidate snap points, and surface placement with rotation while snapped. [Snapping](https://learn.shapesxr.com/objects-manipulation/snapping) | Offer optional geometry-relative placement aids with clear previews. A visual alignment snap and a persistent mechanical mate have separate meanings. |
| S04 | ShapesXR documents controller-based workspace movement, two-controller view rotation, and view-scale changes. [Movement and locomotion](https://learn.shapesxr.com/basics/movement-locomotion) | Let users bring details within reach and inspect assemblies at useful scales. Workspace navigation must preserve the model's engineering dimensions and analysis coordinate relationships. |
| G01 | Gravity Sketch uses a configurable grab volume, highlights candidate objects, supports grabbing geometry in space, and offers cancellation of a grab. [Grab](https://help.gravitysketch.com/hc/en-us/articles/5912669405213-Grab) | Use clear hover/grab states, adjustable precision for small parts, and reversible manipulation. Resolve whole-part versus sub-element selection visibly. |
| G02 | Gravity Sketch exposes edit mode for control points, edges, and faces, including controller movement of selected points and per-object edit history. [Edit Objects](https://help.gravitysketch.com/hc/en-us/articles/5902620122269-edit-objects) | Define object-level and geometry-level interaction states. Directly drag supported editable elements and provide undo/cancel while maintaining the authoritative CAD result. |
| G03 | Gravity Sketch supports edit-point snapping to geometry, splines, other points, and the floor, with visible point targets. [Snapping](https://help.gravitysketch.com/hc/en-us/articles/5912976033693-Snapping) | Provide optional point/surface/reference alignment in local geometry frames without requiring world-axis locking for normal manipulation. |
| G04 | Gravity Sketch distinguishes object scaling from whole-sketch viewing scale; sketch-scale changes preserve real saved/exported model size. [Scale](https://help.gravitysketch.com/hc/en-us/articles/5912757661597-scale) | Explicitly distinguish inspection magnification from dimensional model edits. Provide a recognizable physical 1:1 view and test export/analysis invariance under view-scale changes. |
| G05 | Gravity Sketch's creation menu includes drawing, surface/revolve, shape, and text tool categories with reusable presets. [Sketching Tools](https://help.gravitysketch.com/hc/en-us/articles/11470059062429-sketching-tools) | Explore a compact tool palette for primitives and spatial curves/surfaces, alongside voice and acquisition. Select an initial supported tool set before committing to broad freeform modeling. |
| G06 | Gravity Sketch describes imported-mesh cage editing as a beta available on request for organizations. It reshapes imported models through control-grid manipulation and has a restricted editing feature set. [Cage editing beta](https://help.gravitysketch.com/cage-editing-beta) | Consider broad push/pull adaptation of scans/imports as a separate proposed tool. Define mesh-to-CAD consequences explicitly; deformation of an imported preview does not automatically create a valid editable engineering solid. |

## Application to the additional product goals

These are project-specific design implications of the owner's requirements, rather than claims about either reference product's engineering capabilities.

- **Exact CAD:** A supported push/pull or spatial primitive-sizing gesture updates the authoritative shape and dimensions. Immediate visual feedback and slower kernel rebuilding need an explicit provisional/committed state so users can see when an export is current.
- **Assembly physics:** Free alignment leads naturally into a geometry-inferred mate preview. Show the candidate relationship and permitted motion; make engagement/disengagement deliberate. Position snapping, a persistent mate, and collision/contact must remain identifiable states.
- **FEA and CFD:** Reuse spatial selection to assign supports, loads, fluid boundaries, and probes. Keep analysis units, world/model reference frames, job status, and result legends understandable while the user navigates or magnifies the workspace.
- **Voice and camera acquisition:** Acquired or voice-created geometry enters the same selection, placement, and editing workflow. Show whether an object is a reference mesh, editable CAD solid, assembly instance, or analysis result, including its scale/provenance.
- **Recovery:** Design undo/redo, grab cancellation, and model revision handling together. Undoing an edit may invalidate mates or simulation results; the interface needs to show that consequence.
- **Controller vocabulary:** Resolve overlaps between grabbing a model, moving the workspace, invoking a tool, and push-to-talk. The current right-A voice binding is an implementation detail to review alongside the proposed spatial tool palette.

The current Unity client supplies ray interaction, whole-object controller grabbing, two-controller object scaling, and parameter rails. It still needs the fuller near-touch/edit-element interaction, workspace navigation/magnification, selection/group operations, and recovery workflows described here. The additional engineering and acquisition goals retain the implementation gaps recorded in [Technical requirements](TECHNICAL_REQUIREMENTS.md).

## Integrated acceptance scenario

This scenario is a proposed design and usability check, not a completed test:

1. Pull a primitive into reach and size it spatially; inspect and refine its exact dimensions.
2. Select a supported feature and push/pull it while the part is oblique to world axes. Verify the committed model and manufacturing export agree.
3. Acquire or create a second part, select it directly or at a distance, and freely align it with simultaneous controller translation and rotation.
4. Preview a geometry-derived mating relationship, engage it, and test its permitted movement under assembly physics. Disengage and undo without losing the original part definitions.
5. Magnify and reorient the workspace to inspect the fit, then return to physical 1:1 scale. Dimensions, clearances, applied loads, and solver inputs stay consistent.
6. Select geometry for an engineering analysis, run a configured FEA or CFD case, and inspect the resulting fields and units in the same workspace.
7. For a real object, initiate camera-based identification and online model search. Import a suitable result, or follow the guided 360-degree acquisition fallback and review the generated geometry.

Evaluate reachability, selection ambiguity, accidental mode changes, grasp stability, clarity of geometry edits versus navigation, and the ability to recover from mistakes. Test representative users familiar with the references. Establish success/time/error targets after an initial observed study rather than inventing a familiarity score.

## Requirements traceability

| Design area | Technical requirement section |
|---|---|
| Direct manipulation and relative axes | Feature 02; SPACE-06–SPACE-09 |
| Precise controller geometry edits | Feature 06; PARAM-06–PARAM-07 |
| Shared spatial interaction foundation | Feature 21; UX-01–UX-12 |
| Geometry-driven mates and assembly physics | Feature 17 |
| Stress/strain FEA and fluid dynamics | Features 18–19 |
| Camera model discovery and 360-degree generation | Feature 20 |

Revisit this reference review when choosing an interaction implementation or when the owner selects particular workflows from either application. Product guides can evolve; the review date scopes these observations.

## Additional owner references, 2026-12-05

The owner added Google's spatial sculpting tool (interpreted as the Tilt Brush/Open Brush interaction family), ShapeLab, controller-attached palettes and a modern professional menu standard. The project adds a hold/flick/release quick wheel, offhand pinned or floating panels, grouped tabs, visible active selection, rounded surfaces and on-part dimension editing. These are implemented project mappings, not a claim of sculpting-tool parity.

Official references: [Open Brush quick tools/admin panel](https://docs.openbrush.app/user-guide/using-the-open-brush-tools-quick-tools-and-menu-panels/the-admin-panel), [Tilt Brush release notes](https://docs.openbrush.app/user-guide/tilt-brush-release-notes), [ShapeLab user guide](https://shapelabvr.com/wp-content/uploads/2022/12/shapelab-user-guide-2022-12.pdf). Owner-requested hardware/mount and printer workflows are specified in Feature 23; on-part dimensions/CAD and AI/MCP in Features 24–25 of the master requirements.
