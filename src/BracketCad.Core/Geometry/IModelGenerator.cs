using BracketCad.Core.Models;

namespace BracketCad.Core.Geometry;

/// <summary>
/// Result metadata produced by an <see cref="IModelGenerator"/>.
/// </summary>
public sealed record ModelGenerationResult(
    string StlPath,
    string ObjPath,
    BoundingBox BoundingBox,
    int TriangleCount,
    int HoleCount,
    double InnerBendRadiusMm,
    double OuterBendRadiusMm,
    double MeshVolumeMm3,
    ManifoldReport Manifold,
    MassReport Mass);

/// <summary>
/// Provider-agnostic 3D model generator boundary (pure-C# mesh default, swappable with OpenSCAD/CAD kernels).
/// </summary>
public interface IModelGenerator
{
    ModelGenerationResult Generate(
        BracketParameters parameters,
        HoleLayout holeLayout,
        string outputDirectory,
        BracketPolicyOptions? options = null);
}
