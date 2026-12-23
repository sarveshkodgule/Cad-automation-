using BracketCad.Core.Geometry;
using BracketCad.Core.Models;

namespace BracketCad.Core.Validation;

/// <summary>
/// Result of running deterministic DFM validation on <see cref="BracketParameters"/>.
/// </summary>
public sealed record DesignValidationResult(
    bool IsValid,
    IReadOnlyList<DesignViolation> Violations,
    HoleLayout? HoleLayout);

/// <summary>
/// Authoritative, deterministic Design for Manufacturing (DFM) validator.
/// Completely decoupled from NLP parsing and CAD geometry generation.
/// Limits come from <see cref="DfmRules"/>, so they can differ per material or per design.
/// Collects all applicable violations in one pass instead of failing on the first rule.
/// </summary>
public static class DesignValidator
{
    private const double ToleranceMm = HoleLayoutCalculator.ToleranceMm;

    public static DesignValidationResult Validate(BracketParameters parameters, DfmRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        rules ??= DfmRules.Assignment;
        if (rules.FindErrors() is { Count: > 0 } ruleErrors)
        {
            throw new ArgumentException(string.Join(" ", ruleErrors), nameof(rules));
        }

        var violations = new List<DesignViolation>();

        // Guard against direct C# callers bypassing BracketParameterJsonLoader.
        CheckPositiveFinite(parameters.Leg1LengthMm, "leg1LengthMm", violations);
        CheckPositiveFinite(parameters.Leg2LengthMm, "leg2LengthMm", violations);
        CheckPositiveFinite(parameters.WidthMm, "widthMm", violations);
        CheckPositiveFinite(parameters.ThicknessMm, "thicknessMm", violations);
        CheckPositiveFinite(parameters.BendRadiusMm, "bendRadiusMm", violations);
        CheckPositiveFinite(parameters.HoleDiameterMm, "holeDiameterMm", violations);

        if (parameters.HolesPerLeg < 1)
        {
            violations.Add(new DesignViolation(
                "DFM-00",
                "holesPerLeg",
                "Holes per leg must be at least 1.",
                parameters.HolesPerLeg.ToString(),
                "N >= 1",
                "Specify a positive integer count of mounting holes per leg."));
        }

        if (violations.Count > 0)
        {
            return new DesignValidationResult(false, violations, null);
        }

        // Source Rule 1: Minimum thickness (assignment: T >= 2.0 mm)
        if (parameters.ThicknessMm < rules.MinThicknessMm - ToleranceMm)
        {
            violations.Add(new DesignViolation(
                "DFM-01",
                "thicknessMm",
                $"Sheet thickness {parameters.ThicknessMm:0.###} mm is below the minimum {rules.MinThicknessMm:0.###} mm.",
                $"{parameters.ThicknessMm:0.###} mm",
                $"T >= {rules.MinThicknessMm:0.###} mm",
                $"Increase thicknessMm to at least {rules.MinThicknessMm:0.###} mm."));
        }

        // Source Rule 2: Hole-to-width ratio (assignment: D <= 0.5 * W)
        var maxAllowedDiameter = rules.MaxHoleToWidthRatio * parameters.WidthMm;
        if (parameters.HoleDiameterMm > maxAllowedDiameter + ToleranceMm)
        {
            violations.Add(new DesignViolation(
                "DFM-02",
                "holeDiameterMm",
                $"Hole diameter {parameters.HoleDiameterMm:0.###} mm exceeds {100.0 * rules.MaxHoleToWidthRatio:0.###}% of bracket width ({maxAllowedDiameter:0.###} mm).",
                $"D = {parameters.HoleDiameterMm:0.###} mm (W = {parameters.WidthMm:0.###} mm)",
                $"D <= {rules.MaxHoleToWidthRatio:0.###} * W ({maxAllowedDiameter:0.###} mm)",
                $"Reduce holeDiameterMm to <= {maxAllowedDiameter:0.###} mm or increase widthMm to >= {parameters.HoleDiameterMm / rules.MaxHoleToWidthRatio:0.###} mm."));
        }

        // Material rule: a sharp bend cracks less ductile metals (off by default; not one of the assignment's rules)
        var minBendRadius = rules.MinBendRadiusFactor * parameters.ThicknessMm;
        if (parameters.BendRadiusMm < minBendRadius - ToleranceMm)
        {
            violations.Add(new DesignViolation(
                "DFM-06",
                "bendRadiusMm",
                $"Bend radius {parameters.BendRadiusMm:0.###} mm is too sharp for this material; the metal may crack.",
                $"R = {parameters.BendRadiusMm:0.###} mm (T = {parameters.ThicknessMm:0.###} mm)",
                $"R >= {rules.MinBendRadiusFactor:0.###} * T ({minBendRadius:0.###} mm)",
                $"Increase bendRadiusMm to at least {minBendRadius:0.###} mm, reduce thicknessMm, or choose a more ductile material."));
        }

        // Source Rules 3, 4 & 5: Edge clearance, bend clearance, and N-hole fit/spacing per leg
        var minBendClearance = HoleLayoutCalculator.ComputeMinBendClearanceMm(parameters, rules);
        var minEdgeClearance = HoleLayoutCalculator.ComputeMinEdgeClearanceMm(parameters, rules);

        ValidateLegFit(
            "leg1LengthMm",
            "Leg1",
            parameters.Leg1LengthMm,
            parameters.HoleDiameterMm,
            parameters.HolesPerLeg,
            minBendClearance,
            minEdgeClearance,
            rules,
            violations);

        ValidateLegFit(
            "leg2LengthMm",
            "Leg2",
            parameters.Leg2LengthMm,
            parameters.HoleDiameterMm,
            parameters.HolesPerLeg,
            minBendClearance,
            minEdgeClearance,
            rules,
            violations);

        if (violations.Count > 0)
        {
            return new DesignValidationResult(false, violations, null);
        }

        var layout = HoleLayoutCalculator.Calculate(parameters, rules);
        return new DesignValidationResult(true, [], layout);
    }

