using System.Text.Json;
using BracketCad.Core.Models;
using BracketCad.Core.Serialization;

namespace BracketCad.Cli;

internal static class Program
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true
    };

    private static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
        {
            PrintUsage();
            return 0;
        }

        var command = args[0].ToLowerInvariant();
        if (command != "validate")
        {
            Console.Error.WriteLine($"Unknown or not-yet-implemented command '{args[0]}'. Phase A2-0 supports: validate.");
            PrintUsage();
            return 2;
        }

        string? inputPath = null;
        double? defaultWidthMm = null;
        bool allowDefaultBendRadius = false;

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--input":
                case "-i":
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine("Missing value for --input.");
                        return 2;
                    }
                    inputPath = args[++i];
                    break;
                case "--default-width":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedWidth))
                    {
                        Console.Error.WriteLine("Invalid numeric value for --default-width.");
                        return 2;
                    }
                    defaultWidthMm = parsedWidth;
                    break;
                case "--default-bend-radius-to-thickness":
                    allowDefaultBendRadius = true;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown option '{args[i]}'.");
                    return 2;
            }
        }

        if (string.IsNullOrWhiteSpace(inputPath))
        {
            Console.Error.WriteLine("The --input <path> option is required.");
            return 2;
        }

        try
        {
            var options = new BracketPolicyOptions
            {
                DefaultWidthMm = defaultWidthMm,
                AllowDefaultBendRadiusToThickness = allowDefaultBendRadius
            };

            var loaded = BracketParameterJsonLoader.LoadFromFile(inputPath, options);
            Console.WriteLine("Input JSON schema validation: PASSED (DFM rules will be added in Phase A2-2).");
            Console.WriteLine(JsonSerializer.Serialize(loaded.Parameters, PrettyJson));

            if (loaded.Assumptions.Count > 0)
            {
                Console.WriteLine("Disclosed assumptions:");
                foreach (var assumption in loaded.Assumptions)
                {
                    Console.WriteLine($"  - {assumption}");
                }
            }

            return 0;
        }
        catch (BracketInputException ex)
        {
            Console.Error.WriteLine("Input validation FAILED:");
            foreach (var error in ex.Errors)
            {
                Console.Error.WriteLine($"  - {error}");
            }
            return 1;
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("BracketCad CLI (Phase A2-0)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  dotnet run --project src/BracketCad.Cli -- validate --input <file.json> [--default-width <mm>] [--default-bend-radius-to-thickness]");
    }
}
