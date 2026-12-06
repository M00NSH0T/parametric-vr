# Engineering analysis benchmarks

Updated 2026-12-06. **Owner request (2026-12-06):** "While you're testing, ensure you try the finite element analysis and physics modeling. Sanity check the results against real work bench marks." This page records the reference problems used, the numbers the solvers produced before and after the fixes they prompted, and what is still off. Every row is an automated test in `backend/tests/test_engineering_benchmarks.py`. The solver code is `backend/app/analysis.py`.

**Status:** implementation evidence from automated backend runs (37 passed, 3 documented expected failures). These tolerances are assistant-chosen engineering-preview targets, not owner-approved acceptance criteria (FEA-07, CFD-06 remain open for owner decision). Unity PhysX mechanism benchmarks were **not** run: the desktop display was unavailable, so the edited Unity code is compiled but not exercised live.

## FEA: what was wrong and what changed

The first audit found the stress preview unusable for sizing. Linear tetrahedra on a coarse voxel grid locked in bending: a 100 x 10 x 10 mm aluminium cantilever came out 72 % too stiff on the default grid. The headline "max von Mises" on a plain bar was a clamp-corner artefact, and a 10 mm hole vanished below one cell without a warning. Changes:

- Eight-node bricks with Wilson-Taylor incompatible modes, statically condensed; they represent bending exactly with two cells through the thickness. Vectorised assembly.
- Nodal-averaged stresses. The headline leaves out a zone of 2 % of the part size around the clamped face, where a fully fixed support is mathematically singular; that peak is still reported as `peak_stress_at_support_pa`.
- Automatic grid (`resolution` 0, the new default): the finest grid whose estimated solid cell count fits about 8,000 cells, a few seconds per solve.
- Named materials (PLA, PETG, ABS, Nylon PA12, Aluminium 6061-T6, mild steel, stainless 304) set E, Poisson and yield, so results include a safety factor.
- Warnings for volume error over 10 % and for a loaded face that is under 3 cells across; results report `cells_across_load`.

## FEA results

| Case | Reference | Old solver | Now | Test tolerance |
|---|---|---|---|---|
| Cantilever Al 100 x 10 x 10 mm, 100 N tip, grid 8 | Euler-Bernoulli 0.581 mm, 60 MPa root | 0.165 mm (-72 %), 21 MPa | 0.564 mm (-2.8 %), 56.3 MPa | 10 % |
| Same, grid 16 | same | 0.263 mm (-55 %) | 0.574 mm (-1.2 %), 59.3 MPa | 10 % |
| Same, automatic grid (90) | same | n/a | 0.581 mm (+0.1 %), 56.8 MPa | 10 % |
| Same, grids 40/60/80, Richardson extrapolation | Timoshenko 0.585 mm | not convergent to 3 % | 0.580 mm extrapolated; bending-stress factor k 1.000 | 3 % |
| Axial bar Al 100 x 10 x 10 mm, 1 kN | PL/AE 14.51 um, P/A 10 MPa | headline +17 % (corner artefact) | tip -1.2 %; mid-span stress exact; headline +9 to +13 % | P/A <= headline <= 1.15 P/A |
| Plate 80 x 40 x 2 mm with 10 mm hole, automatic grid (80) | Peterson net-section Kt 2.42 | hole vanished on the default grid | Kt 2.29 (-5 %) | 15 % |
| Same, grids 48-80 | Kt 2.42 | n/a | 1.94-2.80 (-20 % to +16 %): stair-stepped hole | 21 %; stated as +/-20 % in results |
| Air-motor crank pin: 400 kPa on a 20 mm piston = 125.7 N at the tip of a 4 mm x 10 mm pin, Al | 32FL/(pi d^3) = 200 MPa nominal, SF 1.38 | n/a | 217 MPa, SF 1.27 (sharp root adds real concentration) | nominal to 1.35x nominal |
| Same on grid 24 (2 cells across the pin) | same | n/a | 176 MPa, SF 1.57 (optimistic) and a loaded-face warning | warning required |
| Drone arm: PLA 120 x 12 x 6 mm, 12 N motor thrust | 9.14 mm, 20.0 MPa, SF 2.5 | n/a | 9.06 mm, 19.1 MPa, SF 2.61 | 3 % deflection, 10 % stress |

