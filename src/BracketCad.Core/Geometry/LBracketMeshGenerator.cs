using BracketCad.Core.Models;

namespace BracketCad.Core.Geometry;

/// <summary>
/// Pure-C# parametric L-bracket 3D mesh generator (zero external CAD binaries required).
///
/// Builds the bracket in three simple, readable parts:
///   1. Bend zone: true quarter-annulus (inner radius R, outer radius R+T) extruded along Y by W.
///   2. Leg 1 (vertical, X in [0, T], Z in [R+T, L1]): solid spacer strips + hole plates with N true cylindrical through-holes.
///   3. Leg 2 (horizontal, Z in [0, T], X in [R+T, L2]): solid spacer strips + hole plates with N true cylindrical through-holes.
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
        AddBendZone(mesh, parameters.WidthMm, parameters.BendRadiusMm, outerR);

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

    private void AddBendZone(TriangleMesh mesh, double width, double innerR, double outerR)
    {
        var cx = outerR;
        var cz = outerR;

        // Sweep from angle PI (tangent to vertical leg at x=0..T, z=outerR)
        // to angle 3*PI/2 (tangent to horizontal leg at x=outerR, z=0..T).
        for (var i = 0; i < _bendSegments; i++)
        {
            var a0 = Math.PI + ((Math.PI / 2.0) * i / _bendSegments);
            var a1 = Math.PI + ((Math.PI / 2.0) * (i + 1) / _bendSegments);

            var cos0 = Math.Cos(a0);
            var sin0 = Math.Sin(a0);
            var cos1 = Math.Cos(a1);
            var sin1 = Math.Sin(a1);

            var in0y0 = new Vec3(cx + (innerR * cos0), 0, cz + (innerR * sin0));
            var in1y0 = new Vec3(cx + (innerR * cos1), 0, cz + (innerR * sin1));
            var out0y0 = new Vec3(cx + (outerR * cos0), 0, cz + (outerR * sin0));
            var out1y0 = new Vec3(cx + (outerR * cos1), 0, cz + (outerR * sin1));

            var in0yW = new Vec3(cx + (innerR * cos0), width, cz + (innerR * sin0));
            var in1yW = new Vec3(cx + (innerR * cos1), width, cz + (innerR * sin1));
            var out0yW = new Vec3(cx + (outerR * cos0), width, cz + (outerR * sin0));
            var out1yW = new Vec3(cx + (outerR * cos1), width, cz + (outerR * sin1));

            var midAngle = (a0 + a1) / 2.0;
            var radialOut = new Vec3(Math.Cos(midAngle), 0, Math.Sin(midAngle));
            var radialIn = new Vec3(-radialOut.X, 0, -radialOut.Z);

            void BendQuad(Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 expectedNormal)
            {
                var actual = Vec3.Cross(b - a, c - a);
                if (Vec3.Dot(actual, expectedNormal) >= 0)
                    mesh.AddQuad(a, b, c, d);
                else
                    mesh.AddQuad(a, d, c, b);
            }

            // Side cap at Y = 0 (normal -Y)
            BendQuad(out0y0, out1y0, in1y0, in0y0, new Vec3(0, -1, 0));
            // Side cap at Y = W (normal +Y)
            BendQuad(out0yW, in0yW, in1yW, out1yW, new Vec3(0, 1, 0));
            // Outer curved surface (outward radial)
            BendQuad(out0y0, out0yW, out1yW, out1y0, radialOut);
            // Inner curved surface (toward bend center)
            BendQuad(in0y0, in1y0, in1yW, in0yW, radialIn);
        }

        // End cap at a = PI (x in [0, T], z = outerR, normal +Z) so the bend zone is a closed solid.
        var capZOut0 = new Vec3(0, 0, outerR);
        var capZIn0 = new Vec3(outerR - innerR, 0, outerR);
        var capZInW = new Vec3(outerR - innerR, width, outerR);
        var capZOutW = new Vec3(0, width, outerR);
        AddOrientedQuad(mesh, capZOut0, capZOutW, capZInW, capZIn0, new Vec3(0, 0, 1));

        // End cap at a = 3*PI/2 (x = outerR, z in [0, T], normal +X) so the bend zone is a closed solid.
        var capXOut0 = new Vec3(outerR, 0, 0);
        var capXIn0 = new Vec3(outerR, 0, outerR - innerR);
        var capXInW = new Vec3(outerR, width, outerR - innerR);
        var capXOutW = new Vec3(outerR, width, 0);
        AddOrientedQuad(mesh, capXOut0, capXIn0, capXInW, capXOutW, new Vec3(1, 0, 0));
    }

    private static void AddOrientedQuad(TriangleMesh mesh, Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 expectedNormal)
    {
        var actual = Vec3.Cross(b - a, c - a);
        if (Vec3.Dot(actual, expectedNormal) >= 0)
            mesh.AddQuad(a, b, c, d);
        else
            mesh.AddQuad(a, d, c, b);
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
        var holeRadius = holeDiameter / 2.0;
        var sorted = holeCenters.OrderBy(c => c).ToList();

        // Choose a non-overlapping cell half-length along the leg axis for each hole.
        var cellHalf = holeRadius;
        for (var i = 0; i < sorted.Count; i++)
        {
            var maxLeft = i == 0 ? sorted[i] - legStart : (sorted[i] - sorted[i - 1]) / 2.0;
            var maxRight = i == sorted.Count - 1 ? legEnd - sorted[i] : (sorted[i + 1] - sorted[i]) / 2.0;
            var desired = Math.Min(holeRadius + 2.0, Math.Min(maxLeft, maxRight));
            if (i == 0 || desired < cellHalf)
            {
                cellHalf = desired;
            }
        }

        Vec3 Map(double uAlongLeg, double vAcrossWidth, double wThroughThickness) =>
            isVerticalLeg
                ? new Vec3(wThroughThickness, vAcrossWidth, uAlongLeg)
                : new Vec3(uAlongLeg, vAcrossWidth, wThroughThickness);

        var cursor = legStart;
        foreach (var center in sorted)
        {
            var cellStart = center - cellHalf;
            var cellEnd = center + cellHalf;

            // Solid strip before this hole cell.
            if (cellStart > cursor + 1e-9)
            {
                AddSolidBox(mesh, Map, cursor, cellStart, 0, width, 0, thickness, isVerticalLeg);
            }

            // Hole cell: plate spanning [cellStart, cellEnd] x [0, width] with circular through-hole of radius D/2.
            AddPlateWithHole(mesh, Map, cellStart, cellEnd, 0, width, center, width / 2.0, holeRadius, thickness, isVerticalLeg);

            cursor = cellEnd;
        }

        // Trailing solid strip from last hole cell to far edge.
        if (legEnd > cursor + 1e-9)
        {
            AddSolidBox(mesh, Map, cursor, legEnd, 0, width, 0, thickness, isVerticalLeg);
        }
    }

    private static void AddSolidBox(
        TriangleMesh mesh,
        Func<double, double, double, Vec3> map,
        double u0,
        double u1,
        double v0,
        double v1,
        double w0,
        double w1,
        bool isVerticalLeg)
    {
        void OrientedQuad(Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 expectedNormal)
        {
            var actual = Vec3.Cross(b - a, c - a);
            if (Vec3.Dot(actual, expectedNormal) >= 0)
                mesh.AddQuad(a, b, c, d);
            else
                mesh.AddQuad(a, d, c, b);
        }

        var nU = isVerticalLeg ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
        var nV = new Vec3(0, 1, 0);
        var nW = isVerticalLeg ? new Vec3(1, 0, 0) : new Vec3(0, 0, 1);

        // W faces (inner/outer plate faces)
        OrientedQuad(map(u0, v0, w0), map(u0, v1, w0), map(u1, v1, w0), map(u1, v0, w0), new Vec3(-nW.X, -nW.Y, -nW.Z));
        OrientedQuad(map(u0, v0, w1), map(u1, v0, w1), map(u1, v1, w1), map(u0, v1, w1), nW);
        // V faces (width sides Y=0 and Y=W)
        OrientedQuad(map(u0, v0, w0), map(u1, v0, w0), map(u1, v0, w1), map(u0, v0, w1), new Vec3(-nV.X, -nV.Y, -nV.Z));
        OrientedQuad(map(u0, v1, w0), map(u0, v1, w1), map(u1, v1, w1), map(u1, v1, w0), nV);
        // U faces (end caps along leg)
        OrientedQuad(map(u0, v0, w0), map(u0, v0, w1), map(u0, v1, w1), map(u0, v1, w0), new Vec3(-nU.X, -nU.Y, -nU.Z));
        OrientedQuad(map(u1, v0, w0), map(u1, v1, w0), map(u1, v1, w1), map(u1, v0, w1), nU);
    }

    private void AddPlateWithHole(
        TriangleMesh mesh,
        Func<double, double, double, Vec3> map,
        double u0,
        double u1,
        double v0,
        double v1,
        double cu,
        double cv,
        double radius,
        double thickness,
        bool isVerticalLeg)
    {
        var halfU = (u1 - u0) / 2.0;
        var halfV = (v1 - v0) / 2.0;

        var nU = isVerticalLeg ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
        var nV = new Vec3(0, 1, 0);
        var nW = isVerticalLeg ? new Vec3(1, 0, 0) : new Vec3(0, 0, 1);

        void OrientedQuad(Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 expectedNormal)
        {
            var actual = Vec3.Cross(b - a, c - a);
            if (Vec3.Dot(actual, expectedNormal) >= 0)
                mesh.AddQuad(a, b, c, d);
            else
                mesh.AddQuad(a, d, c, b);
        }

        // Project ray (cos, sin) from (cu, cv) onto the rectangular boundary [u0,u1] x [v0,v1].
        (double U, double V) ProjectToRect(double cos, double sin)
        {
            var tx = Math.Abs(cos) > 1e-12 ? halfU / Math.Abs(cos) : double.PositiveInfinity;
            var ty = Math.Abs(sin) > 1e-12 ? halfV / Math.Abs(sin) : double.PositiveInfinity;
            var t = Math.Min(tx, ty);
            return (cu + (t * cos), cv + (t * sin));
        }

        // Build sorted ring of angles including the 4 exact rectangle corners so zero corner volume is clipped.
        var angles = new List<double>(_holeSegments + 4);
        for (var i = 0; i < _holeSegments; i++)
        {
            angles.Add((2.0 * Math.PI * i) / _holeSegments);
        }

        double[] cornerAngles =
        [
            Math.Atan2(halfV, halfU),
            Math.Atan2(halfV, -halfU),
            Math.Atan2(-halfV, -halfU) + (2.0 * Math.PI),
            Math.Atan2(-halfV, halfU) + (2.0 * Math.PI)
        ];

        foreach (var ca in cornerAngles)
        {
            if (!angles.Any(a => Math.Abs(a - ca) < 1e-6))
            {
                angles.Add(ca);
            }
        }
        angles.Sort();

        for (var i = 0; i < angles.Count; i++)
        {
            var a0 = angles[i];
            var a1 = angles[(i + 1) % angles.Count];

            var c0 = Math.Cos(a0);
            var s0 = Math.Sin(a0);
            var c1 = Math.Cos(a1);
            var s1 = Math.Sin(a1);

            var in0 = (U: cu + (radius * c0), V: cv + (radius * s0));
            var in1 = (U: cu + (radius * c1), V: cv + (radius * s1));
            var out0 = ProjectToRect(c0, s0);
            var out1 = ProjectToRect(c1, s1);

            // Bottom face (w = 0, normal -nW)
            OrientedQuad(map(out0.U, out0.V, 0), map(out1.U, out1.V, 0), map(in1.U, in1.V, 0), map(in0.U, in0.V, 0), new Vec3(-nW.X, -nW.Y, -nW.Z));
            // Top face (w = T, normal +nW)
            OrientedQuad(map(out0.U, out0.V, thickness), map(in0.U, in0.V, thickness), map(in1.U, in1.V, thickness), map(out1.U, out1.V, thickness), nW);

            // Cylindrical inner hole wall (normal pointing inward toward hole center)
            var midAngle = i + 1 < angles.Count ? (a0 + a1) / 2.0 : (a0 + a1 + (2.0 * Math.PI)) / 2.0;
            var holeCenterMid = map(cu, cv, thickness / 2.0);
            var wallMid = map(cu + (radius * Math.Cos(midAngle)), cv + (radius * Math.Sin(midAngle)), thickness / 2.0);
            var inward = (holeCenterMid - wallMid).Normalize();
            OrientedQuad(map(in0.U, in0.V, 0), map(in1.U, in1.V, 0), map(in1.U, in1.V, thickness), map(in0.U, in0.V, thickness), inward);
        }

        // Side faces of the rectangular hole cell (4 outer edges)
        OrientedQuad(map(u0, v0, 0), map(u1, v0, 0), map(u1, v0, thickness), map(u0, v0, thickness), new Vec3(-nV.X, -nV.Y, -nV.Z));
        OrientedQuad(map(u0, v1, 0), map(u0, v1, thickness), map(u1, v1, thickness), map(u1, v1, 0), nV);
        OrientedQuad(map(u0, v0, 0), map(u0, v0, thickness), map(u0, v1, thickness), map(u0, v1, 0), new Vec3(-nU.X, -nU.Y, -nU.Z));
        OrientedQuad(map(u1, v0, 0), map(u1, v1, 0), map(u1, v1, thickness), map(u1, v0, thickness), nU);
    }
}
