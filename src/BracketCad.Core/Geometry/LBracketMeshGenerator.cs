using BracketCad.Core.Models;

namespace BracketCad.Core.Geometry;

/// <summary>
/// Pure-C# parametric L-bracket 3D mesh generator (zero external CAD binaries required).
///
/// Builds one closed outer skin (no internal walls) from three regions that share exact boundary vertices:
///   1. Bend zone: quarter-annulus (inner radius R, outer radius R+T) extruded along Y by W.
///   2. Leg 1 (vertical, X in [0, T], Z in [R+T, L1]): plain strips + hole cells with N cylindrical through-holes.
///   3. Leg 2 (horizontal, Z in [0, T], X in [R+T, L2]): plain strips + hole cells with N cylindrical through-holes.
///
/// Outputs both ASCII STL and OBJ in millimetres with outward normals.
/// </summary>
public sealed class LBracketMeshGenerator : IModelGenerator
{
    private readonly int _bendSegments;
    private readonly int _holeSegments;

    public LBracketMeshGenerator(int bendSegments = 24, int holeSegments = 32)
    {
        if (bendSegments < 4) throw new ArgumentOutOfRangeException(nameof(bendSegments));
        if (holeSegments < 8 || holeSegments % 4 != 0)
            throw new ArgumentOutOfRangeException(nameof(holeSegments), "Must be >= 8 and divisible by 4.");

        _bendSegments = bendSegments;
        _holeSegments = holeSegments;
    }

    public TriangleMesh BuildMesh(BracketParameters parameters, HoleLayout holeLayout)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(holeLayout);

        var mesh = new TriangleMesh();
        var outerR = parameters.BendRadiusMm + parameters.ThicknessMm;

        // 1. Curved bend zone (quarter-annulus in X-Z plane centered at (R+T, R+T), extruded along Y in [0, W]).
        AddBendZone(mesh, parameters.WidthMm, parameters.BendRadiusMm, parameters.ThicknessMm);

        // 2. Vertical leg (Leg 1): extends along +Z from outerR to L1, thickness T along X in [0, T].
        AddLegWithHoles(
            mesh,
            legStart: outerR,
            legEnd: parameters.Leg1LengthMm,
            width: parameters.WidthMm,
            thickness: parameters.ThicknessMm,
            holeCenters: holeLayout.Leg1Holes.Select(h => h.DistanceFromOuterCornerMm).ToList(),
            holeDiameter: parameters.HoleDiameterMm,
            isVerticalLeg: true);

        // 3. Horizontal leg (Leg 2): extends along +X from outerR to L2, thickness T along Z in [0, T].
        AddLegWithHoles(
            mesh,
            legStart: outerR,
            legEnd: parameters.Leg2LengthMm,
            width: parameters.WidthMm,
            thickness: parameters.ThicknessMm,
            holeCenters: holeLayout.Leg2Holes.Select(h => h.DistanceFromOuterCornerMm).ToList(),
            holeDiameter: parameters.HoleDiameterMm,
            isVerticalLeg: false);

