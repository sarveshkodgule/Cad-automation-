namespace BracketCad.Core.Models;

/// <summary>
/// Explicit, configurable engineering and policy defaults.
/// No default is applied silently: every default used is recorded in <see cref="LoadedBracketParameters.Assumptions"/>.
/// </summary>
public sealed record BracketPolicyOptions
{
    /// <summary>
    /// Allows omitted bendRadiusMm (R) to default to thicknessMm (T) when explicitly enabled.
    /// Disabled by default in strict mode.
    /// </summary>
    public bool AllowDefaultBendRadiusToThickness { get; init; }

    /// <summary>
    /// Optional explicit default width (W) in mm used only if widthMm is omitted.
    /// Null by default so omitted width is rejected rather than silently guessed.
    /// </summary>
    public double? DefaultWidthMm { get; init; }

    /// <summary>
    /// Configurable mild-steel density assumption in g/cm^3 (default 7.85 g/cm^3 per assignment brief).
    /// </summary>
    public double MaterialDensityGPerCm3 { get; init; } = 7.85;

    /// <summary>
    /// Documented upper safety bounds to reject absurd numeric inputs (mm / count).
    /// </summary>
    public double MaxLegLengthMm { get; init; } = 5000.0;
    public double MaxWidthMm { get; init; } = 2000.0;
    public double MaxThicknessMm { get; init; } = 200.0;
    public double MaxBendRadiusMm { get; init; } = 500.0;
    public double MaxHoleDiameterMm { get; init; } = 500.0;
    public int MaxHolesPerLeg { get; init; } = 100;
}

/// <summary>
/// Result of loading <see cref="BracketParameters"/> alongside any explicitly disclosed assumptions.
/// </summary>
public sealed record LoadedBracketParameters(
    BracketParameters Parameters,
    IReadOnlyList<string> Assumptions);
