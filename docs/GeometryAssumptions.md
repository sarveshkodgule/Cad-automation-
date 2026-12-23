# Geometry Assumptions — Approved Baseline

The assignment brief leaves several geometric and policy details open. This document records the explicit baseline used by the implementation.

## Coordinate system
Right-handed Cartesian coordinates in millimetres:
- **X:** Horizontal leg (`L2`) direction from outer bend corner `(0, 0)` to `+L2`.
- **Z:** Vertical leg (`L1`) direction from outer bend corner `(0, 0)` to `+L1`.
- **Y:** Extrusion width (`W`) from `0` to `+W`.
- Profile lies in the **X–Z** plane and is extruded along **+Y** by `W`.

## Bend geometry
- Uniform sheet thickness `T`.
- Inner bend radius `R` (inner fillet arc centered at `(R + T, R + T)` in the X–Z plane).
- Outer bend radius `R + T` (outer fillet arc centered at `(R + T, R + T)` in the X–Z plane).
- `L1` and `L2` are measured from the outer bend corner `(0, 0)` to the outer end of each leg.
- An omitted `R` defaults to `T`, as the brief specifies, and is disclosed in assumptions. `--strict` rejects it instead.

## Holes
- `N` mounting holes per leg (`2N` total).
- Hole axes are normal to each leg face.
- Hole centers lie on the width centerline (`Y = W / 2`).
- First hole center from outer bend corner: `>= R + T + 1.5 * D`.
- Last hole center from far outer edge: `>= 1.5 * D`.
- Adjacent hole centers: `>= D` (no overlapping holes).
- If a leg is too short for even one hole, meeting either clearance breaks the other, so `DFM-03` and `DFM-04` are both reported.
- Remaining available span is distributed evenly among the `N` holes (for `N = 1`, centered within the allowed span).
- This spacing rule is a documented engineering interpretation on top of the verbatim source DFM constraints.

## DFM limits
- `DfmRules` holds every limit. Its defaults are the assignment's mandatory rules, and weaker values are rejected.
- `Material` sets density and limits. Mild steel uses exactly the assignment's rules.
- `DFM-06` (minimum bend radius as a multiple of `T`) is an addition for less ductile metals: 1T for stainless 304 and 3T for aluminum 6061-T6. Published 6061-T6 values range from about 3T to 6T or more, so confirm with the supplier.
- Clearance limits also move the holes, because holes are placed at the minimum clearances.

## Width default policy
- An omitted `widthMm` (`W`) defaults to `60.0 mm`, the value in the brief's worked example, and is recorded in the disclosed assumptions / output manifest.
- `--default-width <mm>` changes the default; `--strict` rejects an omitted width instead.
- Leg lengths, thickness, hole diameter, and hole count are never defaulted.

## 3D Model Export
- Pure-C# parametric L-bracket mesh generator (no external OpenSCAD binary required).
- One closed outer skin with no internal walls. Every edge is shared by exactly two triangles (checked by `TriangleMesh.AnalyzeManifold`).
- Limitation: at the exact limit where hole spacing equals `D`, neighbouring holes touch at a line and the mesh is not manifold there.
- Exports STL and OBJ in millimetres.
- Mesh tessellation tolerance for curved bend fillets and cylindrical holes is configurable and documented.

## 2D DXF Export
- Modelspace units: millimetres (`mm`).
- Front view: L-profile showing `L1`, `L2`, `T`, `R`.
- Side view: Leg 1 width `W` and hole layout/spacing.
- Top view: Leg 2 width `W` and hole layout/spacing.
- `C1` (Leg 1) and `C` (Leg 2) locate the first hole from the outer bend corner; `P1` and `P` give the spacing.
- Exact four required layers: `VISIBLE_EDGES`, `CENTERLINES`, `DIMENSIONS`, `TITLE_BLOCK`.
- Library: `IxMilia.Dxf`.

## Mass
- Mild steel density: `7.85 g/cm³` (configurable via `BracketPolicyOptions.MaterialDensityGPerCm3`).
- Computed from solid volume (including curved bend geometry and subtracting `2N` through-holes); labelled clearly if any approximation is used.

## Target Runtime
- `.NET 8.0` (`net8.0`), as the brief requires .NET 6 or .NET 8.
- `Python 3.11+` in local `.venv` with `jsonschema`, `pytest`, and `ruff`.
