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

    internal FaceQuadMesh(Vector3?[] vertices, FaceQuad[] quads)
    {
        Vertices = vertices;
        Quads = quads;
    }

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

    private static bool CanRelax(int col) => col == 0 || IsPurple(col);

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

    // Each turn acts on all three vertices. A pinned landmark can therefore
    // straighten its incoming and outgoing tangents by moving its neighbors.
    private float TurnEnergy(Vector3[]? descent = null)
    {
        float energy = 0;
        for (int i = 0; i < Vertices.Length; i++)
        {
            int col = i % Columns, row = i - col;
            int prev = row + (col + Columns - 1) % Columns, next = row + (col + 1) % Columns;
            if (Vertices[prev] is not { } a || Vertices[i] is not { } b || Vertices[next] is not { } c) continue;
            var incoming = b - a;
            var outgoing = c - b;
            float before = incoming.Length(), after = outgoing.Length();
            if (before < .001f || after < .001f) continue;
            // Retain a spacing penalty so shortening one edge cannot hide a kink.
            const float spacingWeight = 1f / (30 * 30);
            var secondDifference = outgoing - incoming;
            energy += spacingWeight * secondDifference.LengthSquared();
            incoming /= before;
            outgoing /= after;
            float weight = CanRelax(col) ? 1 : 2;
            var turn = incoming - outgoing;
            energy += weight * turn.LengthSquared();
            if (descent is null) continue;
            var pullBefore = weight * (turn - incoming * Vector3.Dot(incoming, turn)) / before
                - spacingWeight * secondDifference;
            var pullAfter = weight * (turn - outgoing * Vector3.Dot(outgoing, turn)) / after
                - spacingWeight * secondDifference;
            descent[prev] += pullBefore;
            descent[i] -= pullBefore + pullAfter;
            descent[next] += pullAfter;
        }
        return energy;
    }

    internal FaceQuadMesh Relax(float strength, MaskSurface surface, CancellationToken token)
    {
        strength = Math.Clamp(strength, 0, 1);
        var mesh = this;
        if (strength == 0 || Quads.Length == 0) return mesh;
        for (int pass = 0; pass < 10; pass++)
        {
            token.ThrowIfCancellationRequested();
            var descent = new Vector3[Vertices.Length];
            float energy = mesh.TurnEnergy(descent);
            var normals = mesh.Normals();
            FaceQuadMesh? accepted = null;
            for (float scale = 1; scale >= .125f; scale *= .5f)
            {
                var updated = (Vector3?[])mesh.Vertices.Clone();
                for (int i = 0; i < updated.Length; i++)
                {
                    int col = i % Columns, row = i - col;
                    if (!CanRelax(col) || updated[i] is not { } p || normals[i].LengthSquared() < .5f ||
                        mesh.Vertices[row + (col + Columns - 1) % Columns] is not { } a ||
                        mesh.Vertices[row + (col + 1) % Columns] is not { } b) continue;
                    float shortest = Math.Min(Vector3.Distance(a, p), Vector3.Distance(b, p));
                    var step = descent[i] - normals[i] * Vector3.Dot(normals[i], descent[i]);
                    step *= scale * strength * Math.Min(.22f * shortest * shortest,
                        .22f * shortest / Math.Max(.001f, step.Length()));
                    if (step.LengthSquared() < 1e-8f) continue;
                    if (surface.ProjectNormal(p + step, normals[i], 4) is { } hit &&
                        Vector3.Distance(hit, Vertices[i]!.Value) <= 8 * strength) updated[i] = hit;
                }
                var candidate = new FaceQuadMesh(Columns, Rows, updated);
                if (candidate.TurnEnergy() >= energy) continue;
                accepted = candidate;
                break;
            }
            if (accepted is null) break;
            mesh = accepted;
        }
        return mesh;
    }

    // Each rim interpolates its controls with cubic Hermite segments. Adjacent
    // spans share a tangent direction, including across the periodic seam.
    public FaceQuadMesh Interpolate()
    {
        const int cuts = 4;
        if (Quads.Length == 0) return Empty;
        int width = Columns * cuts;
        int height = (Rows - 1) * cuts + 1;
        var vertices = new Vector3?[width * height];
        Vector3 Rim(int row, int col, float t)
        {
            Vector3? At(int offset) => Vertices[row * Columns + (col + Columns + offset) % Columns];
            var a = At(0)!.Value;
            var b = At(1)!.Value;
            if (t == 0) return a;
            if (t == 1) return b;
            var chord = b - a;
            float length = chord.Length();
            Vector3 Tangent(Vector3 adjacent)
            {
                float distance = adjacent.Length();
                return distance > .001f ? (chord + adjacent * (length / distance)) * .5f : chord;
            }
            var m0 = At(-1) is { } prev ? Tangent(a - prev) : chord;
            var m1 = At(2) is { } next ? Tangent(next - b) : chord;
            float v = 1 - t;
            return (v * v * (1 + 2 * t)) * a + (t * v * v) * m0
                + (t * t * (3 - 2 * t)) * b - (t * t * v) * m1;
        }
        foreach (var q in Quads)
        for (int x = 0; x <= cuts; x++)
        {
            float u = x / (float)cuts;
            int row = q.A / Columns, station = q.A % Columns;
            var inner = Rim(row, station, u);
            var outer = Rim(row + 1, station, u);
            int col = (station * cuts + x) % width;
            for (int y = 0; y <= cuts; y++)
                vertices[(row * cuts + y) * width + col] = Vector3.Lerp(inner, outer, y / (float)cuts);
        }
        return new FaceQuadMesh(width, height, vertices);
    }

    internal FaceQuadMesh ProjectNormals(MaskSurface surface, CancellationToken token)
    {
        var normals = Normals();
        var vertices = new Vector3?[Vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (Vertices[i] is { } p && normals[i].LengthSquared() > .5f)
                vertices[i] = surface.ProjectNormal(p, normals[i], 18);
        }
        return new FaceQuadMesh(Columns, Rows, vertices);
    }

    // Displace along the local normal so denoising doesn't pull the open rims
    // sideways. Only corners joined by observed quads contribute to the filter.
    public FaceQuadMesh Smooth(float strength)
    {
        strength = Math.Clamp(strength, 0, 2);
        if (strength == 0 || Quads.Length == 0) return this;
        var mesh = this;
        int passes = (int)MathF.Ceiling(6 * Math.Max(1, strength));
        float step = .45f * 6 * strength / passes;
        for (int pass = 0; pass < passes; pass++)
        {
            var normals = mesh.Normals();
            var sums = new Vector3[Vertices.Length];
            var counts = new int[Vertices.Length];
            var moved = (Vector3?[])mesh.Vertices.Clone();
            void Corners(int i, int left, int right)
            {
                sums[i] += mesh.Vertices[left]!.Value + mesh.Vertices[right]!.Value;
                counts[i] += 2;
            }
            foreach (var q in Quads)
            {
                Corners(q.A, q.B, q.D);
                Corners(q.B, q.C, q.A);
                Corners(q.C, q.D, q.B);
                Corners(q.D, q.A, q.C);
            }
            for (int i = 0; i < moved.Length; i++)
                if (counts[i] > 0 && moved[i] is { } p)
                {
                    float shift = Vector3.Dot(sums[i] / counts[i] - p, normals[i]);
                    moved[i] = p + normals[i] * (shift * step);
                }
            mesh = new FaceQuadMesh(Columns, Rows, moved);
        }
        return mesh;
    }
}
