# Parametric L-Bracket CAD Automation

AI-assisted parametric L-bracket design automation engine using **C# / .NET 10** and **Python 3.14**.

## Pipeline

```text
Natural language -> Python IntentParser -> strict JSON -> C# BracketParameters
  -> DesignValidator (DFM) -> HoleLayoutCalculator -> ModelGenerator (STL/OBJ)
  -> DrawingGenerator (DXF, 4 layers)
```

Structured JSON bypasses NLP and enters strict C# validation directly.

## Status

- **Phase A2-0 (current):** Solution setup, `BracketParameters`, strict JSON schema & loader, `testdata/` fixtures, and approved geometry assumptions.
- **Upcoming:** `A2-1` (Python NLP parser), `A2-2` (DFM validator & hole layout), `A2-3` (3D STL/OBJ & mass), `A2-4` (4-layer DXF), `A2-5` (end-to-end integration).

## Requirements

- .NET SDK `10.0`
- Python `3.11+` (local `.venv` with `jsonschema`, `pytest`, `ruff`)

## Commands (Windows PowerShell)

```powershell
# .NET build & test
dotnet build BracketCad.sln
dotnet test BracketCad.sln --no-restore

# Validate structured JSON (Phase A2-0: schema/contract validation)
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case1_compact.json
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case2_heavy_duty.json
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case3_invalid.json
```

See [docs/GeometryAssumptions.md](docs/GeometryAssumptions.md) for documented conventions and defaults.
