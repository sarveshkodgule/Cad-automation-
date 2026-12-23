using BracketCad.Core.Models;
using BracketCad.Core.Serialization;

namespace BracketCad.Core.Tests;

public sealed class BracketParameterJsonLoaderTests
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
    public void LoadFromFile_Case1Compact_DeserializesExactValues()
    {
        var result = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case1_compact.json"));

        Assert.Equal(100.0, result.Parameters.Leg1LengthMm);
        Assert.Equal(80.0, result.Parameters.Leg2LengthMm);
        Assert.Equal(40.0, result.Parameters.WidthMm);
        Assert.Equal(3.0, result.Parameters.ThicknessMm);
        Assert.Equal(3.0, result.Parameters.BendRadiusMm);
        Assert.Equal(8.0, result.Parameters.HoleDiameterMm);
        Assert.Equal(2, result.Parameters.HolesPerLeg);
        Assert.Empty(result.Assumptions);
    }

    [Fact]
    public void LoadFromFile_Case2HeavyDuty_DeserializesExactValues()
    {
        var result = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case2_heavy_duty.json"));

        Assert.Equal(400.0, result.Parameters.Leg1LengthMm);
        Assert.Equal(250.0, result.Parameters.Leg2LengthMm);
        Assert.Equal(100.0, result.Parameters.WidthMm);
        Assert.Equal(8.0, result.Parameters.ThicknessMm);
        Assert.Equal(10.0, result.Parameters.BendRadiusMm);
        Assert.Equal(16.0, result.Parameters.HoleDiameterMm);
        Assert.Equal(4, result.Parameters.HolesPerLeg);
        Assert.Empty(result.Assumptions);
    }

    [Fact]
    public void LoadFromJson_OmittedWidthInStrictMode_ThrowsWithActionableError()
    {
        const string json = """
        {
          "leg1LengthMm": 100,
          "leg2LengthMm": 80,
          "thicknessMm": 3,
          "bendRadiusMm": 3,
          "holeDiameterMm": 8,
          "holesPerLeg": 2
        }
        """;

        var ex = Assert.Throws<BracketInputException>(() => BracketParameterJsonLoader.LoadFromJson(json, BracketPolicyOptions.Strict));
        Assert.Contains(ex.Errors, e => e.Contains("widthMm", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadFromJson_OmittedWidthAndRadius_UseAssignmentDefaultsAndDiscloseBoth()
    {
        const string json = """
        {
          "leg1LengthMm": 200,
          "leg2LengthMm": 120,
          "thicknessMm": 5,
          "holeDiameterMm": 10,
          "holesPerLeg": 3
        }
        """;

        var result = BracketParameterJsonLoader.LoadFromJson(json);

        Assert.Equal(60.0, result.Parameters.WidthMm);
        Assert.Equal(5.0, result.Parameters.BendRadiusMm);
        Assert.Equal(2, result.Assumptions.Count);
    }

    [Fact]
    public void LoadFromJson_MissingLegLength_IsNeverDefaulted()
    {
        const string json = """{ "leg2LengthMm": 80, "thicknessMm": 3, "holeDiameterMm": 8, "holesPerLeg": 2 }""";

        var ex = Assert.Throws<BracketInputException>(() => BracketParameterJsonLoader.LoadFromJson(json));
        Assert.Contains(ex.Errors, e => e.Contains("leg1LengthMm", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadFromJson_OmittedWidthWithExplicitPolicyDefault_AppliesAndDisclosesAssumption()
    {
        const string json = """
        {
          "leg1LengthMm": 200,
          "leg2LengthMm": 120,
          "thicknessMm": 5,
          "bendRadiusMm": 4,
          "holeDiameterMm": 10,
          "holesPerLeg": 3
        }
        """;

        var options = new BracketPolicyOptions { DefaultWidthMm = 60.0 };
        var result = BracketParameterJsonLoader.LoadFromJson(json, options);

        Assert.Equal(60.0, result.Parameters.WidthMm);
        Assert.Single(result.Assumptions);
        Assert.Contains("widthMm", result.Assumptions[0], StringComparison.Ordinal);
        Assert.Contains("60", result.Assumptions[0], StringComparison.Ordinal);
    }

    [Fact]
    public void LoadFromJson_OmittedBendRadiusWithExplicitPolicyDefault_DefaultsToThicknessAndDiscloses()
    {
        const string json = """
        {
          "leg1LengthMm": 100,
          "leg2LengthMm": 80,
          "widthMm": 40,
          "thicknessMm": 4.5,
          "holeDiameterMm": 8,
          "holesPerLeg": 2
        }
        """;

        var options = new BracketPolicyOptions { AllowDefaultBendRadiusToThickness = true };
        var result = BracketParameterJsonLoader.LoadFromJson(json, options);

        Assert.Equal(4.5, result.Parameters.BendRadiusMm);
        Assert.Single(result.Assumptions);
        Assert.Contains("bendRadiusMm", result.Assumptions[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void LoadFromJson_NonPositiveDimensions_Rejected(double invalidValue)
    {
        var json = $$"""
        {
          "leg1LengthMm": {{invalidValue}},
          "leg2LengthMm": 80,
          "widthMm": 40,
          "thicknessMm": 3,
          "bendRadiusMm": 3,
          "holeDiameterMm": 8,
          "holesPerLeg": 2
        }
        """;

        var ex = Assert.Throws<BracketInputException>(() => BracketParameterJsonLoader.LoadFromJson(json));
        Assert.Contains(ex.Errors, e => e.Contains("leg1LengthMm", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadFromJson_NonFiniteValue_Rejected()
    {
        const string json = """
        {
          "leg1LengthMm": 1e309,
          "leg2LengthMm": 80,
          "widthMm": 40,
          "thicknessMm": 3,
          "bendRadiusMm": 3,
          "holeDiameterMm": 8,
          "holesPerLeg": 2
        }
        """;

        var ex = Assert.Throws<BracketInputException>(() => BracketParameterJsonLoader.LoadFromJson(json));
        Assert.Contains(ex.Errors, e => e.Contains("leg1LengthMm", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadFromJson_UnknownProperty_Rejected()
    {
        const string json = """
        {
          "leg1LengthMm": 100,
          "leg2LengthMm": 80,
          "widthMm": 40,
          "thicknessMm": 3,
          "bendRadiusMm": 3,
          "holeDiameterMm": 8,
          "holesPerLeg": 2,
          "unexpectedExtra": 123
        }
        """;

        var ex = Assert.Throws<BracketInputException>(() => BracketParameterJsonLoader.LoadFromJson(json));
        Assert.Contains(ex.Errors, e => e.Contains("unexpectedExtra", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadFromJson_MalformedJson_Rejected()
    {
        var ex = Assert.Throws<BracketInputException>(() => BracketParameterJsonLoader.LoadFromJson("{ not valid json"));
        Assert.Contains("Malformed JSON", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadFromJson_NonIntegerHoleCount_Rejected()
    {
        const string json = """
        {
          "leg1LengthMm": 100,
          "leg2LengthMm": 80,
          "widthMm": 40,
          "thicknessMm": 3,
          "bendRadiusMm": 3,
          "holeDiameterMm": 8,
          "holesPerLeg": 2.5
        }
        """;

        var ex = Assert.Throws<BracketInputException>(() => BracketParameterJsonLoader.LoadFromJson(json));
        Assert.Contains(ex.Errors, e => e.Contains("holesPerLeg", StringComparison.Ordinal));
    }
}
