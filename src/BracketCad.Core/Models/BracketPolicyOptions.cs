namespace BracketCad.Core.Models;

/// <summary>
/// Explicit, configurable engineering and policy defaults.
/// No default is applied silently: every default used is recorded in <see cref="LoadedBracketParameters.Assumptions"/>.
/// </summary>
public sealed record BracketPolicyOptions
{
    /// <summary>Default bracket width (W), taken from the assignment's worked example.</summary>
    public const double AssignmentDefaultWidthMm = 60.0;

    /// <summary>Strict policy: omitted widthMm or bendRadiusMm is rejected instead of defaulted.</summary>
    public static BracketPolicyOptions Strict { get; } = new()
    {
        AllowDefaultBendRadiusToThickness = false,
        DefaultWidthMm = null
    };

    /// <summary>
    /// Omitted bendRadiusMm (R) defaults to thicknessMm (T), per the assignment parameter table.
    /// Set to false to reject an omitted radius.
    /// </summary>
    public bool AllowDefaultBendRadiusToThickness { get; init; } = true;

    /// <summary>
    /// Default width (W) in mm used only if widthMm is omitted.
    /// Set to null to reject an omitted width.
    /// </summary>
    public double? DefaultWidthMm { get; init; } = AssignmentDefaultWidthMm;

    /// <summary>
    /// Configurable mild-steel density assumption in g/cm^3 (default 7.85 g/cm^3 per assignment brief).
    /// </summary>
    public double MaterialDensityGPerCm3 { get; init; } = 7.85;

    /// <summary>Manufacturing limits for this design. Defaults to the assignment's mandatory rules.</summary>
    public DfmRules Rules { get; init; } = DfmRules.Assignment;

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
