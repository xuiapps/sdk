using System.Numerics;
using System.Text;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public static class MaskShell
{
    // Join corners across shared edges. Two patches touching only at a vertex
    // need separate side walls when the surface is thickened.
    public static FaceQuadMesh Extrude(FaceQuadMesh surface, float thicknessMm)
    {
        if (!float.IsFinite(thicknessMm) || thicknessMm <= 0) throw new ArgumentOutOfRangeException(nameof(thicknessMm));
        var corners = new List<int>();
        var edges = new Dictionary<(int, int), int>();
        var faces = surface.Quads;
        var roots = Enumerable.Range(0, faces.Length * 4).ToArray();
        int Root(int n)
        {
            while (n != roots[n]) n = roots[n] = roots[roots[n]];
            return n;
        }
        static int Next(int corner) => (corner & ~3) + ((corner + 1) & 3);
        float forwardArea = 0;
        foreach (var q in faces)
            forwardArea += Vector3.Cross(surface.Vertices[q.C]!.Value - surface.Vertices[q.A]!.Value,
                surface.Vertices[q.D]!.Value - surface.Vertices[q.B]!.Value).Z;
        foreach (var q in faces)
        {
            int start = corners.Count;
            corners.Add(q.A); corners.Add(forwardArea >= 0 ? q.B : q.D);
            corners.Add(q.C); corners.Add(forwardArea >= 0 ? q.D : q.B);
            for (int i = start; i < start + 4; i++)
            {
                int j = Next(i), a = corners[i], b = corners[j];
                if (edges.Remove((b, a), out int opposite))
                {
                    roots[Root(i)] = Root(Next(opposite));
                    roots[Root(j)] = Root(opposite);
                }
                else edges.Add((a, b), i);
            }
        }
        var vertices = new List<Vector3?>();
        var ids = new Dictionary<int, int>();
        for (int i = 0; i < corners.Count; i++)
        {
            int root = Root(i);
            if (!ids.TryGetValue(root, out int id))
            {
                ids[root] = id = vertices.Count;
                vertices.Add(surface.Vertices[corners[i]]);
            }
            corners[i] = id;
        }
        int count = vertices.Count;
        var normals = new Vector3[count];
        var shell = new List<FaceQuad>();
        for (int i = 0; i < corners.Count; i += 4)
        {
            int a = corners[i], b = corners[i + 1], c = corners[i + 2], d = corners[i + 3];
            var n = Vector3.Cross(vertices[c]!.Value - vertices[a]!.Value, vertices[d]!.Value - vertices[b]!.Value);
            normals[a] += n; normals[b] += n; normals[c] += n; normals[d] += n;
            shell.Add(new(a, d, c, b));
            shell.Add(new(a + count, b + count, c + count, d + count));
        }
        static Vector3 Unit(Vector3 v) => v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : Vector3.Zero;
        for (int i = 0; i < count; i++)
        {
            normals[i] = Unit(normals[i]);
            vertices.Add(vertices[i] + normals[i] * thicknessMm);
        }
        var outward = new Vector3[count];
        var radii = Enumerable.Repeat(thicknessMm / 2, count).ToArray();
        foreach (int i in edges.Values)
        {
            int a = corners[i], b = corners[Next(i)];
            var edge = vertices[b]!.Value - vertices[a]!.Value;
            float limit = edge.Length() * .3f;
            foreach (int v in new[] { a, b })
            {
                outward[v] += Unit(Vector3.Cross(edge, normals[v]));
                radii[v] = Math.Min(radii[v], limit);
            }
        }
        // A shared half-round profile joins the contact and offset surfaces,
        // along both rims and around gaps in the measured patch.
        var rings = new Dictionary<int, int[]>();
        int[] Rim(int v)
        {
            if (rings.TryGetValue(v, out var ring)) return ring;
            ring = [v, 0, 0, 0, v + count];
            for (int j = 1; j < 4; j++)
            {
                float angle = j * MathF.PI / 4;
                ring[j] = vertices.Count;
                vertices.Add(vertices[v] + thicknessMm * .5f * (1 - MathF.Cos(angle)) * normals[v]
                    + radii[v] * MathF.Sin(angle) * Unit(outward[v]));
            }
            return rings[v] = ring;
        }
        foreach (int i in edges.Values)
        {
            var a = Rim(corners[i]); var b = Rim(corners[Next(i)]);
            for (int j = 0; j < 4; j++) shell.Add(new(a[j], b[j], b[j + 1], a[j + 1]));
        }
        return new FaceQuadMesh(vertices.ToArray(), shell.ToArray());
    }

    public static void WriteObj(Stream stream, FaceQuadMesh mesh)
    {
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
        writer.WriteLine("# Smoothed contact surface, millimeters");
        var ids = new Dictionary<int, int>();
        foreach (var q in mesh.Quads)
        {
            int Vertex(int i)
            {
                if (ids.TryGetValue(i, out int id)) return id;
                var p = mesh.Vertices[i]!.Value;
                writer.WriteLine(FormattableString.Invariant($"v {p.X:R} {p.Y:R} {p.Z:R}"));
                return ids[i] = ids.Count + 1;
            }
            writer.WriteLine(FormattableString.Invariant($"f {Vertex(q.A)} {Vertex(q.B)} {Vertex(q.C)} {Vertex(q.D)}"));
        }
    }

    public static void WriteStl(Stream stream, FaceQuadMesh shell)
    {
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(new byte[80]);
        writer.Write(checked((uint)shell.Quads.Length * 2));
        void Point(Vector3 p) { writer.Write(p.X); writer.Write(p.Y); writer.Write(p.Z); }
        void Triangle(int ia, int ib, int ic)
        {
            var a = shell.Vertices[ia]!.Value; var b = shell.Vertices[ib]!.Value; var c = shell.Vertices[ic]!.Value;
            var n = Vector3.Cross(b - a, c - a);
            Point(n.LengthSquared() > 0 ? Vector3.Normalize(n) : default);
            Point(a); Point(b); Point(c); writer.Write((ushort)0);
        }
        foreach (var q in shell.Quads) { Triangle(q.A, q.B, q.C); Triangle(q.A, q.C, q.D); }
    }
}
