using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Oriented, welded solids in bed coordinates (mm). The face is above the print bed.</summary>
internal sealed class HeadsetMesh
{
    internal List<Vector3> Points { get; } = [];
    internal List<(int A, int B, int C)> Faces { get; } = [];
    private readonly Dictionary<Vector3, int> indices = [];
    internal bool Mirror { get; set; }

    private int Index(Vector3 point)
    {
        if (Mirror)
            point.X = -point.X;
        if (indices.TryGetValue(point, out int id))
            return id;
        indices.Add(point, Points.Count);
        Points.Add(point);
        return Points.Count - 1;
    }

    internal void Triangle(Vector3 a, Vector3 b, Vector3 c)
    {
        if (Mirror)
            (a, c) = (c, a);
        Faces.Add((Index(a), Index(b), Index(c)));
    }

    internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Triangle(a, b, c);
        Triangle(a, c, d);
    }

    internal HashSet<(int, int)> VerifySurface()
    {
        if (Points.Any(p => !float.IsFinite(p.LengthSquared())))
            throw new InvalidDataException("Invalid headset vertex.");
        var edges = new HashSet<(int, int)>();
        foreach (var (a, b, c) in Faces)
        {
            if (!(Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]).LengthSquared() > 1e-12f)
                || !edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a)))
                throw new InvalidDataException("Invalid headset surface.");
        }
        return edges;
    }

    internal void Verify()
    {
        var edges = VerifySurface();
        foreach (var (a, b) in edges)
            if (!edges.Contains((b, a)))
                throw new InvalidDataException("Open headset surface.");
    }

    internal void WriteStl(Stream output)
    {
        using var writer = new BinaryWriter(output, System.Text.Encoding.ASCII, leaveOpen: true);
        writer.Write(new byte[80]);
        writer.Write((uint)Faces.Count);
        void Point(Vector3 p)
        { writer.Write(p.X); writer.Write(p.Y); writer.Write(p.Z); }
        foreach (var (a, b, c) in Faces)
        {
            Point(Vector3.Normalize(Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a])));
            Point(Points[a]);
            Point(Points[b]);
            Point(Points[c]);
            writer.Write((ushort)0);
        }
    }
}

/// <summary>Mechanical envelope only. No optical prescription is inferred from the photograph.</summary>
internal static class FresnelPair
{
    public const float Radius = 28.5f, Nasal = 50.5f - Radius, Rim = 1.5f, Edge = 2.5f, Center = 7.5f;
    public const int Count = 256;

    // Join the round temple half to a shorter elliptical nasal half with a common tangent.
    internal static Vector2 Outline(int i, float offset = 0)
    {
        float a = i % Count * (MathF.Tau / Count);
        float x = MathF.Cos(a), y = MathF.Sin(a);
        float width = x > 0 ? Radius : Nasal;
        return new Vector2(width * x, Radius * y) + offset * Vector2.Normalize(new(x / width, y / Radius));
    }

    internal static HeadsetMesh Model(float halfIpd, float seat)
    {
        var mesh = new HeadsetMesh();
        foreach (bool mirror in new[] { false, true })
        {
            mesh.Mirror = mirror;
            Vector3 center = new(halfIpd, 0, seat);
            Vector3 Point(int i, float r, float z) => center + new Vector3(Outline(i) * r, z);
            for (int i = 0; i < Count; i++)
            {
                int j = i + 1;
                mesh.Triangle(center, Point(j, 1, 0), Point(i, 1, 0));
                mesh.Quad(Point(i, 1, 0), Point(j, 1, 0), Point(j, 1, Edge), Point(i, 1, Edge));
                // A smooth convex envelope approximates the measured center sag.
                Vector3 Dome(int k, float r) => Point(k, r, Center - (Center - Edge) * r * r);
                for (int k = 24; k > 1; k--)
                {
                    float r = k / 24f, next = (k - 1) / 24f;
                    mesh.Quad(Dome(i, r), Dome(j, r), Dome(j, next), Dome(i, next));
                }
                mesh.Triangle(Dome(i, 1 / 24f), Dome(j, 1 / 24f), Dome(i, 0));
            }
        }
        return mesh;
    }
}
