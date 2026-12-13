using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public readonly record struct FaceQuad(int A, int B, int C, int D);

/// <summary>Periodic columns around the mask, with rows from the inner to the outer rim.</summary>
public sealed class FaceQuadMesh
{
    internal static readonly FaceQuadMesh Empty = new(0, 0, []);
    public int Columns { get; }
    public int Rows { get; }
    public Vector3?[] Vertices { get; }
    public FaceQuad[] Quads { get; }

    internal FaceQuadMesh(int columns, int rows, Vector3?[] vertices)
    {
        Columns = columns;
        Rows = rows;
        Vertices = vertices;
        var faces = new List<FaceQuad>();
        for (int row = 0; row + 1 < rows; row++)
        for (int col = 0; col < columns; col++)
        {
            int a = row * columns + col, b = row * columns + (col + 1) % columns;
            if (vertices[a].HasValue && vertices[b].HasValue && vertices[b + columns].HasValue && vertices[a + columns].HasValue)
                faces.Add(new(a, b, b + columns, a + columns));
        }
        Quads = faces.ToArray();
    }

    internal static bool IsPurple(int col) => col is not (0 or 3 or 6 or 9 or 11 or 14 or 17);

    private Vector3[] Normals()
    {
        var normals = new Vector3[Vertices.Length];
        foreach (var q in Quads)
        {
            var n = Vector3.Cross(Vertices[q.C]!.Value - Vertices[q.A]!.Value, Vertices[q.D]!.Value - Vertices[q.B]!.Value);
            normals[q.A] += n; normals[q.B] += n; normals[q.C] += n; normals[q.D] += n;
        }
        for (int i = 0; i < normals.Length; i++)
            if (normals[i].LengthSquared() > 1e-8f) normals[i] = Vector3.Normalize(normals[i]);
        return normals;
    }

    private float Bending()
    {
        float energy = 0;
        for (int i = 0; i < Vertices.Length; i++)
        {
            int col = i % Columns, row = i - col;
            if (Vertices[row + (col + Columns - 1) % Columns] is { } a && Vertices[i] is { } b &&
                Vertices[row + (col + 1) % Columns] is { } c)
                energy += (a - 2 * b + c).LengthSquared();
        }
        return energy;
    }

    internal FaceQuadMesh Relax(float strength, MaskSurface surface, CancellationToken token)
    {
        strength = Math.Clamp(strength, 0, 1);
        var mesh = this;
        if (strength == 0 || Quads.Length == 0) return mesh;
        float energy = Bending();
        for (int pass = 0; pass < 6; pass++)
        {
            token.ThrowIfCancellationRequested();
            var normals = mesh.Normals();
            var updated = (Vector3?[])mesh.Vertices.Clone();
            for (int i = 0; i < updated.Length; i++)
            {
                int col = i % Columns, row = i - col;
                if (!IsPurple(col) || updated[i] is not { } p || normals[i].LengthSquared() < .5f ||
                    mesh.Vertices[row + (col + Columns - 1) % Columns] is not { } a ||
                    mesh.Vertices[row + (col + 1) % Columns] is not { } b) continue;
                var step = (a + b) / 2 - p;
                step -= normals[i] * Vector3.Dot(normals[i], step);
                float shortest = Math.Min(Vector3.Distance(a, p), Vector3.Distance(b, p));
                step *= strength * Math.Min(.45f, .22f * shortest / Math.Max(.001f, step.Length()));
                if (surface.ProjectNormal(p + step, normals[i], 4) is { } hit &&
                    Vector3.Distance(hit, Vertices[i]!.Value) <= 8 * strength) updated[i] = hit;
            }
            var candidate = new FaceQuadMesh(Columns, Rows, updated);
            float nextEnergy = candidate.Bending();
            if (nextEnergy >= energy) break;
            mesh = candidate;
            energy = nextEnergy;
        }
        return mesh;
    }

    internal FaceQuadMesh SubdivideAndProject(MaskSurface surface, CancellationToken token)
    {
        const int cuts = 4;
        if (Quads.Length == 0) return Empty;
        var normals = Normals();
        int width = Columns * cuts;
        var vertices = new Vector3?[width * (cuts + 1)];
        var evaluated = new bool[vertices.Length];
        foreach (var q in Quads)
        {
            token.ThrowIfCancellationRequested();
            for (int y = 0; y <= cuts; y++)
            for (int x = 0; x <= cuts; x++)
            {
                int index = y * width + (q.A * cuts + x) % width;
                if (evaluated[index]) continue;
                evaluated[index] = true;
                float u = x / (float)cuts, v = y / (float)cuts;
                Vector3 Bilinear(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
                    Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), v);
                if (x % cuts == 0 && y % cuts == 0)
                {
                    vertices[index] = Vertices[y == 0 ? (x == 0 ? q.A : q.B) : (x == 0 ? q.D : q.C)];
                    continue;
                }
                var guide = Bilinear(Vertices[q.A]!.Value, Vertices[q.B]!.Value, Vertices[q.C]!.Value, Vertices[q.D]!.Value);
                var normal = Bilinear(normals[q.A], normals[q.B], normals[q.C], normals[q.D]);
                if (normal.LengthSquared() > 1e-8f)
                    vertices[index] = surface.ProjectNormal(guide, Vector3.Normalize(normal), 18);
            }
        }
        return new FaceQuadMesh(width, cuts + 1, vertices);
    }
}
