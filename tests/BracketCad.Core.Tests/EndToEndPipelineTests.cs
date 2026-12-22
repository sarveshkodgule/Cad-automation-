using BracketCad.Core.Drawing;
using BracketCad.Core.Geometry;
using BracketCad.Core.Intent;
using BracketCad.Core.Models;
using BracketCad.Core.Serialization;
using BracketCad.Core.Validation;
using IxMilia.Dxf;

namespace BracketCad.Core.Tests;

public sealed class EndToEndPipelineTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"bracketcad-e2e-{Guid.NewGuid():N}");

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
    public async Task NaturalLanguage_EndToEnd_GeneratesStlObjAndFourLayerDxf()
    {
        var repoRoot = FindRepositoryRoot();
        var parser = PythonIntentParserClient.CreateDefault(repoRoot);
        const string request =
            "Design a heavy-duty L-bracket 200mm by 120mm, 5mm thick, " +
            "with an inner bend radius of 4mm and 3 mounting holes of 10mm diameter on each leg.";

        var parsed = await parser.ParseAsync(request, new BracketPolicyOptions { DefaultWidthMm = 60.0 });
        Assert.True(parsed.IsSuccess, string.Join("; ", parsed.Errors));
        Assert.NotNull(parsed.Parameters);

        var holeLayout = DesignValidator.ValidateOrThrow(parsed.Parameters);
        Assert.Equal(6, holeLayout.AllHoles.Count);

        var outDir = Path.Combine(_tempDir, "nl");
        var model = new LBracketMeshGenerator().Generate(parsed.Parameters, holeLayout, outDir);
        var drawing = new DrawingGenerator().Generate(parsed.Parameters, holeLayout, model.Mass, outDir);

        Assert.True(File.Exists(model.StlPath));
        Assert.True(File.Exists(model.ObjPath));
        Assert.True(File.Exists(drawing.DxfPath));
        Assert.Equal(120.0, model.BoundingBox.SizeX, 3);
        Assert.Equal(60.0, model.BoundingBox.SizeY, 3);
        Assert.Equal(200.0, model.BoundingBox.SizeZ, 3);

        var reopenedDxf = DxfFile.Load(drawing.DxfPath);
        foreach (var layer in DrawingGenerator.RequiredLayers)
        {
            Assert.Contains(reopenedDxf.Layers, l => l.Name == layer);
        }
    }

    [Fact]
    public void StructuredJson_Case1AndCase2_ProduceCompleteValidArtifacts()
    {
        var repoRoot = FindRepositoryRoot();
        foreach (var fixture in new[] { "case1_compact.json", "case2_heavy_duty.json" })
        {
            var loaded = BracketParameterJsonLoader.LoadFromFile(Path.Combine(repoRoot, "testdata", fixture));
            var holeLayout = DesignValidator.ValidateOrThrow(loaded.Parameters);
            var outDir = Path.Combine(_tempDir, Path.GetFileNameWithoutExtension(fixture));

            var model = new LBracketMeshGenerator().Generate(loaded.Parameters, holeLayout, outDir);
            var drawing = new DrawingGenerator().Generate(loaded.Parameters, holeLayout, model.Mass, outDir);

            Assert.True(new FileInfo(model.StlPath).Length > 0);
            Assert.True(new FileInfo(model.ObjPath).Length > 0);
            Assert.True(new FileInfo(drawing.DxfPath).Length > 0);
            Assert.True(model.Mass.MassGrams > 0);
        }
    }

    [Fact]
    public void InvalidCase3_NeverProducesCadArtifacts()
    {
        var repoRoot = FindRepositoryRoot();
        var loaded = BracketParameterJsonLoader.LoadFromFile(Path.Combine(repoRoot, "testdata", "case3_invalid.json"));
        var validation = DesignValidator.Validate(loaded.Parameters);

        Assert.False(validation.IsValid);
        Assert.Null(validation.HoleLayout);
        Assert.True(validation.Violations.Count >= 4);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
