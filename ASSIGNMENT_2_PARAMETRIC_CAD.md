# Assignment 2 — AI-Assisted Parametric L-Bracket CAD Automation
## Agent implementation specification

## 1. Source assignment and problem statement
Build a C#/.NET parametric L-bracket design automation engine. It accepts either structured JSON or a plain-English engineering request, extracts bracket parameters, validates Design for Manufacturing (DFM) constraints, generates a 3D model, and exports a layered 2D manufacturing drawing.

The assignment specifies C# or VB.NET (.NET 6 or .NET 8), with Python optional for NLP/AI extraction. Autodesk Inventor license is not required; the assignment permits open-source .NET libraries such as IxMilia.Dxf for DXF and HelixToolkit/OpenCascade.NET or custom vector/mesh math.

## 2. Required parameters
| Name | Symbol | Unit | Meaning |
|---|---|---|---|
| Leg 1 length | L1 | mm | Outer length of vertical leg |
| Leg 2 length | L2 | mm | Outer length of horizontal leg |
| Bracket width | W | mm | Extrusion width |
| Sheet thickness | T | mm | Uniform wall thickness |
| Inner bend radius | R | mm | Inner corner fillet; default T if omitted |
| Hole diameter | D | mm | Mounting-hole diameter |
| Holes per leg | N | count | Evenly spaced holes on each leg |

Assignment example: “Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg.”
Expected extracted example JSON:
```json
{
  "leg1LengthMm": 200.0,
  "leg2LengthMm": 120.0,
  "widthMm": 60.0,
  "thicknessMm": 5.0,
  "bendRadiusMm": 4.0,
  "holeDiameterMm": 10.0,
  "holesPerLeg": 3
}
```
The example's W=60 mm is a source-provided example default; document it as an assumption/default, make it configurable, and never silently apply it when the user has not been told the default. Required parameters and defaults must be clearly distinguished in CLI/API output.

## 3. AI/NLP approach — required by user, bonus in source assignment
Include a small Python NLP extraction service/script that converts natural language to a strict JSON parameter object. Start with deterministic regex/rule extraction for explicit dimensions and unit normalization; an LLM adapter may be optional behind an interface if credentials are supplied. Do not require an API key for baseline operation.

Pipeline:
`Natural-language request -> Python IntentParser -> validated JSON -> C# .NET BracketParameters -> deterministic DesignValidator -> ModelGenerator -> STL/OBJ -> DrawingGenerator -> DXF/SVG`