        return mesh;
    }

    public ModelGenerationResult Generate(
        BracketParameters parameters,
        HoleLayout holeLayout,
        string outputDirectory,
        BracketPolicyOptions? options = null)
    {
        options ??= new BracketPolicyOptions();
        Directory.CreateDirectory(outputDirectory);

        var mesh = BuildMesh(parameters, holeLayout);
        var stlPath = Path.Combine(outputDirectory, "bracket.stl");
        var objPath = Path.Combine(outputDirectory, "bracket.obj");

        mesh.WriteStl(stlPath);
        mesh.WriteObj(objPath);

        var mass = MassCalculator.Calculate(parameters, options.MaterialDensityGPerCm3);
        var bbox = mesh.ComputeBoundingBox();

        return new ModelGenerationResult(
            StlPath: stlPath,
            ObjPath: objPath,
            BoundingBox: bbox,
            TriangleCount: mesh.Triangles.Count,
            HoleCount: holeLayout.AllHoles.Count,
            InnerBendRadiusMm: parameters.BendRadiusMm,
            OuterBendRadiusMm: parameters.BendRadiusMm + parameters.ThicknessMm,
            MeshVolumeMm3: Math.Abs(mesh.ComputeSignedVolumeMm3()),
            Manifold: mesh.AnalyzeManifold(),
            Mass: mass);
    }

    private void AddBendZone(TriangleMesh mesh, double width, double innerR, double thickness)
    {
        var outerR = innerR + thickness;

        // Profile points swept from the Leg 1 tangent (angle PI) to the Leg 2 tangent (angle 3*PI/2).
        // The end points are written exactly so they coincide with the leg vertices.
        Vec3 Inner(int i, double y) =>
            i == 0 ? new Vec3(thickness, y, outerR)
            : i == _bendSegments ? new Vec3(outerR, y, thickness)
            : OnArc(innerR, i, y);

        Vec3 Outer(int i, double y) =>
            i == 0 ? new Vec3(0, y, outerR)
            : i == _bendSegments ? new Vec3(outerR, y, 0)
            : OnArc(outerR, i, y);

        Vec3 OnArc(double radius, int i, double y)
        {
            var angle = Math.PI + ((Math.PI / 2.0) * i / _bendSegments);
            return new Vec3(outerR + (radius * Math.Cos(angle)), y, outerR + (radius * Math.Sin(angle)));
        }

        for (var i = 0; i < _bendSegments; i++)
        {
            var midAngle = Math.PI + ((Math.PI / 2.0) * (i + 0.5) / _bendSegments);
            var radialOut = new Vec3(Math.Cos(midAngle), 0, Math.Sin(midAngle));

            // Side faces at Y = 0 and Y = W
            AddOrientedQuad(mesh, Outer(i, 0), Outer(i + 1, 0), Inner(i + 1, 0), Inner(i, 0), new Vec3(0, -1, 0));
            AddOrientedQuad(mesh, Outer(i, width), Outer(i + 1, width), Inner(i + 1, width), Inner(i, width), new Vec3(0, 1, 0));
            // Outer curved surface (outward) and inner curved surface (toward bend center)
            AddOrientedQuad(mesh, Outer(i, 0), Outer(i, width), Outer(i + 1, width), Outer(i + 1, 0), radialOut);
            AddOrientedQuad(mesh, Inner(i, 0), Inner(i, width), Inner(i + 1, width), Inner(i + 1, 0), Negate(radialOut));
        }
    }

    private void AddLegWithHoles(
        TriangleMesh mesh,
        double legStart,
        double legEnd,
        double width,
        double thickness,
        IReadOnlyList<double> holeCenters,
        double holeDiameter,
        bool isVerticalLeg)
    {
        const double coincident = 1e-9;
        var holeRadius = holeDiameter / 2.0;
        var sorted = holeCenters.OrderBy(c => c).ToList();

        // Half-length of the rectangular cell around each hole, limited so neighbouring cells never overlap.
        var cellHalf = holeRadius + 2.0;
        for (var i = 0; i < sorted.Count; i++)
        {
            var maxLeft = i == 0 ? sorted[i] - legStart : (sorted[i] - sorted[i - 1]) / 2.0;
            var maxRight = i == sorted.Count - 1 ? legEnd - sorted[i] : (sorted[i + 1] - sorted[i]) / 2.0;
            cellHalf = Math.Min(cellHalf, Math.Min(maxLeft, maxRight));
        }

        // Local leg axes: u along the leg, v across the width, w through the thickness.
        Vec3 Map(double u, double v, double w) => isVerticalLeg ? new Vec3(w, v, u) : new Vec3(u, v, w);

        var cursor = legStart;
        foreach (var center in sorted)
        {
            // Snap to the previous boundary when cells touch, so both sides use identical vertices.
            var cellStart = center - cellHalf;
            if (cellStart > cursor + coincident)
            {
                AddStrip(mesh, Map, cursor, cellStart, width, thickness);
                cursor = cellStart;
            }

            var cellEnd = center + cellHalf;
            if (legEnd - cellEnd <= coincident)
            {
                cellEnd = legEnd;
            }

            AddHoleCell(mesh, Map, cursor, cellEnd, center, width, holeRadius, thickness);
            cursor = cellEnd;
        }

        if (cursor < legEnd)
        {
            AddStrip(mesh, Map, cursor, legEnd, width, thickness);
        }

        // Only the free end of the leg gets a cap; the other end continues into the bend.
        AddOrientedQuad(
            mesh,
            Map(legEnd, 0, 0),
            Map(legEnd, width, 0),
            Map(legEnd, width, thickness),
            Map(legEnd, 0, thickness),
            Map(1, 0, 0));
    }

    /// <summary>Adds the two plate faces and two width sides of a plain leg section (no internal end walls).</summary>
    private static void AddStrip(
        TriangleMesh mesh,
        Func<double, double, double, Vec3> map,
        double u0,
        double u1,
        double width,
        double thickness)
    {
        AddOrientedQuad(mesh, map(u0, 0, 0), map(u1, 0, 0), map(u1, width, 0), map(u0, width, 0), map(0, 0, -1));
        AddOrientedQuad(mesh, map(u0, 0, thickness), map(u1, 0, thickness), map(u1, width, thickness), map(u0, width, thickness), map(0, 0, 1));
        AddWidthSides(mesh, map, u0, u1, width, thickness);
    }

    private static void AddWidthSides(
        TriangleMesh mesh,
        Func<double, double, double, Vec3> map,
        double u0,
        double u1,
        double width,
        double thickness)
    {
        AddOrientedQuad(mesh, map(u0, 0, 0), map(u1, 0, 0), map(u1, 0, thickness), map(u0, 0, thickness), map(0, -1, 0));
        AddOrientedQuad(mesh, map(u0, width, 0), map(u1, width, 0), map(u1, width, thickness), map(u0, width, thickness), map(0, 1, 0));
    }

    /// <summary>
    /// Adds a rectangular leg section with one cylindrical through-hole.
    /// Each quarter of the hole rim is fanned to its nearest rectangle corner, so the rectangle border has
    /// no extra vertices and joins the neighbouring sections edge to edge.
    /// </summary>
    private void AddHoleCell(
        TriangleMesh mesh,
        Func<double, double, double, Vec3> map,
        double u0,
        double u1,
        double centerU,
        double width,
        double radius,
        double thickness)
    {
        var centerV = width / 2.0;
        var perQuarter = _holeSegments / 4;

        Vec3 Rim(int i, double w)
        {
            var angle = 2.0 * Math.PI * (i % _holeSegments) / _holeSegments;
            return map(centerU + (radius * Math.Cos(angle)), centerV + (radius * Math.Sin(angle)), w);
        }

        // Corner q is the rectangle corner in the quarter between q*90 and (q+1)*90 degrees.
        Vec3 Corner(int q, double w) => (q % 4) switch
        {
            0 => map(u1, width, w),
            1 => map(u0, width, w),
            2 => map(u0, 0, w),
            _ => map(u1, 0, w)
        };

        foreach (var (w, normal) in new[] { (0.0, map(0, 0, -1)), (thickness, map(0, 0, 1)) })
        {
            for (var q = 0; q < 4; q++)
            {
                for (var i = q * perQuarter; i < (q + 1) * perQuarter; i++)
                {
                    AddOrientedTriangle(mesh, Corner(q, w), Rim(i, w), Rim(i + 1, w), normal);
                }

                // Triangle between two neighbouring corners and the rim point facing that side.
                AddOrientedTriangle(mesh, Corner(q, w), Corner(q + 1, w), Rim((q + 1) * perQuarter, w), normal);
            }
        }

        // Cylindrical hole wall, facing the hole axis.
        for (var i = 0; i < _holeSegments; i++)
        {
            var midAngle = 2.0 * Math.PI * (i + 0.5) / _holeSegments;
            var towardAxis = map(-Math.Cos(midAngle), -Math.Sin(midAngle), 0);
            AddOrientedQuad(mesh, Rim(i, 0), Rim(i + 1, 0), Rim(i + 1, thickness), Rim(i, thickness), towardAxis);
        }

        AddWidthSides(mesh, map, u0, u1, width, thickness);
    }

    private static Vec3 Negate(Vec3 v) => new(-v.X, -v.Y, -v.Z);

    private static void AddOrientedTriangle(TriangleMesh mesh, Vec3 a, Vec3 b, Vec3 c, Vec3 expectedNormal)
    {
        if (Vec3.Dot(Vec3.Cross(b - a, c - a), expectedNormal) >= 0)
            mesh.AddTriangle(a, b, c);
        else
            mesh.AddTriangle(a, c, b);
    }

    private static void AddOrientedQuad(TriangleMesh mesh, Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 expectedNormal)
    {
        if (Vec3.Dot(Vec3.Cross(b - a, c - a), expectedNormal) >= 0)
            mesh.AddQuad(a, b, c, d);
        else
            mesh.AddQuad(a, d, c, b);
    }
}
