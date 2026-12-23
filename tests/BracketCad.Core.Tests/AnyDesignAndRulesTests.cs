using BracketCad.Core.Drawing;
using BracketCad.Core.Geometry;
using BracketCad.Core.Models;
using BracketCad.Core.Validation;
using IxMilia.Dxf;
using IxMilia.Dxf.Entities;

namespace BracketCad.Core.Tests;

/// <summary>Proves the engine is not tied to the assignment's three cases, and that DFM limits are adjustable.</summary>
public sealed class AnyDesignAndRulesTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"bracketcad-any-{Guid.NewGuid():N}");

    private static readonly BracketParameters Case1 = new()
    {
        Leg1LengthMm = 100,
        Leg2LengthMm = 80,
        WidthMm = 40,
        ThicknessMm = 3,
        BendRadiusMm = 3,
        HoleDiameterMm = 8,
        HolesPerLeg = 2
    };

    [Fact]
    public void RandomDesigns_AreEitherBuiltCorrectlyOrBlocked()
    {
        var random = new Random(12345);
        double Pick(double min, double max) => Math.Round(min + (random.NextDouble() * (max - min)), 2);
        int built = 0, blocked = 0;

        for (var i = 0; i < 1000; i++)
        {
            var p = new BracketParameters
            {
                Leg1LengthMm = Pick(40, 600),
                Leg2LengthMm = Pick(40, 600),
                WidthMm = Pick(15, 250),
                ThicknessMm = Pick(1, 15),
                BendRadiusMm = Pick(0.5, 30),
                HoleDiameterMm = Pick(3, 40),
                HolesPerLeg = random.Next(1, 9)
            };

            // The assignment's rules, written out again independently of the validator.
            var first = p.BendRadiusMm + p.ThicknessMm + (1.5 * p.HoleDiameterMm);
            bool Fits(double leg)
            {
                var span = leg - (1.5 * p.HoleDiameterMm) - first;
                return span >= 0 && (p.HolesPerLeg == 1 || span / (p.HolesPerLeg - 1) >= p.HoleDiameterMm);
            }

            var allowed = p.ThicknessMm >= 2 && p.HoleDiameterMm <= p.WidthMm / 2 && Fits(p.Leg1LengthMm) && Fits(p.Leg2LengthMm);
            var result = DesignValidator.Validate(p);
            Assert.True(allowed == result.IsValid, $"Design {i} expected valid={allowed}: {p}");

            if (!result.IsValid)
            {
                Assert.NotEmpty(result.Violations);
                blocked++;
                continue;
            }

            var mesh = new LBracketMeshGenerator().BuildMesh(p, result.HoleLayout!);
            var box = mesh.ComputeBoundingBox();
            Assert.Equal(p.Leg2LengthMm, box.SizeX, 6);
            Assert.Equal(p.WidthMm, box.SizeY, 6);
            Assert.Equal(p.Leg1LengthMm, box.SizeZ, 6);
            Assert.True(mesh.AnalyzeManifold().IsWatertightManifold, $"Design {i} is not watertight: {p}");

            var mass = MassCalculator.Calculate(p);
            Assert.InRange(mesh.ComputeSignedVolumeMm3(), mass.NetVolumeMm3 * 0.99, mass.NetVolumeMm3 * 1.01);

            if (built++ % 20 == 0)
            {
                var drawing = new DrawingGenerator().Generate(p, result.HoleLayout!, mass, _tempDir);
                var circles = DxfFile.Load(drawing.DxfPath).Entities.Count(e => e.GetType() == typeof(DxfCircle));
                Assert.Equal(2 * p.HolesPerLeg, circles);
            }
        }

        Assert.True(built > 100 && blocked > 100, $"built={built}, blocked={blocked}");
    }

    [Fact]
    public void Materials_ApplyTheirOwnBendRadiusLimit()
    {
        var aluminum = Material.Find("aluminum-6061")!.Rules;

        Assert.True(DesignValidator.Validate(Case1, Material.MildSteel.Rules).IsValid);
        Assert.True(DesignValidator.Validate(Case1, Material.Find("stainless-304")!.Rules).IsValid);
        Assert.Equal("DFM-06", Assert.Single(DesignValidator.Validate(Case1, aluminum).Violations).RuleId);
        Assert.True(DesignValidator.Validate(Case1 with { BendRadiusMm = 9 }, aluminum).IsValid);
    }

    [Fact]
    public void StricterLimits_MoveTheHolesAndCanBlockTheDesign()
    {
        var layout = DesignValidator.ValidateOrThrow(Case1, new DfmRules { EdgeClearanceFactor = 2, BendClearanceFactor = 2.5 });
        Assert.Equal(26, layout.Leg1Holes[0].DistanceFromOuterCornerMm, 6); // 3 + 3 + 2.5 * 8
        Assert.Equal(84, layout.Leg1Holes[1].DistanceFromOuterCornerMm, 6); // 100 - 2 * 8

        string[] Blocked(DfmRules rules) => DesignValidator.Validate(Case1, rules).Violations.Select(v => v.RuleId).Distinct().ToArray();
        Assert.Equal(["DFM-01"], Blocked(new DfmRules { MinThicknessMm = 4 }));
        Assert.Equal(["DFM-02"], Blocked(new DfmRules { MaxHoleToWidthRatio = 0.1 }));
        Assert.Equal(["DFM-05"], Blocked(new DfmRules { MinHoleSpacingFactor = 9 }));
    }

    [Fact]
    public void LimitsWeakerThanTheAssignment_AreRejected()
    {
        DfmRules[] weaker =
        [
            new() { MinThicknessMm = 1.9 },
            new() { MaxHoleToWidthRatio = 0.6 },
            new() { EdgeClearanceFactor = 1.4 },
            new() { BendClearanceFactor = 1 },
            new() { MinHoleSpacingFactor = 0.5 },
            new() { MinBendRadiusFactor = double.NaN }
        ];

        Assert.All(weaker, rules => Assert.Single(rules.FindErrors()));
        Assert.All(weaker, rules => Assert.Throws<ArgumentException>(() => DesignValidator.Validate(Case1, rules)));
        Assert.All(Material.All, m => Assert.Empty(m.Rules.FindErrors()));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
