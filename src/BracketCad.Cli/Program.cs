using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using BracketCad.Core.Drawing;
using BracketCad.Core.Geometry;
using BracketCad.Core.Intent;
using BracketCad.Core.Models;
using BracketCad.Core.Serialization;
using BracketCad.Core.Validation;

namespace BracketCad.Cli;

internal static class Program
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true
    };

    private static readonly JsonSerializerOptions RulesJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
        {
            PrintUsage();
            return 0;
        }

        var command = args[0].ToLowerInvariant();
        return command switch
        {
            "validate" => RunValidate(args[1..]),
            "parse" => await RunParseAsync(args[1..]),
            "generate-model" => RunGenerateModel(args[1..]),
            "generate-drawing" => RunGenerateDrawing(args[1..]),
            "generate-all" => await RunGenerateAllAsync(args[1..]),
            _ => UnknownCommand(args[0])
        };
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'. Supported: parse, validate, generate-model, generate-drawing, generate-all.");
        PrintUsage();
        return 2;
    }

    private static async Task<int> RunGenerateAllAsync(string[] args)
    {
        if (!TryParseCommonOptions(args, out var inputPath, out var requestText, out var outputDir, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(inputPath) == string.IsNullOrWhiteSpace(requestText))
        {
            Console.Error.WriteLine("Provide exactly one of --input <file.json> or --text \"<request>\".");
            return 2;
        }

        if (string.IsNullOrWhiteSpace(outputDir))
        {
            Console.Error.WriteLine("The --out <directory> option is required.");
            return 2;
        }

        BracketParameters parameters;
        IReadOnlyList<string> assumptions;
        IReadOnlyList<string> warnings = [];
        string sourceMode;

        if (!string.IsNullOrWhiteSpace(requestText))
        {
            sourceMode = "natural_language";
            var parser = PythonIntentParserClient.CreateDefault(FindRepositoryRoot());
            var parseResult = await parser.ParseAsync(requestText, options);
            warnings = parseResult.Warnings;

            if (!parseResult.IsSuccess || parseResult.Parameters is null)
            {
                Directory.CreateDirectory(outputDir);
                var parseReport = new
                {
                    status = "parse_error",
                    sourceMode,
                    generatedAtUtc = DateTimeOffset.UtcNow,
                    assumptions = parseResult.Assumptions,
                    warnings,
                    errors = parseResult.Errors,
                    artifacts = Array.Empty<string>()
                };
                var reportPath = Path.Combine(outputDir, "validation_report.json");
                File.WriteAllText(reportPath, JsonSerializer.Serialize(parseReport, PrettyJson));
                Console.Error.WriteLine(JsonSerializer.Serialize(parseReport, PrettyJson));
                return 1;
            }

            parameters = parseResult.Parameters;
            assumptions = parseResult.Assumptions;
        }
        else
        {
            sourceMode = "structured_json";
            try
            {
                var loaded = BracketParameterJsonLoader.LoadFromFile(inputPath!, options);
                parameters = loaded.Parameters;
                assumptions = loaded.Assumptions;
            }
            catch (BracketInputException ex)
            {
                Directory.CreateDirectory(outputDir);
                var inputReport = new
                {
                    status = "input_error",
                    sourceMode,
                    generatedAtUtc = DateTimeOffset.UtcNow,
                    errors = ex.Errors,
                    artifacts = Array.Empty<string>()
                };
                File.WriteAllText(Path.Combine(outputDir, "validation_report.json"), JsonSerializer.Serialize(inputReport, PrettyJson));
                Console.Error.WriteLine(JsonSerializer.Serialize(inputReport, PrettyJson));
                return 1;
            }
        }

        var validation = DesignValidator.Validate(parameters, options.Rules);
        if (!validation.IsValid || validation.HoleLayout is null)
        {
            Directory.CreateDirectory(outputDir);
            var report = new
            {
                status = "invalid",
                sourceMode,
                generatedAtUtc = DateTimeOffset.UtcNow,
                message = "DFM validation failed — no STL, OBJ, or DXF files were generated.",
                parameters,
                assumptions,
                warnings,
                dfmRules = options.Rules,
                violationCount = validation.Violations.Count,
                violations = validation.Violations,
                artifacts = Array.Empty<string>()
            };
            var reportPath = Path.Combine(outputDir, "validation_report.json");
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, PrettyJson));
            Console.Error.WriteLine(JsonSerializer.Serialize(report, PrettyJson));
            return 1;
        }

        var holeLayout = validation.HoleLayout;
        var model = new LBracketMeshGenerator().Generate(parameters, holeLayout, outputDir, options);
        var drawing = new DrawingGenerator().Generate(parameters, holeLayout, model.Mass, outputDir);

        var manifest = new
        {
            status = "generated",
            generatorVersion = "1.0.0",
            sourceMode,
            generatedAtUtc = DateTimeOffset.UtcNow,
            parameters,
            assumptions,
            warnings,
            dfmRules = options.Rules,
            holeLayout,
            mass = model.Mass,
            model = new
            {
                stlFile = Path.GetFileName(model.StlPath),
                objFile = Path.GetFileName(model.ObjPath),
                boundingBox = model.BoundingBox,
                triangleCount = model.TriangleCount,
                holeCount = model.HoleCount,
                innerBendRadiusMm = model.InnerBendRadiusMm,
                outerBendRadiusMm = model.OuterBendRadiusMm,
                meshVolumeMm3 = model.MeshVolumeMm3,
                manifold = model.Manifold
            },
            drawing = new
            {
                dxfFile = Path.GetFileName(drawing.DxfPath),
                layers = drawing.Layers,
                sheetWidthMm = drawing.SheetWidthMm,
                sheetHeightMm = drawing.SheetHeightMm,
                annotationOffsetMm = drawing.AnnotationOffsetMm
            },
            artifacts = new[]
            {
                Path.GetFileName(model.StlPath),
                Path.GetFileName(model.ObjPath),
                Path.GetFileName(drawing.DxfPath),
                "manifest.json"
            }
        };

        var manifestPath = Path.Combine(outputDir, "manifest.json");
        var manifestJson = JsonSerializer.Serialize(manifest, PrettyJson);
        File.WriteAllText(manifestPath, manifestJson);
        Console.WriteLine(manifestJson);
        return 0;
    }

    private static int RunGenerateDrawing(string[] args)
    {
        if (!TryParseCommonOptions(args, out var inputPath, out _, out var outputDir, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(inputPath))
        {
            Console.Error.WriteLine("The --input <path> option is required.");
            return 2;
        }

        if (string.IsNullOrWhiteSpace(outputDir))
        {
            Console.Error.WriteLine("The --out <directory> option is required.");
            return 2;
        }

        try
        {
            var loaded = BracketParameterJsonLoader.LoadFromFile(inputPath, options);
            var holeLayout = DesignValidator.ValidateOrThrow(loaded.Parameters, options.Rules);
            var massReport = MassCalculator.Calculate(loaded.Parameters, options.MaterialDensityGPerCm3);
            var drawing = new DrawingGenerator().Generate(loaded.Parameters, holeLayout, massReport, outputDir);

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "generated",
                parameters = loaded.Parameters,
                assumptions = loaded.Assumptions,
                drawing
            }, PrettyJson));
            return 0;
        }
        catch (BracketInputException ex)
        {
            Console.Error.WriteLine("Input validation FAILED (no DXF written):");
            PrintErrors(ex.Errors);
            return 1;
        }
        catch (DesignRuleException ex)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "invalid",
                message = "DFM validation failed — no DXF file was written.",
                violationCount = ex.Violations.Count,
                violations = ex.Violations
            }, PrettyJson));
            return 1;
        }
    }

    private static int RunGenerateModel(string[] args)
    {
        if (!TryParseCommonOptions(args, out var inputPath, out _, out var outputDir, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(inputPath))
        {
            Console.Error.WriteLine("The --input <path> option is required.");
            return 2;
        }

        if (string.IsNullOrWhiteSpace(outputDir))
        {
            Console.Error.WriteLine("The --out <directory> option is required.");
            return 2;
        }

        try
        {
            var loaded = BracketParameterJsonLoader.LoadFromFile(inputPath, options);
            var holeLayout = DesignValidator.ValidateOrThrow(loaded.Parameters, options.Rules);

            var generator = new LBracketMeshGenerator();
            var model = generator.Generate(loaded.Parameters, holeLayout, outputDir, options);

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "generated",
                parameters = loaded.Parameters,
                assumptions = loaded.Assumptions,
                model
            }, PrettyJson));
            return 0;
        }
        catch (BracketInputException ex)
        {
            Console.Error.WriteLine("Input validation FAILED (no 3D files written):");
            PrintErrors(ex.Errors);
            return 1;
        }
        catch (DesignRuleException ex)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "invalid",
                message = "DFM validation failed — no 3D files were written.",
                violationCount = ex.Violations.Count,
                violations = ex.Violations
            }, PrettyJson));
            return 1;
        }
    }

    private static int RunValidate(string[] args)
    {
        if (!TryParseCommonOptions(args, out var inputPath, out _, out _, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(inputPath))
        {
            Console.Error.WriteLine("The --input <path> option is required.");
            return 2;
        }

        try
        {
            var loaded = BracketParameterJsonLoader.LoadFromFile(inputPath, options);
            var validation = DesignValidator.Validate(loaded.Parameters, options.Rules);

            if (!validation.IsValid)
            {
                var errorOutput = new
                {
                    status = "invalid",
                    parameters = loaded.Parameters,
                    assumptions = loaded.Assumptions,
                    violationCount = validation.Violations.Count,
                    violations = validation.Violations
                };
                Console.Error.WriteLine(JsonSerializer.Serialize(errorOutput, PrettyJson));
                return 1;
            }

            var validOutput = new
            {
                status = "valid",
                parameters = loaded.Parameters,
                assumptions = loaded.Assumptions,
                holeLayout = validation.HoleLayout
            };
            Console.WriteLine(JsonSerializer.Serialize(validOutput, PrettyJson));
            return 0;
        }
        catch (BracketInputException ex)
        {
            Console.Error.WriteLine("Input validation FAILED:");
            PrintErrors(ex.Errors);
            return 1;
        }
    }

    private static async Task<int> RunParseAsync(string[] args)
    {
        if (!TryParseCommonOptions(args, out _, out var requestText, out _, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(requestText))
        {
            Console.Error.WriteLine("The --text \"...\" option is required.");
            return 2;
        }

        var repoRoot = FindRepositoryRoot();
        var parser = PythonIntentParserClient.CreateDefault(repoRoot);
        var result = await parser.ParseAsync(requestText, options);

        var output = new
        {
            status = result.IsSuccess ? "ok" : "error",
            parameters = result.Parameters,
            assumptions = result.Assumptions,
            warnings = result.Warnings,
            errors = result.Errors
        };

        Console.WriteLine(JsonSerializer.Serialize(output, PrettyJson));
        return result.IsSuccess ? 0 : 1;
    }

    private static bool TryParseCommonOptions(
        string[] args,
        out string? inputPath,
        out string? requestText,
        out string? outputDir,
        out BracketPolicyOptions options,
        out string? error)
    {
        inputPath = null;
        requestText = null;
        outputDir = null;
        double? defaultWidthMm = null;
        bool allowDefaultBendRadius = false;
        bool strict = false;
        var material = Material.MildSteel;
        string? rulesPath = null;
        error = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--input":
                case "-i":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing value for --input.";
                        options = new BracketPolicyOptions();
                        return false;
                    }
                    inputPath = args[++i];
                    break;
                case "--out":
                case "-o":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing value for --out.";
                        options = new BracketPolicyOptions();
                        return false;
                    }
                    outputDir = args[++i];
                    break;
                case "--text":
                case "-t":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing value for --text.";
                        options = new BracketPolicyOptions();
                        return false;
                    }
                    requestText = args[++i];
                    break;
                case "--default-width":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedWidth))
                    {
                        error = "Invalid numeric value for --default-width.";
                        options = new BracketPolicyOptions();
                        return false;
                    }
                    defaultWidthMm = parsedWidth;
                    break;
                case "--default-bend-radius-to-thickness":
                    allowDefaultBendRadius = true;
                    break;
                case "--material":
                    if (i + 1 >= args.Length || Material.Find(args[++i]) is not Material found)
                    {
                        error = $"Unknown or missing --material. Supported: {string.Join(", ", Material.All.Select(m => m.Id))}.";
                        options = new BracketPolicyOptions();
                        return false;
                    }
                    material = found;
                    break;
                case "--rules":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing value for --rules.";
                        options = new BracketPolicyOptions();
                        return false;
                    }
                    rulesPath = args[++i];
                    break;
                case "--strict":
                    strict = true;
                    break;
                default:
                    error = $"Unknown option '{args[i]}'.";
                    options = new BracketPolicyOptions();
                    return false;
            }
        }

        if (!TryLoadRules(rulesPath, material.Rules, out var rules, out error))
        {
            options = new BracketPolicyOptions();
            return false;
        }

        // Omitted W and R use the disclosed policy defaults; --strict rejects them unless a flag supplies one.
        var policy = strict ? BracketPolicyOptions.Strict : new BracketPolicyOptions();
        options = policy with
        {
            DefaultWidthMm = defaultWidthMm ?? policy.DefaultWidthMm,
            AllowDefaultBendRadiusToThickness = allowDefaultBendRadius || policy.AllowDefaultBendRadiusToThickness,
            MaterialDensityGPerCm3 = material.DensityGPerCm3,
            Rules = rules
        };
        return true;
    }

    /// <summary>Applies the limits in a JSON file on top of the material's limits. Limits not in the file are kept.</summary>
    private static bool TryLoadRules(string? path, DfmRules materialRules, out DfmRules rules, out string? error)
    {
        rules = materialRules;
        error = null;
        if (path is null)
        {
            return true;
        }

        try
        {
            var merged = JsonSerializer.SerializeToNode(materialRules, RulesJson)!.AsObject();
            foreach (var (name, value) in JsonNode.Parse(File.ReadAllText(path))!.AsObject())
            {
                merged[name] = value?.DeepClone();
            }

            rules = merged.Deserialize<DfmRules>(RulesJson)!;
            error = rules.FindErrors() is { Count: > 0 } errors ? string.Join(Environment.NewLine, errors) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or NullReferenceException)
        {
            error = $"Could not read DFM limits from '{path}': {ex.Message}";
        }

        return error is null;
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "BracketCad.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        return Directory.GetCurrentDirectory();
    }

    private static void PrintErrors(IReadOnlyList<string> errors)
    {
        foreach (var err in errors)
        {
            Console.Error.WriteLine($"  - {err}");
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("BracketCad CLI v1.0.0");
        Console.WriteLine("Usage:");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- parse --text \"<request>\" [--default-width <mm>] [--default-bend-radius-to-thickness] [--strict] [--material <id>] [--rules <file.json>]");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- validate --input <file.json> [--default-width <mm>] [--default-bend-radius-to-thickness] [--strict] [--material <id>] [--rules <file.json>]");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- generate-model --input <file.json> --out <dir> [--default-width <mm>] [--default-bend-radius-to-thickness] [--strict] [--material <id>] [--rules <file.json>]");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- generate-drawing --input <file.json> --out <dir> [--default-width <mm>] [--default-bend-radius-to-thickness] [--strict] [--material <id>] [--rules <file.json>]");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- generate-all (--input <file.json> | --text \"<request>\") --out <dir> [--default-width <mm>] [--default-bend-radius-to-thickness] [--strict] [--material <id>] [--rules <file.json>]");
    }
}
