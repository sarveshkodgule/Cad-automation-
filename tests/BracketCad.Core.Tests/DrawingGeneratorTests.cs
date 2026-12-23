using BracketCad.Core.Drawing;
using BracketCad.Core.Geometry;
using BracketCad.Core.Serialization;
using BracketCad.Core.Validation;
using IxMilia.Dxf;
using IxMilia.Dxf.Entities;

namespace BracketCad.Core.Tests;

public sealed class DrawingGeneratorTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"bracketcad-a24-{Guid.NewGuid():N}");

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
    public void D01_To_D12_Case1Compact_GeneratesValidFourLayerDxfAndReopensCleanly()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case1_compact.json"));
        var layout = DesignValidator.ValidateOrThrow(loaded.Parameters);
        var mass = MassCalculator.Calculate(loaded.Parameters);
        var outDir = Path.Combine(_tempDir, "case1");

        var result = new DrawingGenerator().Generate(loaded.Parameters, layout, mass, outDir);

        Assert.True(File.Exists(result.DxfPath));
        Assert.True(new FileInfo(result.DxfPath).Length > 0);

        // D12: reopen with IxMilia.Dxf
        var reopened = DxfFile.Load(result.DxfPath);
        Assert.Equal(DxfUnits.Millimeters, reopened.Header.DefaultDrawingUnits);

        // D01: exact four required layers exist
        var layerNames = reopened.Layers.Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var required in DrawingGenerator.RequiredLayers)
        {
            Assert.Contains(required, layerNames);
        }

        // D06, D07, D08, D09: entities placed on the correct layers
        var visibleEntities = reopened.Entities.Where(e => e.Layer == DrawingGenerator.LayerVisibleEdges).ToList();
        var centerEntities = reopened.Entities.Where(e => e.Layer == DrawingGenerator.LayerCenterlines).ToList();
        var dimTexts = reopened.Entities.OfType<DxfText>().Where(t => t.Layer == DrawingGenerator.LayerDimensions).Select(t => t.Value).ToList();
        var titleTexts = reopened.Entities.OfType<DxfText>().Where(t => t.Layer == DrawingGenerator.LayerTitleBlock).Select(t => t.Value).ToList();

        Assert.Contains(visibleEntities, e => e is DxfArc); // bend arcs
        Assert.Equal(4, visibleEntities.Count(e => e.GetType() == typeof(DxfCircle))); // 2N=4 holes (Side + Top views)
        Assert.NotEmpty(centerEntities);

        // D02, D03, D04, D05: views and dimension labels
        Assert.Contains(dimTexts, t => t.Contains("FRONT VIEW", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("SIDE VIEW", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("TOP VIEW", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("L1 = 100", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("L2 = 80", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("T = 3", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("R = 3", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("W = 40", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("D = 8", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("P1 = 70", StringComparison.Ordinal));
        Assert.Contains(dimTexts, t => t.Contains("P = 50", StringComparison.Ordinal));
        Assert.Contains("C1 = 18 mm", dimTexts); // first hole from the bend corner, Leg 1
        Assert.Contains("C = 18 mm", dimTexts);  // first hole from the bend corner, Leg 2

        // D10, D11: title block contains parameters and calculated mass
        Assert.Contains(titleTexts, t => t.Contains("L1=100", StringComparison.Ordinal));
        Assert.Contains(titleTexts, t => t.Contains("MASS:", StringComparison.Ordinal) && t.Contains("160.18 g", StringComparison.Ordinal));
        Assert.Contains(titleTexts, t => t.StartsWith("MILD STEEL (7.85 g/cm3)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(8.00, "STAINLESS STEEL 304 (8 g/cm3)")]
    [InlineData(2.70, "ALUMINUM 6061 (2.7 g/cm3)")]
    [InlineData(5.00, "CUSTOM MATERIAL (5 g/cm3)")]
    public void TitleBlock_NamesTheMaterialUsedForTheMass(double density, string expected)
    {
        var p = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case1_compact.json")).Parameters;
        var result = new DrawingGenerator().Generate(p, DesignValidator.ValidateOrThrow(p), MassCalculator.Calculate(p, density), _tempDir);

        var titleTexts = DxfFile.Load(result.DxfPath).Entities.OfType<DxfText>().Where(t => t.Layer == DrawingGenerator.LayerTitleBlock);
        Assert.Contains(titleTexts, t => t.Value.StartsWith(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void DynamicAnnotations_ScaleCleanlyFromCompactToHeavyDuty()
    {
        var case1 = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case1_compact.json")).Parameters;
        var case2 = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case2_heavy_duty.json")).Parameters;

        var generator = new DrawingGenerator();
        var r1 = generator.Generate(case1, DesignValidator.ValidateOrThrow(case1), MassCalculator.Calculate(case1), Path.Combine(_tempDir, "c1"));
        var r2 = generator.Generate(case2, DesignValidator.ValidateOrThrow(case2), MassCalculator.Calculate(case2), Path.Combine(_tempDir, "c2"));

        Assert.True(r2.AnnotationOffsetMm > r1.AnnotationOffsetMm);
        Assert.True(r2.SheetWidthMm > r1.SheetWidthMm);
        Assert.True(r2.SheetHeightMm > r1.SheetHeightMm);

        var reopened2 = DxfFile.Load(r2.DxfPath);
        Assert.Equal(8, reopened2.Entities.Count(c => c.GetType() == typeof(DxfCircle) && c.Layer == DrawingGenerator.LayerVisibleEdges));
    }

    [Fact]
    public void InvalidCase3_CreatesNoDxfArtifact()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case3_invalid.json"));
        var outDir = Path.Combine(_tempDir, "case3");

        Assert.Throws<DesignRuleException>(() =>
        {
            var layout = DesignValidator.ValidateOrThrow(loaded.Parameters);
            var mass = MassCalculator.Calculate(loaded.Parameters);
            new DrawingGenerator().Generate(loaded.Parameters, layout, mass, outDir);
        });

        Assert.False(Directory.Exists(outDir));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
