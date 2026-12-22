# Changelog

## Unreleased

### Phase A2-0 — Solution setup, schema, and geometry assumptions
- Created `BracketCad.sln` targeting `net10.0` (`BracketCad.Core`, `BracketCad.Cli`, `BracketCad.Core.Tests`).
- Added `BracketParameters`, `BracketPolicyOptions`, and strict `BracketParameterJsonLoader`.
- Added JSON Schema (`src/BracketCad.Intent/schema.json`) and Python `requirements.txt`.
- Added test fixtures (`testdata/case1_compact.json`, `case2_heavy_duty.json`, `case3_invalid.json`, `natural_language_examples.json`).
- Added `.gitignore`, `.editorconfig`, `README.md`, and finalized `docs/GeometryAssumptions.md`.
- Added xUnit contract/schema tests in `BracketParameterJsonLoaderTests`.
