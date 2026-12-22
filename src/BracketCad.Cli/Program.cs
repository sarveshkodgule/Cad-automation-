using System.Globalization;
using System.Text.Json;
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
            _ => UnknownCommand(args[0])
        };
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown or not-yet-implemented command '{command}'. Phase A2-4 supports: parse, validate, generate-model, generate-drawing.");
        PrintUsage();
        return 2;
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
            var holeLayout = DesignValidator.ValidateOrThrow(loaded.Parameters);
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
            var holeLayout = DesignValidator.ValidateOrThrow(loaded.Parameters);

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
            var validation = DesignValidator.Validate(loaded.Parameters);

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
                default:
                    error = $"Unknown option '{args[i]}'.";
                    options = new BracketPolicyOptions();
                    return false;
            }
        }

        options = new BracketPolicyOptions
        {
            DefaultWidthMm = defaultWidthMm,
            AllowDefaultBendRadiusToThickness = allowDefaultBendRadius
        };
        return true;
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
        Console.WriteLine("BracketCad CLI (Phase A2-4)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- parse --text \"<request>\" [--default-width <mm>] [--default-bend-radius-to-thickness]");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- validate --input <file.json> [--default-width <mm>] [--default-bend-radius-to-thickness]");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- generate-model --input <file.json> --out <dir> [--default-width <mm>] [--default-bend-radius-to-thickness]");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- generate-drawing --input <file.json> --out <dir> [--default-width <mm>] [--default-bend-radius-to-thickness]");
    }
}
