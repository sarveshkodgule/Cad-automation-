using BracketCad.Core.Intent;
using BracketCad.Core.Models;

namespace BracketCad.Core.Tests;

public sealed class PythonIntentParserClientTests
{
    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "BracketCad.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        throw new FileNotFoundException($"Could not locate BracketCad.sln above {AppContext.BaseDirectory}.");
    }

    [Fact]
    public async Task ParseAsync_SourceExampleWithExplicitWidth_ReturnsValidatedParametersAndAssumption()
    {
        var client = PythonIntentParserClient.CreateDefault(FindRepositoryRoot());
        const string request =
            "Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, " +
            "with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg.";

        var result = await client.ParseAsync(request, new BracketPolicyOptions { DefaultWidthMm = 60.0 });

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        Assert.NotNull(result.Parameters);
        Assert.Equal(200.0, result.Parameters.Leg1LengthMm);
        Assert.Equal(120.0, result.Parameters.Leg2LengthMm);
        Assert.Equal(60.0, result.Parameters.WidthMm);
        Assert.Equal(5.0, result.Parameters.ThicknessMm);
        Assert.Equal(4.0, result.Parameters.BendRadiusMm);
        Assert.Equal(10.0, result.Parameters.HoleDiameterMm);
        Assert.Equal(3, result.Parameters.HolesPerLeg);
        Assert.Contains(result.Assumptions, a => a.Contains("widthMm", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ParseAsync_MissingWidthWithoutPolicy_ReturnsFailure()
    {
        var client = PythonIntentParserClient.CreateDefault(FindRepositoryRoot());
        const string request =
            "Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, " +
            "with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg.";

        var result = await client.ParseAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Parameters);
        Assert.Contains(result.Errors, e => e.Contains("widthMm", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ParseAsync_MissingPythonExecutable_ReturnsActionableError()
    {
        var client = new PythonIntentParserClient("nonexistent-python-executable-xyz", FindRepositoryRoot());

        var result = await client.ParseAsync("L-bracket 100mm by 80mm");

        Assert.False(result.IsSuccess);
        Assert.Null(result.Parameters);
        Assert.Contains(result.Errors, e => e.Contains("not found", StringComparison.OrdinalIgnoreCase));
    }
}
