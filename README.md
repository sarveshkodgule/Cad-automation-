# AI-Assisted Parametric L-Bracket CAD Automation

A C# / .NET 8 and Python 3.11+ design automation engine that simulates an Autodesk Inventor workflow without requiring an Inventor license. It accepts either a **plain-English request** or **structured JSON**, validates **Design for Manufacturing (DFM)** rules deterministically, calculates mild-steel mass, generates a **3D model (`.stl` / `.obj`)**, and exports a **4-layer 2D manufacturing drawing (`.dxf`)**.

![Case 1 in the web UI: 3D model, three-view DXF, and DFM checklist](docs/case1_cad_preview.png)

---

## Where Each Assignment Item Is

| Assignment item | Location |
|---|---|
| Setup and run commands | [Setup & Run Commands](#setup--run-commands-windows-powershell) |
| Explanation of the geometric math | [Geometric Math & Engineering Rules](#geometric-math--engineering-rules) |
| Generated files for the three test cases | [`outputs/case1`](outputs/case1), [`outputs/case2`](outputs/case2), [`outputs/case3`](outputs/case3) |
| Part A: plain English to JSON | [`intent_parser.py`](src/BracketCad.Intent/intent_parser.py), [`schema.json`](src/BracketCad.Intent/schema.json) |
| Part B: `BracketParameters` | [`BracketParameters.cs`](src/BracketCad.Core/Models/BracketParameters.cs) |
| Part B: `DesignValidator` and `DesignRuleException` | [`DesignValidator.cs`](src/BracketCad.Core/Validation/DesignValidator.cs), [`DesignRuleException.cs`](src/BracketCad.Core/Validation/DesignRuleException.cs) |
| Parts B and C: `ModelGenerator` (STL and OBJ) | [`IModelGenerator.cs`](src/BracketCad.Core/Geometry/IModelGenerator.cs), implemented by [`LBracketMeshGenerator.cs`](src/BracketCad.Core/Geometry/LBracketMeshGenerator.cs) |
| Parts B and D: `DrawingGenerator` (four-layer DXF) | [`DrawingGenerator.cs`](src/BracketCad.Core/Drawing/DrawingGenerator.cs) |

---

## Pipeline Architecture

```text
Natural language ─► Python IntentParser ─► strict JSON ─┐
                                                        ├─► C# BracketParameterJsonLoader
Structured JSON (bypasses NLP) ─────────────────────────┘
        │
        ▼
C# DesignValidator (DFM-00..06, fail-closed, collects all violations)
        ├── FAIL ─► DesignRuleException + validation_report.json (ZERO CAD files)
        └── PASS ─► HoleLayoutCalculator (2N holes)
                      ├──► MassCalculator (7.85 g/cm³ mild steel)
                      ├──► LBracketMeshGenerator ─► bracket.stl + bracket.obj
                      └──► DrawingGenerator (IxMilia.Dxf) ─► bracket.dxf (4 layers) + manifest.json
```

**Why this separation matters:** Probabilistic NLP interpretation never touches geometry directly and can never bypass deterministic engineering safety rules. Parser output is always re-validated in C#.

---

## Repository Structure

```text
├── BracketCad.sln
├── src/
│   ├── BracketCad.Core/
│   │   ├── Models/          # BracketParameters, BracketPolicyOptions, DfmRules, Material
│   │   ├── Serialization/   # Strict BracketParameterJsonLoader
│   │   ├── Intent/          # IIntentParser, PythonIntentParserClient (ArgumentList + timeout)
│   │   ├── Validation/      # DesignValidator, DesignRuleException, DesignViolation
│   │   ├── Geometry/        # HoleLayoutCalculator, MassCalculator, TriangleMesh, LBracketMeshGenerator
│   │   └── Drawing/         # DrawingGenerator (IxMilia.Dxf, 4 required layers)
│   ├── BracketCad.Cli/      # parse, validate, generate-model, generate-drawing, generate-all
│   ├── BracketCad.Web/      # Web API and single-page UI
│   └── BracketCad.Intent/   # intent_parser.py, schema.json, requirements.txt
├── tests/
│   ├── BracketCad.Core.Tests/   # xUnit (schema, NLP bridge, DFM, 3D, DXF, E2E)
│   └── intent_parser_tests/     # pytest (P01–P12 + CLI exit codes)
├── testdata/                # case1_compact.json, case2_heavy_duty.json, case3_invalid.json
├── outputs/                 # Generated submission deliverables (case1, case2, case3)
└── docs/                    # GeometryAssumptions.md, TEST_MATRIX.md, Project_Plan_and_Overview.pdf
```

---

## Geometric Math & Engineering Rules

### 1. Coordinate System
Right-handed Cartesian coordinates in **millimetres (mm)**:
- `X` — horizontal leg (`L2`) from outer bend corner `(0, 0)` to `+L2`
- `Z` — vertical leg (`L1`) from outer bend corner `(0, 0)` to `+L1`
- `Y` — extrusion width (`W`) from `0` to `+W`

### 2. Bend Geometry
- Constant sheet thickness `T`.
- Inner bend radius `R`, outer bend radius `R_out = R + T`, both centered at `(R + T, R + T)`.
- Bend zone is a true **quarter-annulus** (not two intersecting boxes), extruded along `Y ∈ [0, W]`.

### 3. DFM Rules & Hole Spacing
1. **Minimum thickness (`DFM-01`):** `T >= 2.0 mm`
2. **Hole-to-width ratio (`DFM-02`):** `D <= 0.5 * W`
3. **Edge clearance (`DFM-03`):** last hole center distance from far edge `>= 1.5 * D`
4. **Bend clearance (`DFM-04`):** first hole center distance from outer bend corner `>= R + T + 1.5 * D`
5. **Hole fit & spacing (`DFM-05`):**
   - Usable span: `S = (L - 1.5 * D) - (R + T + 1.5 * D)`
   - For `N = 1`: valid if `S >= 0`, centered at `R + T + 1.5 * D + S / 2`.
   - For `N >= 2`: pitch `P = S / (N - 1)`, valid if `P >= D`; holes placed at `d_i = R + T + 1.5 * D + i * P` on width centerline `Y = W / 2`.

   - If a leg is too short for even one hole, `DFM-03` and `DFM-04` are both reported with their own measured distances.

### 4. Exact Analytical Volume & Mild-Steel Mass
- Bend cross-section area: `A_bend = (π / 4) * ((R + T)² - R²)`
- Straight leg areas: `A_leg1 = (L1 - (R + T)) * T`, `A_leg2 = (L2 - (R + T)) * T`
- Gross volume: `V_gross = (A_bend + A_leg1 + A_leg2) * W`
- Subtract `2N` cylindrical through-holes: `V_holes = 2N * π * (D / 2)² * T`
- Net volume: `V_net = V_gross - V_holes` (in `mm³`, divide by `1000` for `cm³`)
- Mass (mild steel `ρ = 7.85 g/cm³`, configurable): `m = (V_net / 1000) * 7.85` grams

The 3D mesh is checked against this formula: its volume is within 1%, and it is watertight (every edge is shared by exactly two triangles).

### 5. Dynamic 2D DXF Scaling
All annotation heights, leader offsets, margins, and view gaps scale from `ref = max(L1, L2, W)`:
- `textHeight = clamp(0.032 * ref, 3.0, 14.0)`
- `dimOffset = 2.8 * textHeight`
- Exact 4 layers: `VISIBLE_EDGES`, `CENTERLINES`, `DIMENSIONS`, `TITLE_BLOCK`.

---

## Setup & Run Commands (Windows PowerShell)

### Prerequisites
- .NET SDK `8.0`
- Python `3.11+`

### First-Time Setup
```powershell
git clone https://github.com/sarveshkodgule/Cad-automation-.git
cd Cad-automation-
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r src/BracketCad.Intent/requirements.txt
dotnet restore BracketCad.sln
```

### Build, Test & Lint
```powershell
dotnet test BracketCad.sln --no-restore
dotnet format BracketCad.sln --verify-no-changes
.\.venv\Scripts\python.exe -m pytest tests/intent_parser_tests -v
.\.venv\Scripts\ruff.exe check src/BracketCad.Intent tests/intent_parser_tests
.\.venv\Scripts\ruff.exe format --check src/BracketCad.Intent tests/intent_parser_tests
```

### CLI Examples
```powershell
# Parse plain-English request (omitted width defaults to 60 mm and is listed in assumptions)
dotnet run --project src/BracketCad.Cli --no-restore -- parse `
  --text "Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg."

# End-to-end generation from JSON (Case 1, Case 2, and blocked Case 3)
dotnet run --project src/BracketCad.Cli --no-restore -- generate-all --input testdata/case1_compact.json --out outputs/case1
dotnet run --project src/BracketCad.Cli --no-restore -- generate-all --input testdata/case2_heavy_duty.json --out outputs/case2
dotnet run --project src/BracketCad.Cli --no-restore -- generate-all --input testdata/case3_invalid.json --out outputs/case3

# End-to-end generation straight from plain English
dotnet run --project src/BracketCad.Cli --no-restore -- generate-all `
  --text "Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg." `
  --out outputs/nl_example

# Interactive web UI (then open http://localhost:5000)
dotnet run --project src/BracketCad.Web --no-restore --urls http://localhost:5000
```

**Any design:** all seven dimensions are inputs; nothing is tied to the three test cases. A test builds or blocks 1,000 random designs and checks each result.

**DFM limits per metal or design:** the assignment's limits are the default and the minimum. `--material stainless-304` or `--material aluminum-6061` also sets the density and adds a minimum bend radius (`DFM-06`, `R >= 1 * T` or `R >= 3 * T`). `--rules limits.json` makes any limit stricter for one design:

```json
{ "minThicknessMm": 3, "maxHoleToWidthRatio": 0.4, "edgeClearanceFactor": 2, "bendClearanceFactor": 2, "minHoleSpacingFactor": 2.5, "minBendRadiusFactor": 1 }
```

Limits weaker than the assignment's are rejected. Bend-radius values are typical starting points; confirm them with the material supplier.

**Defaults:** an omitted bend radius becomes `R = T` and an omitted width becomes `W = 60 mm`. Both are listed under `assumptions` in the output. Use `--default-width <mm>` to change the width, or `--strict` to reject omitted values.

---

## Required Test Cases & Generated Outputs

| Case | L1 | L2 | W | T | R | D | N | Result | Mild Steel Mass |
|---|---:|---:|---:|---:|---:|---:|---:|---|---:|
| **Case 1: Compact** | 100 | 80 | 40 | 3 | 3 | 8 | 2 | **VALID** (`outputs/case1/`) | `160.18 g` |
| **Case 2: Heavy-Duty** | 400 | 250 | 100 | 8 | 10 | 16 | 4 | **VALID** (`outputs/case2/`) | `3,893.01 g` |
| **Case 3: Invalid DFM** | 60 | 50 | 20 | 1.5 | 2 | 12 | 3 | **BLOCKED** (`outputs/case3/validation_report.json` only — 0 CAD files) | — |

See [docs/GeometryAssumptions.md](docs/GeometryAssumptions.md), [docs/TEST_MATRIX.md](docs/TEST_MATRIX.md), and [docs/Project_Plan_and_Overview.pdf](docs/Project_Plan_and_Overview.pdf) for full documentation.
