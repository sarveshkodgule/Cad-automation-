using BracketCad.Core.Models;

namespace BracketCad.Core.Geometry;

/// <summary>
/// Computed 3D center coordinates for a single mounting hole.
/// Follows documented convention: X along L2 (horizontal), Z along L1 (vertical), Y along width W.
/// </summary>
public sealed record HoleCenter(
    string Leg,
    int Index,
    double DistanceFromOuterCornerMm,
    double XMm,
    double YMm,
    double ZMm,
    double DiameterMm);

/// <summary>
/// Computed hole layout and clearance metrics for both bracket legs.
/// </summary>
public sealed record HoleLayout(
    IReadOnlyList<HoleCenter> Leg1Holes,
    IReadOnlyList<HoleCenter> Leg2Holes,
    double MinBendClearanceMm,
    double MinEdgeClearanceMm,
    double Leg1UsableSpanMm,
    double Leg2UsableSpanMm,
    double? Leg1SpacingMm,
    double? Leg2SpacingMm)
{
    public IReadOnlyList<HoleCenter> AllHoles => [.. Leg1Holes, .. Leg2Holes];
}

/// <summary>
/// Computes evenly spaced mounting-hole centers on both bracket legs.
/// Engineering policy (from docs/GeometryAssumptions.md):
/// - First hole center from outer bend corner: >= R + T + 1.5 * D
/// - Last hole center from far outer edge: >= 1.5 * D
/// - Adjacent hole centers (N >= 2): >= D (no overlapping holes)
/// - Remaining available span is distributed evenly (N == 1 is centered in the allowed span).
/// </summary>
public static class HoleLayoutCalculator
{
    public const double ToleranceMm = 1e-9;

    public static double ComputeMinBendClearanceMm(BracketParameters parameters) =>
        parameters.BendRadiusMm + parameters.ThicknessMm + (1.5 * parameters.HoleDiameterMm);

    public static double ComputeMinEdgeClearanceMm(BracketParameters parameters) =>
        1.5 * parameters.HoleDiameterMm;

    public static double ComputeUsableSpanMm(double legLengthMm, double bendClearanceMm, double edgeClearanceMm) =>
        (legLengthMm - edgeClearanceMm) - bendClearanceMm;

    public static bool TryCalculate(
        BracketParameters parameters,
        out HoleLayout? layout,
        out IReadOnlyList<string> legErrors)
    {
        var errors = new List<string>();
        var minBend = ComputeMinBendClearanceMm(parameters);
        var minEdge = ComputeMinEdgeClearanceMm(parameters);
        var widthCenterY = parameters.WidthMm / 2.0;

        var leg1Span = ComputeUsableSpanMm(parameters.Leg1LengthMm, minBend, minEdge);
        var leg2Span = ComputeUsableSpanMm(parameters.Leg2LengthMm, minBend, minEdge);

        var leg1Holes = ComputeLegHoles(
            "Leg1",
            parameters.Leg1LengthMm,
            parameters.ThicknessMm,
            widthCenterY,
            parameters.HoleDiameterMm,
            parameters.HolesPerLeg,
            minBend,
            leg1Span,
            isVerticalLeg: true,
            out var leg1Spacing,
            errors);

        var leg2Holes = ComputeLegHoles(
            "Leg2",
            parameters.Leg2LengthMm,
            parameters.ThicknessMm,
            widthCenterY,
            parameters.HoleDiameterMm,
            parameters.HolesPerLeg,
            minBend,
            leg2Span,
            isVerticalLeg: false,
            out var leg2Spacing,
            errors);

        if (errors.Count > 0)
        {
            layout = null;
            legErrors = errors;
            return false;
        }

        layout = new HoleLayout(
            leg1Holes,
            leg2Holes,
            minBend,
            minEdge,
            leg1Span,
            leg2Span,
            leg1Spacing,
            leg2Spacing);
        legErrors = [];
        return true;
    }

    public static HoleLayout Calculate(BracketParameters parameters)
    {
        if (!TryCalculate(parameters, out var layout, out var errors) || layout is null)
        {
            throw new InvalidOperationException($"Cannot compute hole layout: {string.Join("; ", errors)}");
        }

        return layout;
    }

    private static List<HoleCenter> ComputeLegHoles(
        string legName,
        double legLengthMm,
        double thicknessMm,
        double widthCenterY,
        double holeDiameterMm,
        int holesPerLeg,
        double minBendClearanceMm,
        double usableSpanMm,
        bool isVerticalLeg,
        out double? spacingMm,
        List<string> errors)
    {
        spacingMm = null;
        if (holesPerLeg < 1)
        {
            errors.Add($"{legName}: holesPerLeg must be >= 1.");
            return [];
        }

        if (usableSpanMm < -ToleranceMm)
        {
            errors.Add(
                $"{legName}: usable span is {usableSpanMm:0.###} mm (leg length {legLengthMm:0.###} mm cannot satisfy bend clearance {minBendClearanceMm:0.###} mm + edge clearance {1.5 * holeDiameterMm:0.###} mm).");
            return [];
        }

        var clampedSpan = Math.Max(0.0, usableSpanMm);
        var holes = new List<HoleCenter>(holesPerLeg);

        if (holesPerLeg == 1)
        {
            var centerDist = minBendClearanceMm + (clampedSpan / 2.0);
            holes.Add(CreateHole(legName, 1, centerDist, thicknessMm, widthCenterY, holeDiameterMm, isVerticalLeg));
            return holes;
        }

        var spacing = clampedSpan / (holesPerLeg - 1);
        spacingMm = spacing;

        if (spacing < holeDiameterMm - ToleranceMm)
        {
            errors.Add(
                $"{legName}: center-to-center spacing {spacing:0.###} mm is less than hole diameter {holeDiameterMm:0.###} mm for {holesPerLeg} holes (usable span: {clampedSpan:0.###} mm).");
            return [];
        }

        for (var i = 0; i < holesPerLeg; i++)
        {
            var dist = minBendClearanceMm + (i * spacing);
            holes.Add(CreateHole(legName, i + 1, dist, thicknessMm, widthCenterY, holeDiameterMm, isVerticalLeg));
        }

        return holes;
    }

    private static HoleCenter CreateHole(
        string legName,
        int index,
        double distanceFromOuterCornerMm,
        double thicknessMm,
        double widthCenterY,
        double holeDiameterMm,
        bool isVerticalLeg)
    {
        // Place reference center on the mid-plane of each leg wall.
        var halfThickness = thicknessMm / 2.0;
        var x = isVerticalLeg ? halfThickness : distanceFromOuterCornerMm;
        var z = isVerticalLeg ? distanceFromOuterCornerMm : halfThickness;
        return new HoleCenter(legName, index, distanceFromOuterCornerMm, x, widthCenterY, z, holeDiameterMm);
    }
}
