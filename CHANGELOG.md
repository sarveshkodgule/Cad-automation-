# Changelog

## Unreleased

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
