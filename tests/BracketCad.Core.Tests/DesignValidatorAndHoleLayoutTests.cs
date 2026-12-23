using BracketCad.Core.Geometry;
using BracketCad.Core.Models;
using BracketCad.Core.Serialization;
using BracketCad.Core.Validation;

namespace BracketCad.Core.Tests;

public sealed class DesignValidatorAndHoleLayoutTests
{
    private static string FindTestDataPath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "testdata", fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }

        throw new FileNotFoundException($"Could not locate testdata/{fileName} above {AppContext.BaseDirectory}.");
    }

    [Fact]
    public void C01_CompactFixture_IsValidWithExpectedHoleLayout()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case1_compact.json"));
        var result = DesignValidator.Validate(loaded.Parameters);

        Assert.True(result.IsValid);
        Assert.Empty(result.Violations);
        Assert.NotNull(result.HoleLayout);
        Assert.Equal(2, result.HoleLayout.Leg1Holes.Count);
        Assert.Equal(2, result.HoleLayout.Leg2Holes.Count);
        Assert.Equal(18.0, result.HoleLayout.MinBendClearanceMm, 6);
        Assert.Equal(12.0, result.HoleLayout.MinEdgeClearanceMm, 6);
        Assert.Equal(70.0, result.HoleLayout.Leg1SpacingMm!.Value, 6);
        Assert.Equal(50.0, result.HoleLayout.Leg2SpacingMm!.Value, 6);
        Assert.Equal(4, result.HoleLayout.AllHoles.Count);
    }

    [Fact]
    public void C02_HeavyDutyFixture_IsValidWithExpectedHoleLayout()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case2_heavy_duty.json"));
        var result = DesignValidator.Validate(loaded.Parameters);

        Assert.True(result.IsValid);
        Assert.Empty(result.Violations);
        Assert.NotNull(result.HoleLayout);
        Assert.Equal(4, result.HoleLayout.Leg1Holes.Count);
        Assert.Equal(4, result.HoleLayout.Leg2Holes.Count);
        Assert.Equal(42.0, result.HoleLayout.MinBendClearanceMm, 6);
        Assert.Equal(24.0, result.HoleLayout.MinEdgeClearanceMm, 6);
        Assert.Equal(334.0 / 3.0, result.HoleLayout.Leg1SpacingMm!.Value, 6);
        Assert.Equal(184.0 / 3.0, result.HoleLayout.Leg2SpacingMm!.Value, 6);
        Assert.Equal(8, result.HoleLayout.AllHoles.Count);
    }

    [Fact]
    public void C03_And_C16_InvalidFixture_ThrowsDesignRuleExceptionWithAllThreeCategories()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case3_invalid.json"));
        var ex = Assert.Throws<DesignRuleException>(() => DesignValidator.ValidateOrThrow(loaded.Parameters));

        Assert.Contains(ex.Violations, v => v.RuleId == "DFM-01" && v.Parameter == "thicknessMm");
        Assert.Contains(ex.Violations, v => v.RuleId == "DFM-02" && v.Parameter == "holeDiameterMm");
        Assert.Contains(ex.Violations, v => v.RuleId == "DFM-05" && v.Parameter == "leg1LengthMm");
        Assert.Contains(ex.Violations, v => v.RuleId == "DFM-05" && v.Parameter == "leg2LengthMm");
        Assert.True(ex.Violations.Count >= 4);
    }

    [Fact]
    public void C04_ThicknessAtExactBoundary_Passes()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 100,
            Leg2LengthMm = 80,
            WidthMm = 40,
            ThicknessMm = 2.0,
            BendRadiusMm = 2.0,
            HoleDiameterMm = 8,
            HolesPerLeg = 2
        };

        var result = DesignValidator.Validate(p);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void C05_ThicknessBelowBoundary_Fails()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 100,
            Leg2LengthMm = 80,
            WidthMm = 40,
            ThicknessMm = 1.999,
            BendRadiusMm = 2.0,
            HoleDiameterMm = 8,
            HolesPerLeg = 2
        };

        var result = DesignValidator.Validate(p);
        Assert.False(result.IsValid);
        Assert.Contains(result.Violations, v => v.RuleId == "DFM-01");
    }

    [Fact]
    public void C06_HoleDiameterAtExactHalfWidth_Passes()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 120,
            Leg2LengthMm = 100,
            WidthMm = 40,
            ThicknessMm = 4,
            BendRadiusMm = 4,
            HoleDiameterMm = 20,
            HolesPerLeg = 1
        };

        var result = DesignValidator.Validate(p);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void C07_HoleDiameterAboveHalfWidth_Fails()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 120,
            Leg2LengthMm = 100,
            WidthMm = 40,
            ThicknessMm = 4,
            BendRadiusMm = 4,
            HoleDiameterMm = 20.01,
            HolesPerLeg = 1
        };

        var result = DesignValidator.Validate(p);
        Assert.False(result.IsValid);
        Assert.Contains(result.Violations, v => v.RuleId == "DFM-02");
    }

    [Fact]
    public void C08_And_C09_EdgeClearanceBoundary()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 100,
            Leg2LengthMm = 80,
            WidthMm = 40,
            ThicknessMm = 3,
            BendRadiusMm = 3,
            HoleDiameterMm = 8,
            HolesPerLeg = 2
        };

        // Exact edge clearance: 100 - 12 = 88 mm -> passes
        var pass = DesignValidator.ValidateHolePlacement(p, "Leg1", 100, [18.0, 88.0]);
        Assert.Empty(pass);

        // Just below edge clearance: 100 - 88.01 = 11.99 < 12 -> fails DFM-03
        var fail = DesignValidator.ValidateHolePlacement(p, "Leg1", 100, [18.0, 88.01]);
        Assert.Contains(fail, v => v.RuleId == "DFM-03");
    }

    [Fact]
    public void C10_And_C11_BendClearanceBoundary()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 100,
            Leg2LengthMm = 80,
            WidthMm = 40,
            ThicknessMm = 3,
            BendRadiusMm = 3,
            HoleDiameterMm = 8,
            HolesPerLeg = 2
        };

        // Exact bend clearance: R + T + 1.5*D = 3 + 3 + 12 = 18 mm -> passes
        var pass = DesignValidator.ValidateHolePlacement(p, "Leg1", 100, [18.0, 88.0]);
        Assert.Empty(pass);

        // Just below bend clearance: 17.99 < 18 -> fails DFM-04
        var fail = DesignValidator.ValidateHolePlacement(p, "Leg1", 100, [17.99, 88.0]);
        Assert.Contains(fail, v => v.RuleId == "DFM-04");
    }

    [Fact]
    public void C09_And_C11_LegTooShortForOneHole_ReportsBothEdgeAndBendClearance()
    {
        // Needs R + T + 3*D = 30 mm; Leg2 is 29 mm, so 11 mm to the edge or 17 mm to the bend corner.
        var p = new BracketParameters
        {
            Leg1LengthMm = 100,
            Leg2LengthMm = 29,
            WidthMm = 40,
            ThicknessMm = 3,
            BendRadiusMm = 3,
            HoleDiameterMm = 8,
            HolesPerLeg = 1
        };

        var ex = Assert.Throws<DesignRuleException>(() => DesignValidator.ValidateOrThrow(p));

        Assert.Equal(["DFM-03", "DFM-04"], ex.Violations.Select(v => v.RuleId));
        Assert.All(ex.Violations, v => Assert.Equal("leg2LengthMm", v.Parameter));
        Assert.Equal(["11 mm", "17 mm"], ex.Violations.Select(v => v.ActualValue));
        Assert.True(DesignValidator.Validate(p with { Leg2LengthMm = 30 }).IsValid);
    }

    [Fact]
    public void C12_SingleHole_CenteredWithinAllowedSpan()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 100,
            Leg2LengthMm = 80,
            WidthMm = 40,
            ThicknessMm = 3,
            BendRadiusMm = 3,
            HoleDiameterMm = 8,
            HolesPerLeg = 1
        };

        var layout = HoleLayoutCalculator.Calculate(p);
        Assert.Single(layout.Leg1Holes);
        Assert.Single(layout.Leg2Holes);
        Assert.Equal(53.0, layout.Leg1Holes[0].DistanceFromOuterCornerMm, 6); // 18 + (70 / 2)
        Assert.Equal(43.0, layout.Leg2Holes[0].DistanceFromOuterCornerMm, 6); // 18 + (50 / 2)
        Assert.Equal(20.0, layout.Leg1Holes[0].YMm, 6);
        Assert.Equal(20.0, layout.Leg2Holes[0].YMm, 6);
    }

    [Fact]
    public void C13_ExcessiveHoleCount_ReportsFitViolation()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = 100,
            Leg2LengthMm = 80,
            WidthMm = 40,
            ThicknessMm = 3,
            BendRadiusMm = 3,
            HoleDiameterMm = 8,
            HolesPerLeg = 12 // Leg1 span 70mm / 11 = 6.36mm < 8mm
        };

        var result = DesignValidator.Validate(p);
        Assert.False(result.IsValid);
        Assert.Contains(result.Violations, v => v.RuleId == "DFM-05" && v.Parameter == "leg1LengthMm");
        Assert.Contains(result.Violations, v => v.RuleId == "DFM-05" && v.Parameter == "leg2LengthMm");
    }

    [Fact]
    public void C14_NonFiniteValues_RejectedDirectlyInValidator()
    {
        var p = new BracketParameters
        {
            Leg1LengthMm = double.NaN,
            Leg2LengthMm = double.PositiveInfinity,
            WidthMm = 40,
            ThicknessMm = 3,
            BendRadiusMm = 3,
            HoleDiameterMm = 8,
            HolesPerLeg = 0
        };

        var result = DesignValidator.Validate(p);
        Assert.False(result.IsValid);
        Assert.Contains(result.Violations, v => v.RuleId == "DFM-00" && v.Parameter == "leg1LengthMm");
        Assert.Contains(result.Violations, v => v.RuleId == "DFM-00" && v.Parameter == "leg2LengthMm");
        Assert.Contains(result.Violations, v => v.RuleId == "DFM-00" && v.Parameter == "holesPerLeg");
    }
}
