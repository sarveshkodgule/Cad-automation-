using System.Text.Json;
using BracketCad.Core.Models;

namespace BracketCad.Core.Serialization;

/// <summary>
/// Exception thrown when raw JSON input violates the strict BracketParameters contract.
/// </summary>
public sealed class BracketInputException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public BracketInputException(IReadOnlyList<string> errors)
        : base($"Invalid bracket parameter input: {string.Join("; ", errors)}")
    {
        Errors = errors;
    }

    public BracketInputException(string error)
        : this([error])
    {
    }
}

/// <summary>
/// Strict JSON deserialization and structural validation boundary for <see cref="BracketParameters"/>.
/// Rejects unknown properties, missing required fields, non-finite numbers, wrong JSON types,
/// zero/negative values, and out-of-range dimensions before DFM validation runs.
/// </summary>
public static class BracketParameterJsonLoader
{
    private static readonly HashSet<string> AllowedProperties = new(StringComparer.Ordinal)
    {
        "leg1LengthMm",
        "leg2LengthMm",
        "widthMm",
        "thicknessMm",
        "bendRadiusMm",
        "holeDiameterMm",
        "holesPerLeg"
    };

    public static LoadedBracketParameters LoadFromFile(string path, BracketPolicyOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new BracketInputException("Input file path must not be empty.");
        }

        if (!File.Exists(path))
        {
            throw new BracketInputException($"Input file not found: '{path}'.");
        }

        var json = File.ReadAllText(path);
        return LoadFromJson(json, options);
    }

    public static LoadedBracketParameters LoadFromJson(string json, BracketPolicyOptions? options = null)
    {
        options ??= new BracketPolicyOptions();
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new BracketInputException("Input JSON is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
        }
        catch (JsonException ex)
        {
            throw new BracketInputException($"Malformed JSON: {ex.Message}");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BracketInputException("Root JSON value must be an object.");
            }

            var errors = new List<string>();
            var assumptions = new List<string>();
            var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

            foreach (var prop in document.RootElement.EnumerateObject())
            {
                if (!AllowedProperties.Contains(prop.Name))
                {
                    errors.Add($"Unknown property '{prop.Name}'. Allowed properties: {string.Join(", ", AllowedProperties)}.");
                    continue;
                }

                if (!properties.TryAdd(prop.Name, prop.Value))
                {
                    errors.Add($"Duplicate property '{prop.Name}'.");
                }
            }

            var leg1 = ReadPositiveFiniteDouble(properties, "leg1LengthMm", options.MaxLegLengthMm, errors);
            var leg2 = ReadPositiveFiniteDouble(properties, "leg2LengthMm", options.MaxLegLengthMm, errors);
            var thickness = ReadPositiveFiniteDouble(properties, "thicknessMm", options.MaxThicknessMm, errors);
            var holeDiameter = ReadPositiveFiniteDouble(properties, "holeDiameterMm", options.MaxHoleDiameterMm, errors);
            var holesPerLeg = ReadPositiveInt(properties, "holesPerLeg", options.MaxHolesPerLeg, errors);

            double? width = null;
            if (properties.TryGetValue("widthMm", out var widthEl))
            {
                width = ValidatePositiveFiniteDouble("widthMm", widthEl, options.MaxWidthMm, errors);
            }
            else if (options.DefaultWidthMm is double defaultWidth)
            {
                if (!double.IsFinite(defaultWidth) || defaultWidth <= 0 || defaultWidth > options.MaxWidthMm)
                {
                    errors.Add($"Configured DefaultWidthMm ({defaultWidth}) must be finite and in (0, {options.MaxWidthMm}].");
                }
                else
                {
                    width = defaultWidth;
                    assumptions.Add($"widthMm was omitted; applied explicit policy default {defaultWidth:G} mm.");
                }
            }
            else
            {
                errors.Add("Missing required property 'widthMm'. Provide widthMm explicitly or enable a disclosed default width policy.");
            }

            double? bendRadius = null;
            if (properties.TryGetValue("bendRadiusMm", out var radiusEl))
            {
                bendRadius = ValidatePositiveFiniteDouble("bendRadiusMm", radiusEl, options.MaxBendRadiusMm, errors);
            }
            else if (options.AllowDefaultBendRadiusToThickness && thickness is double resolvedThickness)
            {
                bendRadius = resolvedThickness;
                assumptions.Add($"bendRadiusMm was omitted; applied explicit policy default bendRadiusMm = thicknessMm ({resolvedThickness:G} mm).");
            }
            else if (options.AllowDefaultBendRadiusToThickness)
            {
                errors.Add("Missing 'bendRadiusMm' and cannot apply default T because 'thicknessMm' is missing or invalid.");
            }
            else
            {
                errors.Add("Missing required property 'bendRadiusMm'. Provide bendRadiusMm explicitly or enable AllowDefaultBendRadiusToThickness.");
            }

            if (errors.Count > 0)
            {
                throw new BracketInputException(errors);
            }

            var parameters = new BracketParameters
            {
                Leg1LengthMm = leg1!.Value,
                Leg2LengthMm = leg2!.Value,
                WidthMm = width!.Value,
                ThicknessMm = thickness!.Value,
                BendRadiusMm = bendRadius!.Value,
                HoleDiameterMm = holeDiameter!.Value,
                HolesPerLeg = holesPerLeg!.Value
            };

            return new LoadedBracketParameters(parameters, assumptions);
        }
    }

    private static double? ReadPositiveFiniteDouble(
        Dictionary<string, JsonElement> properties,
        string name,
        double maxAllowed,
        List<string> errors)
    {
        if (!properties.TryGetValue(name, out var element))
        {
            errors.Add($"Missing required property '{name}'.");
            return null;
        }

        return ValidatePositiveFiniteDouble(name, element, maxAllowed, errors);
    }

    private static double? ValidatePositiveFiniteDouble(
        string name,
        JsonElement element,
        double maxAllowed,
        List<string> errors)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out var value))
        {
            errors.Add($"Property '{name}' must be a finite JSON number.");
            return null;
        }

        if (!double.IsFinite(value))
        {
            errors.Add($"Property '{name}' must be a finite number (NaN/Infinity not allowed).");
            return null;
        }

        if (value <= 0)
        {
            errors.Add($"Property '{name}' must be > 0 mm (actual: {value:G}).");
            return null;
        }

        if (value > maxAllowed)
        {
            errors.Add($"Property '{name}' exceeds maximum supported limit of {maxAllowed:G} mm (actual: {value:G}).");
            return null;
        }

        return value;
    }

    private static int? ReadPositiveInt(
        Dictionary<string, JsonElement> properties,
        string name,
        int maxAllowed,
        List<string> errors)
    {
        if (!properties.TryGetValue(name, out var element))
        {
            errors.Add($"Missing required property '{name}'.");
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
        {
            errors.Add($"Property '{name}' must be an integer.");
            return null;
        }

        if (value < 1)
        {
            errors.Add($"Property '{name}' must be >= 1 (actual: {value}).");
            return null;
        }

        if (value > maxAllowed)
        {
            errors.Add($"Property '{name}' exceeds maximum supported limit of {maxAllowed} (actual: {value}).");
            return null;
        }

        return value;
    }
}
