namespace BracketCad.Core.Models;

/// <summary>
/// The manufacturing limits used to check one design. The defaults are the assignment's mandatory rules.
/// Other limits may be stricter, never weaker, so the mandatory rules always hold.
/// </summary>
public sealed record DfmRules
{
    /// <summary>The assignment's mandatory limits.</summary>
    public static DfmRules Assignment { get; } = new();

    /// <summary>DFM-01: T must be at least this many millimetres.</summary>
    public double MinThicknessMm { get; init; } = 2.0;

    /// <summary>DFM-02: D must not exceed this fraction of W.</summary>
    public double MaxHoleToWidthRatio { get; init; } = 0.5;

    /// <summary>DFM-03: hole center to the leg's outer edge, as a multiple of D.</summary>
    public double EdgeClearanceFactor { get; init; } = 1.5;

    /// <summary>DFM-04: hole center to the bend corner is R + T plus this multiple of D.</summary>
    public double BendClearanceFactor { get; init; } = 1.5;

    /// <summary>DFM-05: distance between hole centers, as a multiple of D.</summary>
    public double MinHoleSpacingFactor { get; init; } = 1.0;

    /// <summary>DFM-06: R must be at least this multiple of T. 0 turns the rule off (the assignment has no such rule).</summary>
    public double MinBendRadiusFactor { get; init; }

    /// <summary>Returns one message per limit that is not a usable number or is weaker than the assignment allows.</summary>
    public IReadOnlyList<string> FindErrors()
    {
        var errors = new List<string>();
        AtLeast(nameof(MinThicknessMm), MinThicknessMm, Assignment.MinThicknessMm);
        AtLeast(nameof(EdgeClearanceFactor), EdgeClearanceFactor, Assignment.EdgeClearanceFactor);
        AtLeast(nameof(BendClearanceFactor), BendClearanceFactor, Assignment.BendClearanceFactor);
        AtLeast(nameof(MinHoleSpacingFactor), MinHoleSpacingFactor, Assignment.MinHoleSpacingFactor);
        AtLeast(nameof(MinBendRadiusFactor), MinBendRadiusFactor, Assignment.MinBendRadiusFactor);

        if (!(MaxHoleToWidthRatio > 0 && MaxHoleToWidthRatio <= Assignment.MaxHoleToWidthRatio))
        {
            errors.Add($"DFM limit {nameof(MaxHoleToWidthRatio)} must be above 0 and at most {Assignment.MaxHoleToWidthRatio:0.###}.");
        }

        return errors;

        void AtLeast(string name, double value, double minimum)
        {
            if (!double.IsFinite(value) || value < minimum)
            {
                errors.Add($"DFM limit {name} must be {minimum:0.###} or more; the assignment's rules cannot be weakened.");
            }
        }
    }
}
