using System.Globalization;
using System.Text;

namespace BracketCad.Core.Geometry;

public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec3 Cross(Vec3 a, Vec3 b) => new(
        (a.Y * b.Z) - (a.Z * b.Y),
        (a.Z * b.X) - (a.X * b.Z),
        (a.X * b.Y) - (a.Y * b.X));

    public static double Dot(Vec3 a, Vec3 b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

    public double Length() => Math.Sqrt((X * X) + (Y * Y) + (Z * Z));

    public Vec3 Normalize()
    {
        var len = Length();
        return len > 1e-12 ? new Vec3(X / len, Y / len, Z / len) : new Vec3(0, 0, 0);
    }
}

public readonly record struct Triangle(Vec3 A, Vec3 B, Vec3 C)
{
    public Vec3 Normal() => Vec3.Cross(B - A, C - A).Normalize();

    /// <summary>Signed tetrahedron volume relative to origin (positive for outward CCW winding).</summary>
    public double SignedVolume() => Vec3.Dot(A, Vec3.Cross(B, C)) / 6.0;
}

public sealed record BoundingBox(Vec3 Min, Vec3 Max)
{
    public double SizeX => Max.X - Min.X;
    public double SizeY => Max.Y - Min.Y;
    public double SizeZ => Max.Z - Min.Z;
}

/// <summary>
/// Directed-edge manifold diagnostic summary for a triangle mesh.
/// </summary>
public sealed record ManifoldReport(
    int TriangleCount,
    int TotalDirectedEdges,
    int UnmatchedDirectedEdges,
    bool IsWatertightManifold);

/// <summary>
/// Lightweight pure-C# triangle mesh supporting bounding box, signed volume,
/// and ASCII STL / OBJ export. Zero external CAD dependencies.
/// </summary>
public sealed class TriangleMesh
{
    private readonly List<Triangle> _triangles = [];

    public IReadOnlyList<Triangle> Triangles => _triangles;

    public void AddTriangle(Vec3 a, Vec3 b, Vec3 c)
    {
        if (Vec3.Cross(b - a, c - a).Length() <= 1e-12)
        {
            return;
        }
        _triangles.Add(new Triangle(a, b, c));
    }

    /// <summary>Adds a quad split into two triangles (CCW winding: a, b, c, d).</summary>
    public void AddQuad(Vec3 a, Vec3 b, Vec3 c, Vec3 d)
    {
        AddTriangle(a, b, c);
        AddTriangle(a, c, d);
    }

    public BoundingBox ComputeBoundingBox()
    {
        if (_triangles.Count == 0)
        {
            return new BoundingBox(new Vec3(0, 0, 0), new Vec3(0, 0, 0));
        }

        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var minZ = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;
        var maxZ = double.NegativeInfinity;

        foreach (var tri in _triangles)
        {
            foreach (var v in new[] { tri.A, tri.B, tri.C })
            {
                if (v.X < minX) minX = v.X;
                if (v.Y < minY) minY = v.Y;
                if (v.Z < minZ) minZ = v.Z;
                if (v.X > maxX) maxX = v.X;
                if (v.Y > maxY) maxY = v.Y;
                if (v.Z > maxZ) maxZ = v.Z;
            }
        }

        return new BoundingBox(new Vec3(minX, minY, minZ), new Vec3(maxX, maxY, maxZ));
    }

    public double ComputeSignedVolumeMm3() => _triangles.Sum(t => t.SignedVolume());

