# Parametric VR project corpus

Project knowledge captured on 2026-12-04 from the available **Test VR App Setup** chat history, the current repository, the owner's clarifications in this chat, and official ShapesXR/Gravity Sketch guides. A spatial interaction experience similar to those tools, direct controller interaction, geometry-driven assembly physics, stress/strain FEA, fluid dynamics, and camera acquisition with model search before generation are owner-confirmed product goals. Their implementation details and delivery phases remain a draft.

| Document | Purpose |
|---|---|
| [Project memory](PROJECT_MEMORY.md) | Product intent, evidence, decisions, architecture, current state, and unresolved questions |
| [Technical requirements](TECHNICAL_REQUIREMENTS.md) | Feature-by-feature requirements, contracts, constraints, and acceptance criteria |
| [ShapesXR and Gravity Sketch references](INTERACTION_REFERENCES.md) | Official-source interaction review, proposed project mappings, and an integrated acceptance scenario |
| [Implementation and validation](IMPLEMENTATION_STATUS.md) | Integrated feature coverage, fidelity limits, tests, external checks and added API contracts |
| [Requests from the headset](HEADSET_REQUESTS.md) | Improvements the owner asked for in the headset, recorded by Ask AI; open items are owner requests |
| [CAD gap review, 2026-12-14](CAD_GAP_REVIEW.md) | Common features of the main CAD tools against what ParametricVR does, with file evidence and a ranked list of what to build next |
| [Workbench guide](WORKBENCH_GUIDE.md) | Start/connect, controller workflow, robotics, analysis, camera acquisition and provider setup |
| [XR session report, 2026-12-05](XR_SESSION_2026-12-05.md) | Live simulator setup, controller evidence, fixes and remaining failures |
| [Code review fixes, 2026-12-05](REVIEW_FIXES_2026-12-05.md) | Whole-codebase review: backend/Unity fixes, live simulator checks, editor crashes and unverified items |
| [Engineering benchmarks](ENGINEERING_BENCHMARKS.md) | FEA/CFD/physics reference problems, before/after numbers, tolerances and remaining gaps |
| [Repository README](../../README.md) | Existing setup, usage, and simulation instructions |

Treat implementation evidence and product approval separately. A feature can exist in code without being an approved requirement or having passed a headset test. Update this corpus when the owner confirms requirements or when implementation and validation change.

The owner explicitly designated **[Technical requirements](TECHNICAL_REQUIREMENTS.md)** as the master document for all chat requirements and asked that it continue to guide changes. Features 23–25 now capture controller palettes/modern professional menus and robotics hardware, printer-based Meshy fabrication, on-part annotated dimensions with pull/numpad/voice editing, advanced CAD and optional linked plane symmetry, and built-in AI/MCP control. Implementation evidence and remaining limits belong in the adjacent status/report documents.

The owner also confirmed complete robotic assembly testing: intelligent motor/rotor separation from imported CAD or static STL, physics-powered gears/wheels/crank mechanisms, servo motors, and actuators. See Feature 22 of the technical requirements.
