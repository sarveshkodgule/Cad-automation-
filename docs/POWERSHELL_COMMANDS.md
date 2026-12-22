# Suggested PowerShell Commands

Adapt paths and CLI syntax to the actual implementation. Do not report success unless commands are executed and exit codes checked.

## Environment
```powershell
dotnet --info
py --version
git status --short
```

## .NET
```powershell
dotnet restore
dotnet build
dotnet test
dotnet format --verify-no-changes
```

## Python parser
```powershell
py -3.12 -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install --upgrade pip
python -m pip install -r src/BracketCad.Intent/requirements.txt
python -m pytest tests/intent_parser_tests -q
ruff check src/BracketCad.Intent tests/intent_parser_tests
ruff format --check src/BracketCad.Intent tests/intent_parser_tests
```

## Example CLI (adapt to actual commands)
```powershell
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case1_compact.json
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case2_heavy_duty.json
dotnet run --project src/BracketCad.Cli -- validate --input testdata/case3_invalid.json
dotnet run --project src/BracketCad.Cli -- generate-all --input testdata/case1_compact.json --out outputs/case1
dotnet run --project src/BracketCad.Cli -- generate-all --input testdata/case2_heavy_duty.json --out outputs/case2
```