    /// <summary>
    /// Validates explicit hole center clearances for a single leg (used by boundary tests and external callers).
    /// </summary>
    public static IReadOnlyList<DesignViolation> ValidateHolePlacement(
        BracketParameters parameters,
        string legName,
        double legLengthMm,
        IReadOnlyList<double> centerDistancesFromOuterCornerMm,
        DfmRules? rules = null)
    {
        rules ??= DfmRules.Assignment;
        var violations = new List<DesignViolation>();
        var minBend = HoleLayoutCalculator.ComputeMinBendClearanceMm(parameters, rules);
        var minEdge = HoleLayoutCalculator.ComputeMinEdgeClearanceMm(parameters, rules);

        foreach (var center in centerDistancesFromOuterCornerMm)
        {
            var edgeClearance = legLengthMm - center;
            if (edgeClearance < minEdge - ToleranceMm)
            {
                violations.Add(new DesignViolation(
                    "DFM-03",
                    legName,
                    $"{legName} hole at {center:0.###} mm violates minimum outer-edge clearance.",
                    $"{edgeClearance:0.###} mm",
                    $">= {rules.EdgeClearanceFactor:0.###} * D ({minEdge:0.###} mm)",
                    $"Move hole center further from the outer edge or increase {legName} length."));
            }
        }

        if (centerDistancesFromOuterCornerMm.Count > 0)
        {
            var firstCenter = centerDistancesFromOuterCornerMm.Min();
            if (firstCenter < minBend - ToleranceMm)
            {
                violations.Add(new DesignViolation(
                    "DFM-04",
                    legName,
                    $"{legName} first hole at {firstCenter:0.###} mm violates minimum bend-corner clearance.",
                    $"{firstCenter:0.###} mm",
                    $">= R + T + {rules.BendClearanceFactor:0.###} * D ({minBend:0.###} mm)",
                    $"Move first hole center at least {minBend:0.###} mm from the outer bend corner."));
            }
        }

        return violations;
    }

