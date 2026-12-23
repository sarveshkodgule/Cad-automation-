# Changelog

## Unreleased

### Adjustable DFM limits
- Added `DfmRules` and `Material`: limits can differ per metal (`--material`) or per design (`--rules`), and in the web UI. They can only be stricter than the assignment's.
- Added `DFM-06`, a minimum bend radius for stainless steel and aluminum. It is off for mild steel, so the assignment's cases are unchanged.
- Added a test that builds or blocks 1,000 random designs and checks each against the assignment's rules.

### Assignment alignment
- Omitted `bendRadiusMm` now defaults to `T` and omitted `widthMm` to 60 mm, both disclosed in `assumptions`. Added `--strict` to reject omitted values.
- A leg too short for one hole now reports both `DFM-03` and `DFM-04`; previously only `DFM-03` was reported.
- Rebuilt the 3D mesh as one watertight outer skin without internal walls, and added the `manifold` check to `manifest.json`.
- Drawing now dimensions the first hole from the bend corner on both legs (`C1`, `C`), and the title block names the selected material.
- Web UI: blocked designs clear old metrics and can be repaired from chat, unrecognised chat text no longer hides a valid model, invalid numbers show as `DFM-00`, and the 3D view uses correct shading and right-handed axes.

### Enhancements — LLM Adapter, Manifold Check, 3-View DXF, Web UI & CI
- Added optional `OpenAiCompatibleIntentParser` (`src/BracketCad.Intent/llm_adapter.py`) + `.env.example` with schema validation, timeout, retries, secret redaction, and automatic deterministic fallback (4 offline unit tests in `test_llm_adapter.py`).
- Added `ManifoldReport` / `AnalyzeManifold()` directed-edge check in `TriangleMesh` and exposed it in `ModelGenerationResult`.
- Added **Side View** (`Leg1` hole circles, width `W`, centerlines, spacing `P1`) to `DrawingGenerator` for a complete Front + Side + Top 3-view DXF blueprint.
- Added lightweight ASP.NET Minimal API Web UI (`src/BracketCad.Web/`) with offline Canvas 3D orbit viewer, live 3-view DXF preview, DFM error reporting, and one-click STL/OBJ/DXF downloads.
- Added GitHub Actions CI workflow (`.github/workflows/ci.yml`) running .NET build/test + Python Ruff/pytest on every push & PR.

### Phase A2-5 — End-to-end integration, outputs, documentation, and final audit
- Added CLI `generate-all` command accepting either `--input <file.json>` or `--text "<request>"`, producing `bracket.stl`, `bracket.obj`, `bracket.dxf`, and `manifest.json` for valid cases, and `validation_report.json` only (zero CAD files) for invalid cases.
- Added `EndToEndPipelineTests` verifying full NL and structured JSON pipelines and Case 3 fail-closed behavior.
- Generated and committed final submission artifacts in `outputs/case1/`, `outputs/case2/`, and `outputs/case3/`.
- Updated `README.md` with full setup instructions, PowerShell runbook, geometric math explanation, and live rendered preview (`docs/case1_cad_preview.png`).

### Phase A2-4 — Layered 2D DXF manufacturing drawing
- Added `IxMilia.Dxf` (`0.8.4`) to `BracketCad.Core`.
- Added `DrawingGenerator` generating millimetre DXF drawings with the exact 4 required layers (`VISIBLE_EDGES`, `CENTERLINES`, `DIMENSIONS`, `TITLE_BLOCK`), front & top orthographic views, dynamic annotation offsets scaled for `100-400 mm`, and title block with parameters and mild-steel mass.
- Added fail-closed CLI `generate-drawing` command.
- Added `DrawingGeneratorTests` covering `D01-D12` (reopening exported DXF in `IxMilia.Dxf`).

### Phase A2-3 — 3D parametric model export and mass calculation
- Added `MassCalculator` (exact analytical volume: straight legs + quarter-annulus bend - `2N` cylindrical through-holes × configurable density `7.85 g/cm^3`).
- Added `TriangleMesh` (`Vec3`, `Triangle`, bounding box, signed volume, ASCII STL/OBJ exporters, ASCII STL reader).
- Added `IModelGenerator` and pure-C# `LBracketMeshGenerator` (zero external CAD binaries required) building true curved inner/outer bend and `2N` cylindrical through-holes.
- Added CLI `generate-model` command (fail-closed: invalid inputs produce zero CAD files).
- Added `ModelGeneratorAndMassTests` covering `G01-G09`.

### Phase A2-2 — Deterministic DFM validator and hole layout
- Added `DesignViolation`, `DesignRuleException`, and `DesignValidator` enforcing all 5 DFM rules (`T >= 2.0`, `D <= 0.5*W`, edge clearance `>= 1.5*D`, bend clearance `>= R+T+1.5*D`, and `N`-hole fit/spacing) and collecting all violations in one pass.
- Added `HoleLayoutCalculator` computing exact `(x, y, z)` coordinates for all `2N` holes on both legs.
- Upgraded CLI `validate` command to run both strict JSON loading and DFM validation.
- Added `DesignValidatorAndHoleLayoutTests` covering `C01-C16` (including exact boundaries and multi-violation reporting).

### Phase A2-1 — Python AI/NLP intent parser and C# boundary
- Added deterministic Python intent parser (`src/BracketCad.Intent/intent_parser.py`) with unit normalization (`mm`/`cm`/`in`/`m`), conflict/ambiguity/missing detection, explicit default disclosure, and Draft 2020-12 schema validation.
- Added `pyproject.toml` and pytest suite (`tests/intent_parser_tests/test_intent_parser.py`) covering `P01-P12` and CLI exit codes.
- Added C# `IIntentParser`, `PythonIntentParserClient` (using `ProcessStartInfo.ArgumentList` + timeout + strict C# re-validation), and CLI `parse` command.
- Added `PythonIntentParserClientTests` and `docs/Project_Plan_and_Overview.pdf`.

### Phase A2-0 — Solution setup, schema, and geometry assumptions
- Created `BracketCad.sln` targeting `net10.0` (`BracketCad.Core`, `BracketCad.Cli`, `BracketCad.Core.Tests`).
- Added `BracketParameters`, `BracketPolicyOptions`, and strict `BracketParameterJsonLoader`.
- Added JSON Schema (`src/BracketCad.Intent/schema.json`) and Python `requirements.txt`.
- Added test fixtures (`testdata/case1_compact.json`, `case2_heavy_duty.json`, `case3_invalid.json`, `natural_language_examples.json`).
- Added `.gitignore`, `.editorconfig`, `README.md`, and finalized `docs/GeometryAssumptions.md`.
- Added xUnit contract/schema tests in `BracketParameterJsonLoaderTests`.
