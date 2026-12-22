# Changelog

## Unreleased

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