    public static HoleLayout ValidateOrThrow(BracketParameters parameters, DfmRules? rules = null)
    {
        var result = Validate(parameters, rules);
        if (!result.IsValid || result.HoleLayout is null)
        {
            throw new DesignRuleException(result.Violations);
        }

        return result.HoleLayout;
    }

    private static void ValidateLegFit(
        string paramName,
        string legLabel,
        double legLengthMm,
        double holeDiameterMm,
        int holesPerLeg,
        double minBendClearanceMm,
        double minEdgeClearanceMm,
        DfmRules rules,
        List<DesignViolation> violations)
    {
        var minSingleHoleLength = minBendClearanceMm + minEdgeClearanceMm;
        var usableSpan = HoleLayoutCalculator.ComputeUsableSpanMm(legLengthMm, minBendClearanceMm, minEdgeClearanceMm);

        if (usableSpan < -ToleranceMm)
        {
            // The leg is too short for even one hole: meeting either clearance breaks the other, so report both.
            var guidance = $"Increase {paramName} to at least {minSingleHoleLength:0.###} mm (R + T + {rules.BendClearanceFactor + rules.EdgeClearanceFactor:0.###} * D), or reduce R, T, or D.";
            var edgeDistance = legLengthMm - minBendClearanceMm;
            violations.Add(new DesignViolation(
                "DFM-03",
                paramName,
                $"{legLabel} length {legLengthMm:0.###} mm violates edge clearance: a hole at the minimum bend clearance ({minBendClearanceMm:0.###} mm) leaves {edgeDistance:0.###} mm to the outer edge.",
                $"{edgeDistance:0.###} mm",
                $">= {rules.EdgeClearanceFactor:0.###} * D ({minEdgeClearanceMm:0.###} mm)",
                guidance));

            var bendDistance = legLengthMm - minEdgeClearanceMm;
            violations.Add(new DesignViolation(
                "DFM-04",
                paramName,
                $"{legLabel} length {legLengthMm:0.###} mm violates bend clearance: a hole at the minimum edge clearance ({minEdgeClearanceMm:0.###} mm) is {bendDistance:0.###} mm from the outer bend corner.",
                $"{bendDistance:0.###} mm",
                $">= R + T + {rules.BendClearanceFactor:0.###} * D ({minBendClearanceMm:0.###} mm)",
                guidance));
            return;
        }

        if (holesPerLeg >= 2)
        {
            var clampedSpan = Math.Max(0.0, usableSpan);
            var minSpacing = rules.MinHoleSpacingFactor * holeDiameterMm;
            var spacingRule = rules.MinHoleSpacingFactor == 1.0 ? "D" : $"{rules.MinHoleSpacingFactor:0.###} * D";
            var actualSpacing = clampedSpan / (holesPerLeg - 1);
            if (actualSpacing < minSpacing - ToleranceMm)
            {
                var requiredLength = minSingleHoleLength + ((holesPerLeg - 1) * minSpacing);
                violations.Add(new DesignViolation(
                    "DFM-05",
                    paramName,
                    $"{legLabel} has insufficient hole spacing to fit {holesPerLeg} holes of diameter {holeDiameterMm:0.###} mm without overlap.",
                    $"spacing {actualSpacing:0.###} mm (usable span: {clampedSpan:0.###} mm)",
                    $"spacing >= {spacingRule} ({minSpacing:0.###} mm) -> L >= {requiredLength:0.###} mm",
                    $"Reduce holesPerLeg, reduce holeDiameterMm, or increase {paramName} to at least {requiredLength:0.###} mm."));
            }
        }
    }

    private static void CheckPositiveFinite(double value, string parameterName, List<DesignViolation> violations)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            violations.Add(new DesignViolation(
                "DFM-00",
                parameterName,
                $"Parameter '{parameterName}' must be a finite number greater than 0.",
                value.ToString("G"),
                "> 0 and finite",
                $"Provide a positive finite value for '{parameterName}' in millimetres."));
        }
    }
}