Still off (strict expected failures): an explicitly chosen coarse grid of 8 or 16 cells misses the plate hole (0.85 and 1.68 x net stress). The hole changes the volume by only 2.5 %, under the 10 % warning. The automatic grid avoids this.

## CFD: what was wrong and what changed

The lattice-Boltzmann preview leaked mass through the body: flux fell to 0.92 of the inflow across a sphere because solid voxels re-emitted rest populations. The inlet fixed density rather than velocity, so the delivered free stream sagged to 0.95. The domain was a 4-cell margin, so refining the grid shrank the physical domain and the drag diverged (Cd 4.9 to 7.7 against a reference of 2.19). The "air / viscous" preset used water's dynamic viscosity as if it were kinematic, a fluid 1000x too thick. Changes:

- Half-way link bounce-back, with drag from momentum exchange (`drag_n`, `drag_coefficient`, `frontal_area_m2`).
- Velocity inlet, fixed-pressure outlet, and a density sponge over the far wake that absorbs the standing pressure wave between them.
- Domain 1 body length upstream, 2 downstream, 1 to each periodic side. Automatic grid 8; lattice speed cap 0.1.
- Convergence judged on drag averaged over full acoustic periods; the run stops early once three periods agree within 1 %. Fields are averaged over the last period.
- A blockage warning when the body fills over 5 % of the cross-section. The Unity preset is now water at 998 kg/m^3, 1.0e-6 m^2/s.

## CFD results (sphere, Re 26.7)

| Check | Reference | Old solver | Now | Test |
|---|---|---|---|---|
| Mass flux along the domain | constant | 0.951 to 0.923 of U A | within 0.9 % (grid 8), 0.3 % (grid 12) | spread < 1.5 % |
| Delivered inflow | speed setting | 0.95-0.98 | 1.00-1.01 | within 1.5 % |
| Momentum-exchange drag vs control-volume momentum balance | agreement | n/a | 3.35 vs 3.32 (measured before the sponge, which invalidates the downstream plane) | not automated |
| Drag coefficient | Schiller-Naumann 2.19 (isolated sphere) | 4.9 (grid 8), 7.7 (grid 16), diverging | 3.32 (grid 8), 3.19 (grid 12), converging | between 1x and 1.6x reference, plus blockage warning |
| Run length | | fixed iteration count, rarely converged | settles in 555 steps (12.5 s) at grid 8 | converged flag |

Still off (strict expected failure): the isolated-sphere drag is +52 % at grid 8. At this Reynolds number the 9 % blockage between periodic sides biases drag upward; Hasimoto's periodic-array correction is about 1.8x in Stokes flow at this spacing. An isolated answer needs about 8 diameters of side spacing, roughly 10x the cells, which is too slow for an interactive preview. Results say so in `warnings` and the limitations text.

## Physics (multibody)

- MuJoCo hinge testbed: the static load balance (fixture force equals radial load plus axial load plus hub/wing weight; fixture moment equals the applied moments, gravity along -Z) passes within 1-2 %.
- Unity PhysX mechanism cases, prepared but **not run**: pneumatic piston force p A, motor no-load speed, pendulum period 2 pi sqrt(I / m g d), slider-crank kinematics, and drone hover throttle = weight / maximum thrust. They need the live editor, which was unavailable (empty screen capture, so no compile or Play control).

## How to rerun

```powershell
cd backend; .\.venv\Scripts\python.exe -m pytest tests/test_engineering_benchmarks.py -q -rxX
```

About 80 s. A strict expected failure that starts passing fails the run, so improvements must update the recorded numbers instead of silently loosening a tolerance.
