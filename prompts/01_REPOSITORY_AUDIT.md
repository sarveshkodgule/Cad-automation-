# PROMPT 1 — REPOSITORY AUDIT (NO EDITS)

Act as a Senior C#/.NET Engineer, CAD Automation Engineer, Computational Geometry Engineer and Python Engineer.

I am starting the assignment **AI-Assisted Parametric L-Bracket CAD Automation**. First inspect the actual repository. Do not create, modify, delete, move or rename files. Do not install packages or commit/push.

Inspect:
1. Folder structure, languages, SDKs and dependencies.
2. Parameter models, JSON schema and input validation.
3. Python NLP parser, if present.
4. DFM validation and hole-layout calculations.
5. 3D geometry generation and STL/OBJ export.
6. DXF/SVG drawing generation.
7. Tests, CLI, README and Git status.

## Hardcoding audit
Find hardcoded design dimensions, hole coordinates, geometry vertices, hole counts, mass values, output paths, parser examples and business defaults. Classify each:
A. Design/business data that must come from input/config.
B. Source-required rule or output standard.
C. Mathematical constant.
D. Test fixture.
E. Technical configuration.

Give file paths and line references. Required DFM thresholds and required DXF layer names are source requirements, not defects.

## Target pipeline
Natural language -> Python IntentParser -> JSON -> C# BracketParameters -> DesignValidator -> HoleLayoutCalculator -> ModelGenerator -> STL/OBJ -> DrawingGenerator -> DXF.

Structured JSON must bypass NLP and enter strict C# validation.

Evaluate:
- Missing/ambiguous/conflicting parameter handling.
- Unit normalization.
- Deterministic DFM validation.
- Multiple violation reporting.
- Configurable geometry conventions.
- Real L-profile with bend and through-holes.
- Mesh export and validation.
- Four-layer DXF with front/top views and dimensions.

## Source rules
T >= 2.0 mm; D <= 0.5W; edge clearance >= 1.5D; first bend-corner clearance >= R+T+1.5D; requested holes must fit.

## Audit deliverables
1. Repository inventory and architecture.
2. Hardcoding audit.
3. Defects, risks and missing capabilities.
4. Proposed modular architecture.
5. Dependency recommendations with reasons.
6. Geometry assumptions requiring approval.
7. Phase-wise plan and test plan.
8. Files likely to change.

Do not implement anything. Explain findings clearly and wait for approval.
