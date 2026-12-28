using System.Numerics;

namespace Xui.Tests.DemoApp.HeadFit;

/// <summary>A closed geometric witness for the front-facing portion of the scan.
/// Extrude along Z so the two graphs cannot intersect, even on the nasal slopes.
/// No extrapolation, compliance, shrinkage or manufacturing clearance.</summary>
internal sealed class InversePatch
{
    internal record Check(int Nodes, int Triangles, float MaxInterpolationMm, int Compared,
        float? P95NormalMm, float? PeakInterferenceMm, float? PeakGapMm);
    internal List<Vector3> Points { get; } = [];
    internal List<(int A, int B, int C)> Faces { get; } = [];
    internal required Check Audit { get; init; }

    internal static InversePatch? Create(Anatomy face, Anatomy independent)
    {
        const float spacing = .5f, depth = 4;
        var index = new Dictionary<(int, int), int>();
        var vertices = new List<Vector3>();
        var triangles = new List<(int A, int B, int C)>();
        var edges = new HashSet<(int A, int B)>();
        int Node(int x, int y)
        {
            if (index.TryGetValue((x, y), out int n))
                return n;
            if (face.Over(x * spacing, y * spacing) is not { } h)
                return -1;
            index.Add((x, y), vertices.Count);
            vertices.Add(h.Point);
            return vertices.Count - 1;
        }
        void Edge(int a, int b)
        {
            if (!edges.Remove((b, a)))
                edges.Add((a, b));
        }
        void Add(int a, int b, int c)
        {
            triangles.Add((a, b, c));
            Edge(a, b);
            Edge(b, c);
            Edge(c, a);
        }
        for (int y = -80; y < 76; y++)
        {
            int half = y >= 40 ? 88 : 14;
            for (int x = -half; x < half; x++)
            {
                int a = Node(x, y), b = Node(x + 1, y), c = Node(x, y + 1), d = Node(x + 1, y + 1);
                if (Math.Min(Math.Min(a, b), Math.Min(c, d)) < 0)
                    return null;
                Add(a, c, b);
                Add(b, c, d);
            }
        }
        // Probe the interior of every triangle, not only its fitted corners.
        var errors = new List<float>();
        float max = 0;
        foreach (var (a, b, c) in triangles)
        {
            var p = (vertices[a] + vertices[b] + vertices[c]) / 3;
            var normal = Vector3.Normalize(Vector3.Cross(vertices[c] - vertices[a], vertices[b] - vertices[a]));
            if (face.Over(p.X, p.Y) is not { } h)
                return null;
            max = Math.Max(max, Math.Abs(Vector3.Dot(h.Point - p, normal)));
            if (independent.Over(p.X, p.Y) is { } test)
                errors.Add(Vector3.Dot(test.Point - p, normal));
        }
        var absolute = errors.Select(Math.Abs).Order().ToArray();
        int count = vertices.Count;
        var patch = new InversePatch
        {
            Audit = new(count, triangles.Count, max, absolute.Length,
                absolute.Length > 0 ? absolute[(int)(.95 * absolute.Length)] : null,
                errors.Count > 0 ? Math.Max(0, errors.Max()) : null,
                errors.Count > 0 ? Math.Max(0, -errors.Min()) : null)
        };
        patch.Points.AddRange(vertices);
        patch.Points.AddRange(vertices.Select(p => p + Vector3.UnitZ * depth));
        patch.Faces.AddRange(triangles);
        foreach (var (a, b, c) in triangles)
            patch.Faces.Add((a + count, c + count, b + count));
        foreach (var (a, b) in edges)
        {
            patch.Faces.Add((b, a, a + count));
            patch.Faces.Add((b, a + count, b + count));
        }
        return patch;
    }

    internal void Write(string file)
    {
        using var output = File.CreateText(file);
        output.WriteLine("# Geometry check only. Millimeters. Zero clearance. No material or load model.");
        foreach (var p in Points)
            output.WriteLine(FormattableString.Invariant($"v {p.X:F5} {p.Y:F5} {p.Z:F5}"));
        foreach (var (a, b, c) in Faces)
            output.WriteLine($"f {a + 1} {b + 1} {c + 1}");
    }
}
