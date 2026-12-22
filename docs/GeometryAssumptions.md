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
- `R` defaults to `T` **only** when `AllowDefaultBendRadiusToThickness` is explicitly enabled and disclosed in assumptions.

## Holes
- `N` mounting holes per leg (`2N` total).
- Hole axes are normal to each leg face.
- Hole centers lie on the width centerline (`Y = W / 2`).
- First hole center from outer bend corner: `>= R + T + 1.5 * D`.
- Last hole center from far outer edge: `>= 1.5 * D`.
- Adjacent hole centers: `>= D` (no overlapping holes).
- Remaining available span is distributed evenly among the `N` holes (for `N = 1`, centered within the allowed span).
- This spacing rule is a documented engineering interpretation on top of the verbatim source DFM constraints.

## Width default policy
- Strict mode rejects omitted `widthMm` (`W`).
- Configurable `DefaultWidthMm` (e.g., `60.0 mm` from the source example) is applied **only** when explicitly passed and recorded in disclosed assumptions / output manifest.

## 3D Model Export
- Pure-C# parametric L-bracket mesh generator (no external OpenSCAD binary required).
- Exports STL and OBJ in millimetres.
- Mesh tessellation tolerance for curved bend fillets and cylindrical holes is configurable and documented.

## 2D DXF Export
- Modelspace units: millimetres (`mm`).
- Front view: L-profile showing `L1`, `L2`, `T`, `R`.
- Top view: `W` and hole layout/spacing.
- Exact four required layers: `VISIBLE_EDGES`, `CENTERLINES`, `DIMENSIONS`, `TITLE_BLOCK`.
- Library: `IxMilia.Dxf`.

## Mass
- Mild steel density: `7.85 g/cm³` (configurable via `BracketPolicyOptions.MaterialDensityGPerCm3`).
- Computed from solid volume (including curved bend geometry and subtracting `2N` through-holes); labelled clearly if any approximation is used.

## Target Runtime
- `.NET 10.0` (`net10.0`), matching the installed SDK `10.0.401`.
- `Python 3.14` in local `.venv` with `jsonschema`, `pytest`, and `ruff`.
