using BracketCad.Core.Models;

namespace BracketCad.Core.Geometry;

/// <summary>
/// Calculated solid volume and mass breakdown for an L-bracket.
/// </summary>
public sealed record MassReport(
    double GrossCrossSectionAreaMm2,
    double GrossVolumeMm3,
    double TotalHoleVolumeMm3,
    double NetVolumeMm3,
    double NetVolumeCm3,
    double DensityGPerCm3,
    double MassGrams,
    double MassKilograms,
    string Method)
{
    /// <summary>Material label for the title block, identified from the density used.</summary>
    public string MaterialName => DensityGPerCm3 switch
    {
        MassCalculator.DefaultSteelDensityGPerCm3 => "MILD STEEL",
        8.00 => "STAINLESS STEEL 304",
        2.70 => "ALUMINUM 6061",
        _ => "CUSTOM MATERIAL"
    };
}

/// <summary>
/// Computes analytical solid volume and mild-steel mass (configurable density, default 7.85 g/cm^3).
/// Cross-section uses exact L-profile geometry:
///   - Bend quarter-annulus: pi/4 * ((R + T)^2 - R^2)
///   - Vertical straight leg: (L1 - (R + T)) * T
///   - Horizontal straight leg: (L2 - (R + T)) * T
/// Subtracts exact cylindrical volume for all 2N through-holes: 2N * pi * (D/2)^2 * T.
/// </summary>
public static class MassCalculator
{
    public const double DefaultSteelDensityGPerCm3 = 7.85;

    public static MassReport Calculate(
        BracketParameters parameters,
        double densityGPerCm3 = DefaultSteelDensityGPerCm3)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (!double.IsFinite(densityGPerCm3) || densityGPerCm3 <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(densityGPerCm3), "Density must be finite and > 0 g/cm^3.");
        }

        var l1 = parameters.Leg1LengthMm;
        var l2 = parameters.Leg2LengthMm;
        var w = parameters.WidthMm;
        var t = parameters.ThicknessMm;
        var r = parameters.BendRadiusMm;
        var d = parameters.HoleDiameterMm;
        var totalHoles = parameters.HolesPerLeg * 2;

        var outerRadius = r + t;
        var bendArea = (Math.PI / 4.0) * ((outerRadius * outerRadius) - (r * r));
        var leg1StraightArea = Math.Max(0.0, l1 - outerRadius) * t;
        var leg2StraightArea = Math.Max(0.0, l2 - outerRadius) * t;

        var grossArea = bendArea + leg1StraightArea + leg2StraightArea;
        var grossVolumeMm3 = grossArea * w;

        var holeRadius = d / 2.0;
        var singleHoleVolumeMm3 = Math.PI * holeRadius * holeRadius * t;
        var totalHoleVolumeMm3 = totalHoles * singleHoleVolumeMm3;

        var netVolumeMm3 = grossVolumeMm3 - totalHoleVolumeMm3;
        if (netVolumeMm3 <= 0)
        {
            throw new InvalidOperationException($"Calculated net bracket volume is non-positive ({netVolumeMm3:0.###} mm^3).");
        }

        var netVolumeCm3 = netVolumeMm3 / 1000.0;
        var massGrams = netVolumeCm3 * densityGPerCm3;
        var massKg = massGrams / 1000.0;

        return new MassReport(
            GrossCrossSectionAreaMm2: grossArea,
            GrossVolumeMm3: grossVolumeMm3,
            TotalHoleVolumeMm3: totalHoleVolumeMm3,
            NetVolumeMm3: netVolumeMm3,
            NetVolumeCm3: netVolumeCm3,
            DensityGPerCm3: densityGPerCm3,
            MassGrams: massGrams,
            MassKilograms: massKg,
            Method: "Exact analytical solid volume (straight legs + quarter-annulus bend - 2N cylindrical holes)");
    }
}