    /// <summary>
    /// Checks whether every directed edge (u -> v) has a matching opposite edge (v -> u).
    /// Reports exact unmatched edge count without making false watertight claims.
    /// </summary>
    public ManifoldReport AnalyzeManifold(int decimalPlaces = 4)
    {
        var edgeCounts = new Dictionary<(string A, string B), int>();

        string Key(Vec3 v) => string.Create(
            CultureInfo.InvariantCulture,
            $"{Math.Round(v.X, decimalPlaces)},{Math.Round(v.Y, decimalPlaces)},{Math.Round(v.Z, decimalPlaces)}");

        void CountEdge(Vec3 from, Vec3 to)
        {
            var edge = (Key(from), Key(to));
            edgeCounts[edge] = edgeCounts.TryGetValue(edge, out var c) ? c + 1 : 1;
        }

        foreach (var tri in _triangles)
        {
            CountEdge(tri.A, tri.B);
            CountEdge(tri.B, tri.C);
            CountEdge(tri.C, tri.A);
        }

        var unmatched = 0;
        foreach (var ((a, b), count) in edgeCounts)
        {
            var reverseCount = edgeCounts.TryGetValue((b, a), out var r) ? r : 0;
            if (reverseCount != count)
            {
                unmatched += Math.Abs(count - reverseCount);
            }
        }

        return new ManifoldReport(
            TriangleCount: _triangles.Count,
            TotalDirectedEdges: _triangles.Count * 3,
            UnmatchedDirectedEdges: unmatched,
            IsWatertightManifold: _triangles.Count > 0 && unmatched == 0);
    }

    public void WriteStl(string path, string solidName = "l_bracket")
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        sb.AppendLine($"solid {solidName}");

        foreach (var tri in _triangles)
        {
            var n = tri.Normal();
            sb.AppendLine(string.Format(inv, "  facet normal {0:0.######} {1:0.######} {2:0.######}", n.X, n.Y, n.Z));
            sb.AppendLine("    outer loop");
            sb.AppendLine(string.Format(inv, "      vertex {0:0.######} {1:0.######} {2:0.######}", tri.A.X, tri.A.Y, tri.A.Z));
            sb.AppendLine(string.Format(inv, "      vertex {0:0.######} {1:0.######} {2:0.######}", tri.B.X, tri.B.Y, tri.B.Z));
            sb.AppendLine(string.Format(inv, "      vertex {0:0.######} {1:0.######} {2:0.######}", tri.C.X, tri.C.Y, tri.C.Z));
            sb.AppendLine("    endloop");
            sb.AppendLine("  endfacet");
        }

        sb.AppendLine($"endsolid {solidName}");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public void WriteObj(string path)
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        sb.AppendLine("# Parametric L-Bracket OBJ (units: mm)");

        var vertexIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var faces = new List<(int A, int B, int C)>(_triangles.Count);

        int GetOrAddVertex(Vec3 v)
        {
            var key = string.Format(inv, "{0:0.#####} {1:0.#####} {2:0.#####}", v.X, v.Y, v.Z);
            if (vertexIndex.TryGetValue(key, out var idx))
            {
                return idx;
            }

            idx = vertexIndex.Count + 1;
            vertexIndex[key] = idx;
            sb.AppendLine(string.Format(inv, "v {0}", key));
            return idx;
        }

        foreach (var tri in _triangles)
        {
            faces.Add((GetOrAddVertex(tri.A), GetOrAddVertex(tri.B), GetOrAddVertex(tri.C)));
        }

        foreach (var (a, b, c) in faces)
        {
            sb.AppendLine($"f {a} {b} {c}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>Parses an ASCII STL file back into a <see cref="TriangleMesh"/> for verification tests.</summary>
    public static TriangleMesh ReadAsciiStl(string path)
    {
        var mesh = new TriangleMesh();
        var verts = new List<Vec3>(3);
        var inv = CultureInfo.InvariantCulture;

        foreach (var rawLine in File.ReadLines(path))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith("vertex ", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4)
            {
                continue;
            }

            verts.Add(new Vec3(
                double.Parse(parts[1], inv),
                double.Parse(parts[2], inv),
                double.Parse(parts[3], inv)));

            if (verts.Count == 3)
            {
                mesh.AddTriangle(verts[0], verts[1], verts[2]);
                verts.Clear();
            }
        }

        return mesh;
    }
}
