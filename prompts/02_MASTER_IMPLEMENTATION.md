# PROMPT 2 — IMPLEMENT PARAMETRIC L-BRACKET CAD AUTOMATION

Use the approved Prompt 1 audit and architecture. Reuse working code; do not rebuild unnecessarily.

## Objective
Build an application that accepts structured JSON or natural-language requests, extracts dimensions, validates DFM, calculates hole positions, generates a real 3D L-bracket with through-holes, exports STL/OBJ, and creates a layered manufacturing DXF.

## Mandatory no-hardcoding
Do not hardcode example dimensions, hole coordinates, geometry, mass, output paths, sample requests or test results in production logic. Design values must come from validated input or documented configurable defaults.

The source-required DFM thresholds and required DXF layer names are fixed requirements, not arbitrary hardcoding. Keep sample cases in test fixtures only.

Document every default: value, purpose, source vs engineering assumption, configurability. Do not silently assume W=60 mm. R may default to T only under an explicit, disclosed policy.

## Technology
Preferred: C#/.NET 8 core; Python 3.11/3.12 parser; xUnit; pytest; IxMilia.Dxf or justified alternative; OpenSCAD CLI or tested geometry library/custom mesh; Ruff; dotnet format. Autodesk Inventor is not required. Describe actual export capability accurately.

## Parameters
L1 vertical leg outer length; L2 horizontal leg outer length; W width; T thickness; R inner bend radius; D hole diameter; N holes per leg. All internal dimensions mm.

Use typed C# BracketParameters and strict JSON contract. Reject missing required values, non-finite numbers, invalid dimensions, unsupported units, conflicting values and invalid hole counts.

## NLP parser
Create a Python rule-based parser without mandatory paid API keys. Extract dimensions contextually, normalize supported units, detect missing/ambiguous/conflicting values and return strict JSON plus warnings/assumptions. Do not treat every number as a dimension. Optional LLM adapter must remain optional and cannot bypass C# validation or invent dimensions.

Example request:
"Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg."

## Deterministic DFM rules
1. T >= 2.0 mm.
2. D <= 0.5 * W.
3. Hole centre edge clearance >= 1.5 * D.
4. First hole centre bend-corner clearance >= R + T + 1.5 * D.
5. N holes must fit under a documented spacing convention.

Return structured violations with rule ID, actual values, expected condition and correction guidance. Test equality boundaries. Invalid designs must not reach CAD generation.

## Hole layout
Create reusable HoleLayoutCalculator. Proposed policy, subject to documented geometry assumptions:
- First centre clearance >= R+T+1.5D.
- Far-edge clearance >= 1.5D.
- Adjacent centres >= D.
- Distribute available length evenly.
- Calculate positions from input; reject impossible layouts.

## 3D geometry
Generate a real L-profile solid/mesh, not two intersecting boxes. Include correct dimensions, inner/outer bend (outer radius generally R+T for constant thickness), N through-holes on each leg (2N total), STL/OBJ export and loadability checks. Check watertight/manifold properties only if genuinely implemented. Provide actionable errors if the geometry backend is missing.

## Mass
Prefer actual solid volume including bend and holes. Use 7.85 g/cm^3 as a documented, configurable mild-steel assumption. If volume is approximate, label the mass approximate and document the method. Never hardcode sample mass.

## 2D DXF
Use exactly these required layers:
- VISIBLE_EDGES
- CENTERLINES
- DIMENSIONS
- TITLE_BLOCK

Create front and top orthographic views. Show L1, L2, T, R, W, D and relevant hole spacing. Put outlines/bend transitions on VISIBLE_EDGES, centre marks on CENTERLINES, dimensions on DIMENSIONS and border/title metadata on TITLE_BLOCK. Title block includes parameters and calculated steel mass. Use dynamic annotation placement and millimetre units.

## Output safety
Invalid input creates no CAD artifacts. Use configurable output directory, safe filenames, explicit overwrite policy and output manifest with parameters, assumptions, validation and artifact list.

## Required fixtures (tests only)
Case 1: L1=100, L2=80, W=40, T=3, R=3, D=8, N=2 — valid.
Case 2: L1=400, L2=250, W=100, T=8, R=10, D=16, N=4 — valid.
Case 3: L1=60, L2=50, W=20, T=1.5, R=2, D=12, N=3 — invalid for thickness, hole-width ratio and hole fit/clearance.

## Tests
Parser: source example, alternate wording, decimals, unit conversion, missing fields, ambiguity, conflicts, negative/zero values, irrelevant numbers, no silent defaults.
C#: JSON schema, required fields, T and D boundaries, edge/bend clearance boundaries, hole fit, all three fixtures, non-finite values, multiple violations.
Geometry: non-empty/loadable STL/OBJ, dimensions within tolerance, 2N holes, bend, mesh checks, reproducible mass, invalid input creates no output.
DXF: exactly four layers, front/top views, required dimensions, correct entity layers, title block, parameters/mass, reopen with compatible reader.
Integration: NL -> JSON -> validate -> STL -> DXF; JSON -> same; invalid input -> no CAD artifacts; missing backend -> actionable error.

## Phases — one at a time
A2-0: Solution setup, parameter schema, geometry assumptions, tests.
A2-1: Python NLP parser, unit normalization and strict JSON handoff.
A2-2: C# parameter validation, DFM and hole layout.
A2-3: 3D geometry and STL/OBJ export.
A2-4: Layered DXF, views, dimensions and title block.
A2-5: End-to-end integration, documentation and final audit.

## Phase-end protocol
After each phase: explain implementation, list changed files, show exact commands and actual test results, mark unrun tests NOT RUN, provide PowerShell manual tests and expected outputs, explain assumptions/limitations, suggest commit message, then STOP for user feedback. On bug reports, reproduce, add regression test, fix, rerun and explain. Never fabricate results.

Start with A2-0 only. Do not start A2-1 until approved.
