# Parametric CAD Automation — Coding Agent Handoff

Project: **AI-Assisted Parametric L-Bracket CAD Automation**

## Goal
Accept structured JSON or a natural-language engineering request, extract dimensions, validate DFM rules, calculate hole positions, generate a real 3D L-bracket, export STL/OBJ, and create a layered 2D manufacturing DXF.

## Stack
- C# / .NET 8 core application and CLI
- Python 3.11/3.12 intent parser
- xUnit and pytest
- IxMilia.Dxf or another justified DXF library
- OpenSCAD CLI, a suitable .NET geometry library, or a documented custom mesh generator
- Ruff and dotnet format

Autodesk Inventor is not required. Do not claim native Inventor feature-tree output unless implemented and tested.

## Pipeline
Natural language -> Python parser -> strict JSON -> C# parameter model -> deterministic DFM validator -> hole layout -> 3D model -> STL/OBJ -> layered DXF.

Structured JSON must also work without NLP.

## Source parameters
L1 vertical leg outer length; L2 horizontal leg outer length; W extrusion width; T thickness; R inner bend radius; D hole diameter; N holes per leg. Units are mm.

R may default to T only if explicitly documented and enabled. The assignment example uses W=60 mm when omitted; make this a configurable, disclosed default or ask the user. Never silently guess.

## Source DFM rules
1. T >= 2.0 mm.
2. D <= 0.5 * W.
3. Hole centre at least 1.5 * D from outer edge.
4. First hole centre at least R + T + 1.5 * D from outer bend corner.
5. N holes must fit. Return actionable validation errors and collect violations where practical.

## Required DXF layers
VISIBLE_EDGES, CENTERLINES, DIMENSIONS, TITLE_BLOCK.

## Example test fixtures only
- Compact: L1=100, L2=80, W=40, T=3, R=3, D=8, N=2 — valid.
- Heavy-duty: L1=400, L2=250, W=100, T=8, R=10, D=16, N=4 — valid.
- Invalid: L1=60, L2=50, W=20, T=1.5, R=2, D=12, N=3 — invalid for thickness, hole-width ratio and hole fit/clearance.

Do not hardcode fixture values in production code.

## Non-negotiable rules
- Inspect repository before edits.
- Work one phase at a time and wait for approval.
- Do not hardcode example dimensions, hole coordinates, mass, geometry, filenames or test outcomes in production code.
- Keep NLP separate from authoritative deterministic C# validation.
- Missing, ambiguous or conflicting dimensions must cause clarification/errors, not guessing.
- Invalid designs must not generate CAD artifacts.
- Do not fabricate test results or claim untested mesh quality.
- Preserve user changes and check Git status before editing.

Start with `prompts/01_REPOSITORY_AUDIT.md`.
