using BracketCad.Core.Geometry;
using BracketCad.Core.Serialization;
using BracketCad.Core.Validation;

namespace BracketCad.Core.Tests;

public sealed class ModelGeneratorAndMassTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"bracketcad-a23-{Guid.NewGuid():N}");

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
    public void G01_To_G06_Case1Compact_ExportsValidStlAndObjWithCorrectDimensionsHolesAndBend()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case1_compact.json"));
        var layout = DesignValidator.ValidateOrThrow(loaded.Parameters);
        var outDir = Path.Combine(_tempDir, "case1");

        var generator = new LBracketMeshGenerator();
        var result = generator.Generate(loaded.Parameters, layout, outDir);

        // G01 & G02: non-empty STL and OBJ
        Assert.True(File.Exists(result.StlPath));
        Assert.True(new FileInfo(result.StlPath).Length > 0);
        Assert.True(File.Exists(result.ObjPath));
        Assert.True(new FileInfo(result.ObjPath).Length > 0);

        // G03: dimensions match L2 (X), W (Y), L1 (Z) within tight tolerance
        Assert.Equal(80.0, result.BoundingBox.SizeX, 3);
        Assert.Equal(40.0, result.BoundingBox.SizeY, 3);
        Assert.Equal(100.0, result.BoundingBox.SizeZ, 3);

        // G04: 2N through-holes
        Assert.Equal(4, result.HoleCount);

        // G05: bend inner/outer radii represented
        Assert.Equal(3.0, result.InnerBendRadiusMm, 6);
        Assert.Equal(6.0, result.OuterBendRadiusMm, 6);

        // G06: STL reloads cleanly with matching triangle count & bounding box
        var reloaded = TriangleMesh.ReadAsciiStl(result.StlPath);
        Assert.Equal(result.TriangleCount, reloaded.Triangles.Count);
        var reloadedBox = reloaded.ComputeBoundingBox();
        Assert.Equal(80.0, reloadedBox.SizeX, 2);
        Assert.Equal(40.0, reloadedBox.SizeY, 2);
        Assert.Equal(100.0, reloadedBox.SizeZ, 2);

        // Mesh volume closely matches exact analytical volume (curved bend/hole polygon approximation < 1%)
        var relDiff = Math.Abs(result.MeshVolumeMm3 - result.Mass.NetVolumeMm3) / result.Mass.NetVolumeMm3;
        Assert.True(relDiff < 0.01, $"Case1 mesh={result.MeshVolumeMm3:0.###} analytical={result.Mass.NetVolumeMm3:0.###} diff={relDiff:P3}");
    }

    [Fact]
    public void G03_To_G08_Case2HeavyDuty_ExportsModelAndReproducibleMass()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case2_heavy_duty.json"));
        var layout = DesignValidator.ValidateOrThrow(loaded.Parameters);
        var outDir = Path.Combine(_tempDir, "case2");

        var generator = new LBracketMeshGenerator();
        var result = generator.Generate(loaded.Parameters, layout, outDir);

        Assert.Equal(250.0, result.BoundingBox.SizeX, 3);
        Assert.Equal(100.0, result.BoundingBox.SizeY, 3);
        Assert.Equal(400.0, result.BoundingBox.SizeZ, 3);
        Assert.Equal(8, result.HoleCount);

        var mass1 = MassCalculator.Calculate(loaded.Parameters);
        var mass2 = MassCalculator.Calculate(loaded.Parameters);
        Assert.True(mass1.MassGrams > 0);
        Assert.Equal(7.85, mass1.DensityGPerCm3, 6);
        Assert.Equal(mass1.MassGrams, mass2.MassGrams, 10);

        var relDiff = Math.Abs(result.MeshVolumeMm3 - mass1.NetVolumeMm3) / mass1.NetVolumeMm3;
        Assert.True(relDiff < 0.01, $"Expected mesh volume close to analytical volume, got diff={relDiff:P3}");
    }

    [Fact]
    public void G09_InvalidCase3_ThrowsBeforeAnyOutputFilesAreCreated()
    {
        var loaded = BracketParameterJsonLoader.LoadFromFile(FindTestDataPath("case3_invalid.json"));
        var outDir = Path.Combine(_tempDir, "case3");

        Assert.Throws<DesignRuleException>(() =>
        {
            var layout = DesignValidator.ValidateOrThrow(loaded.Parameters);
            new LBracketMeshGenerator().Generate(loaded.Parameters, layout, outDir);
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