Rules:
- The parser extracts only explicitly stated values and documented defaults.
- If a required dimension is missing, ambiguous, conflicting, or unitless where units are required, return a clarification/error instead of guessing.
- Show extracted JSON and assumptions to the user before generation when ambiguity/defaults matter.
- Validate parsed JSON again in C#. Treat parser output as untrusted input.
- LLM must never approve a DFM rule, generate geometry directly, or invent missing engineering values.
- Keep parsing provider-agnostic (`IIntentParser` in C# or a clearly isolated Python CLI boundary).
- If an LLM option is implemented, use schema-constrained output, timeout/retry limits, redact secrets, and deterministic fallback parser. Unit tests must not call external LLM APIs.

## 4. DFM rules exactly from source
1. Minimum thickness: `T >= 2.0 mm`.
2. Hole-to-width ratio: `D <= 0.5 * W`.
3. Edge clearance: center of any hole must be at least `1.5 * D` from the outer edge of the leg.
4. Bend clearance: center of first hole must be at least `R + T + 1.5 * D` from the outer corner of the bend.
5. If a rule fails or N holes cannot fit without violating clearances, throw custom `DesignRuleException` with a clear message naming the violated constraint.

The source does not fully specify the exact hole-coordinate convention, spacing algorithm, geometry orientation, or how to handle the width default outside its example. Make these explicit in `GeometryAssumptions.md` and README. Recommended fit policy for each leg:
- First hole center from bend outer corner: at least `R + T + 1.5D`.
- Last hole center from far outer edge: at least `1.5D`.
- Adjacent hole centers must be separated by at least D (no overlapping holes).
- Evenly distribute N centers within the allowed span.
This is a documented engineering interpretation, not an extra verbatim source rule. Add tests for boundary equality and just-below-boundary failure.

## 5. Geometry and drawing requirements
### 3D model
- Generate a 3D L-bracket mesh from validated parameters.
- Include inner/outer bend fillet corresponding to inner radius R and constant sheet thickness T (outer radius generally R+T under chosen cross-section convention).
- Add evenly spaced cylindrical through-holes of diameter D along each leg centerline.
- Export STL or OBJ. Prefer STL for first implementation.
- Ensure watertight/manifold mesh if feasible with chosen geometry engine; if not, state limitations and test mesh validity (closed edges, normals, volume) using a suitable library/tool.
- Do not approximate a bent-sheet bracket as two intersecting boxes without documenting that it fails the required bend geometry.

### 2D drawing
Generate DXF or SVG with exact layers:
- `VISIBLE_EDGES`: part outlines, bend transitions, hole circles.
- `CENTERLINES`: hole center marks and leg symmetry axes.
- `DIMENSIONS`: dimension/extension lines, arrows, labels L1, L2, W, D.
- `TITLE_BLOCK`: drawing border and bottom-right metadata block with parameters and calculated steel mass.

Required orthographic views:
- Front view: L-profile showing L1, L2, T, R.
- Top view: W and hole spacing.
- Dimension annotation positions must use relative offsets and remain readable across sizes around 100–400 mm.
- Mild steel density = 7.85 g/cm^3; calculate mass and show in title block.
- Mass should be computed from actual solid volume including bend geometry and subtracting holes. State any approximation if the selected geometry implementation cannot calculate exact volume.

## 6. Required source test cases
| Case | L1 | L2 | W | T | R | D | N | Expected |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| Case 1 Compact | 100 | 80 | 40 | 3 | 3 | 8 | 2 | Valid; generate outputs |
| Case 2 Heavy-duty | 400 | 250 | 100 | 8 | 10 | 16 | 4 | Valid; generate outputs |
| Case 3 Invalid DFM | 60 | 50 | 20 | 1.5 | 2 | 12 | 3 | Throw DesignRuleException; report thickness, hole-width ratio, and insufficient hole spacing violations |

Case 3 should intentionally fail for all source-indicated reasons. Validation should collect all applicable violations in one result rather than stop after the first error, then throw/return a structured error containing all messages.

## 7. Recommended stack and repository architecture
Recommended baseline:
- C# .NET 8 (primary application)
- Python 3.11/3.12 for intent parsing
- IxMilia.Dxf for DXF output
- OpenSCAD CLI as a practical geometry backend for first working STL generation, invoked by C# with safely escaped arguments and controlled temp files; alternatively use a tested C# mesh library/custom mesh generator. Do not claim OpenSCAD is a native Inventor model.
- `xUnit` for .NET tests
- `pytest` for Python parser tests
- `dotnet format` / `dotnet test`
- `ruff` for Python lint/format

Suggested layout:
```text
parametric-cad-automation/
  src/
    BracketCad.Core/
      Models/BracketParameters.cs
      Validation/DesignValidator.cs
      Validation/DesignRuleException.cs
      Geometry/HoleLayoutCalculator.cs
      Geometry/MassCalculator.cs
      Geometry/ModelGenerator.cs
      Drawing/DrawingGenerator.cs
    BracketCad.Cli/
      Program.cs
      Commands/
    BracketCad.Intent/
      intent_parser.py
      schema.json
  tests/
    BracketCad.Core.Tests/
    intent_parser_tests/
  testdata/
    case1_compact.json
    case2_heavy_duty.json
    case3_invalid.json
    natural_language_examples.json
  outputs/
    case1/
    case2/
    case3/
  docs/
    GeometryAssumptions.md
  README.md
  CHANGELOG.md
  .gitignore
  .editorconfig
```

## 8. Phased implementation plan (5 working days)

### Phase 0 — Repository, schema and geometry assumptions (0.5 day)
Tasks:
- Create .NET solution/projects and Python parser folder.
- Define JSON schema and strongly typed `BracketParameters`.
- Write geometry assumptions: coordinate axes, L1/L2 measurement convention, bend radius, hole centerline, default W policy, units, hole spacing.
- Add `.gitignore`, `.editorconfig`, README skeleton.
Acceptance:
- `dotnet build` passes.
- JSON Case 1 and Case 2 deserialize.
Tests:
- required fields missing rejected;
- negative/zero dimensions rejected;
- unknown/invalid JSON rejected;
- units and defaults are explicit.
Manual:
- Run `dotnet build`; run CLI `validate --input testdata/case1_compact.json`; inspect parsed parameter summary.

### Phase 1 — Python intent extraction and C# parameter boundary (0.75 day)
Tasks:
- Implement regex/rule-based parser for L1/L2, width, thickness, radius, hole diameter, hole count.
- Normalize mm/cm/inch if supported; reject unknown units.
- Return JSON matching agreed schema.
- Use subprocess boundary from .NET CLI to Python or document Python parser as standalone; choose one and test end-to-end.
- Make defaults visible and configurable; never invent required dimensions.
Acceptance:
- Source natural-language example parses to expected JSON (including explicitly disclosed W=60 default).
- Missing/ambiguous values produce a clear clarification/error.
Tests:
- exact source example;
- alternative word order;
- decimal values;
- inch/cm conversion if implemented;
- missing L1/L2/T/D/N;
- conflicting thickness values;
- malformed/negative values;
- no accidental match of unrelated numbers.
Manual:
- `python -m BracketCad.Intent.intent_parser --text "Design an L-bracket 200mm by 120mm, 5mm thick, radius 4mm, 3 holes of 10mm on each leg."`
- Confirm JSON, defaults, and missing-field errors.

### Phase 2 — DFM validator and hole layout (0.75 day)
Tasks:
- Implement `DesignValidator` and custom `DesignRuleException`.
- Implement hole center layout calculator for both legs.
- Collect multiple errors, including fit/spacing, in one structured validation response.
- Separate hard source rules from documented geometric assumptions.
Acceptance:
- Case 1 and Case 2 pass.
- Case 3 fails with all expected messages.
Tests:
- T=2.0 passes; T just below 2.0 fails.
- D exactly 0.5W passes; just above fails.
- hole edge clearance exactly 1.5D passes; less fails.
- bend clearance exactly R+T+1.5D passes; less fails.
- N=1, N=2, large N fit/no-fit.
- Case 1 and 2 valid; Case 3 invalid.
Manual:
- `dotnet run --project src/BracketCad.Cli -- validate --input testdata/case1_compact.json`
- Repeat for Case 2 and Case 3. Verify Case 3 shows thickness, ratio and hole-fit messages and produces no geometry.

### Phase 3 — 3D geometry and mass calculation (1.5 days)
Tasks:
- Implement geometry backend and build actual L-profile with inner/outer bend.
- Place 2N cylindrical through-holes at computed centers.
- Export STL/OBJ for valid cases.
- Calculate mass from solid volume and density 7.85 g/cm^3; document approximation if any.
- Ensure invalid case is blocked before geometry generation.
Acceptance:
- Case 1 and 2 generate non-empty STL/OBJ.
- Geometry dimensions agree with inputs within defined tolerance.
- Holes are through-holes; bend is represented.
- Invalid case generates no model.
Tests:
- output file exists and non-zero size;
- mesh loads successfully;
- bounding box dimensions align with L1/L2/W within tolerance;
- exactly 2N holes detected/verified by geometry or generation metadata;
- inner/outer radius geometry test;
- mesh watertight/manifold check if supported;
- mass positive and consistent with volume calculation;
- invalid case never writes STL.
Manual:
- `dotnet run --project src/BracketCad.Cli -- generate-model --input testdata/case1_compact.json --out outputs/case1`
- Open STL in a viewer (e.g. Windows 3D Viewer/FreeCAD/OpenSCAD); inspect L shape, bend, holes, width and scale.
- Repeat Case 2. Do not judge CAD quality only by file existence.

### Phase 4 — DXF drawing, reports and delivery (1.5 days)
Tasks:
- Generate layered DXF or SVG.
- Add front and top orthographic views.
- Add visible edges, bend transitions, holes, centerlines, dimensions, border and title block.
- Include calculated mass and parameter summary.
- Add dynamic annotation offsets based on geometry size.
- Add integration tests, README and clean-run instructions.
Acceptance:
- Required layer names exist and contain relevant entities.
- Front/top views and required dimensions are present.
- Annotation positions do not overlap geometry for Case 1 and Case 2.
- Fresh clone can build, test and generate outputs.
Tests:
- DXF opens with supported parser/viewer;
- required four layers exist;
- visible edge/hole entities are on correct layer;
- centerline entities on CENTERLINES;
- dimensions/labels L1,L2,W,D exist on DIMENSIONS;
- title block contains dimensions and mass;
- drawing extent is non-zero and both views are present;
- dynamic annotation tests for 100–400 mm scale;
- Case 3 emits validation report and no DXF/STL.
Manual:
- `dotnet run --project src/BracketCad.Cli -- generate-all --input testdata/case1_compact.json --out outputs/case1`
- Open generated DXF in LibreCAD/QCAD/FreeCAD and inspect layers, views, dimensions, title block and mass.
- Repeat for Case 2; run Case 3 and verify it fails cleanly without artifacts.

## 9. Automated test matrix
| ID | Area | Test | Expected |
|---|---|---|---|
| B2-01 | Schema | Deserialize valid Case 1 | Pass |
| B2-02 | Schema | Missing required dimension | Actionable validation error |
| B2-03 | Parser | Source natural-language example | Expected JSON values |
| B2-04 | Parser | Missing required value | Clarification/error; no guess |
| B2-05 | Parser | Conflicting values | Ambiguity error |
| B2-06 | DFM | T=2.0 | Pass |
| B2-07 | DFM | T<2.0 | Fail |
| B2-08 | DFM | D=0.5W | Pass |
| B2-09 | DFM | D>0.5W | Fail |
| B2-10 | DFM | Edge clearance boundary | Pass at equality |
| B2-11 | DFM | Bend clearance boundary | Pass at equality |
| B2-12 | Hole layout | Hole count N fits | N centers on each leg |
| B2-13 | Hole layout | Excessive N | Fit violation |
| B2-14 | Regression | Case 1 | Valid |
| B2-15 | Regression | Case 2 | Valid |
| B2-16 | Regression | Case 3 | Fails with expected three categories |
| B2-17 | Geometry | STL export | Non-empty, loadable |
| B2-18 | Geometry | Through-holes | 2N holes |
| B2-19 | Geometry | Bend | Inner/outer radii represented |
| B2-20 | Mass | Volume/density | Positive, reproducible mass |
| B2-21 | Drawing | DXF layers | All four exact layer names |
| B2-22 | Drawing | Front/top views | Both present |
| B2-23 | Drawing | Dimensions | L1,L2,W,D labels present |
| B2-24 | Drawing | Title block | Parameters and mass present |
| B2-25 | Safety | Invalid input generation | No STL/DXF emitted |
| B2-26 | Integration | Generate-all valid case | Model + drawing + report |
| B2-27 | Robustness | Missing external CAD backend | Clear actionable error |

## 10. Commands — document exact commands for the implemented CLI
### Windows PowerShell
```powershell
# .NET
dotnet --info
dotnet restore
dotnet build
dotnet test
dotnet format --verify-no-changes

# Python parser (activate venv if used)
py -3.12 -m venv .venv
.\\.venv\\Scripts\\Activate.ps1
python -m pip install -r src/BracketCad.Intent/requirements.txt
python -m pytest tests/intent_parser_tests -q
ruff check src/BracketCad.Intent tests/intent_parser_tests
ruff format --check src/BracketCad.Intent tests/intent_parser_tests

# Example CLI commands (implement and keep stable)
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case1_compact.json
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case2_heavy_duty.json
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case3_invalid.json
dotnet run --project src/BracketCad.Cli -- generate-all --input testdata/case1_compact.json --out outputs/case1
dotnet run --project src/BracketCad.Cli -- generate-all --input testdata/case2_heavy_duty.json --out outputs/case2
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case3_invalid.json
```
If project paths or command names differ, update this document and README rather than leaving incorrect commands.

## 11. Code quality and security checks
- Never concatenate untrusted text into shell commands. Use `ProcessStartInfo.ArgumentList` in C#.
- Use timeouts and clean temporary files for external CAD tools.
- Avoid API keys in source; use environment variables and `.env.example` with placeholders only.
- Validate finite numeric values; reject NaN/infinity, zero/negative values, and absurd sizes beyond documented limits.
- Use millimetres internally; convert only at parser/export boundaries.
- Keep `DesignValidator` independent of the NLP parser and geometry engine.
- Ensure invalid parameters cannot reach model/drawing generation.
- Add deterministic test fixtures; no external network in tests.
- Add output manifest with input parameters, validation status, generator version and artifact paths.

## 12. Interview-ready explanation
"The application automates repetitive L-bracket design. A Python intent parser extracts dimensions from an engineer's natural-language request into structured JSON. A C#/.NET domain model then validates the parameters using deterministic DFM rules. Only validated designs reach the geometry generator, which exports a 3D STL model and a layered 2D DXF drawing with orthographic views, dimensions, centerlines and a title block. I separate probabilistic language interpretation from deterministic engineering validation so an AI parsing mistake cannot bypass manufacturing constraints."
