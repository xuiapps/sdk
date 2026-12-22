using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Cut a triangular sheet with the three closed curves in an
/// unwrapped face chart. Shared cut edges produce a single continuous mesh.</summary>
internal sealed class MaskGrid
{
    internal readonly List<Vector2> UV = [];
    internal readonly List<Triangle> Faces = [];
    internal readonly Dictionary<int, float> RimWidth = [];
    internal readonly List<(int A, int B)> Rim = [];
    internal const float Step = 2.4f;
    private const float Radius = 62;
    private const int Columns = 135, Rows = 63, Origin = 28;
    private const int Size = Columns * Rows;
    private readonly bool[] inside = new bool[Size];
    private readonly float[] distances = new float[Size], widths = new float[Size];

    // Match the reconstruction rays, keeping uniform mm spacing across the nose.
    private static Vector2 Unwrap(Vector3 p) => new(Math.Abs(p.X) <= Flat ? p.X :
        MathF.CopySign(Flat + Radius * MathF.Atan2(Math.Abs(p.X) - Flat, p.Z + Radius), p.X), p.Y);

    internal static Vector3 Wrap(Vector2 uv, float radius = Radius)
    {
        if (Math.Abs(uv.X) <= Flat) return new(uv.X, uv.Y, radius - Radius);
        float angle = (Math.Abs(uv.X) - Flat) / Radius;
        return new(MathF.CopySign(Flat + radius * MathF.Sin(angle), uv.X), uv.Y, radius * MathF.Cos(angle) - Radius);
    }

    private static Vector2 Point(int i) => new((i % Columns - Columns / 2) * Step, (i / Columns - Origin) * Step);

    internal MaskGrid(MaskTrim trim)
    {
        Array.Fill(distances, float.MaxValue);
        Cut(trim.Outer, true);
        foreach (var eye in trim.Eyes) Cut(eye, false);
        var nodes = new int[Size];
        for (int i = 0; i < Size; i++)
        {
            if (!inside[i]) continue;
            nodes[i] = UV.Count;
            UV.Add(Point(i));
        }
        var edges = new Dictionary<(int, int), int>();
        int Intersection(int a, int b)
        {
            var key = (Math.Min(a, b), Math.Max(a, b));
            if (edges.TryGetValue(key, out int index)) return index;
            // Keep a minimum triangle altitude when the cut grazes a node.
            float t = Math.Clamp(distances[a] / (distances[a] + distances[b]), .08f, .92f);
            edges.Add(key, index = UV.Count);
            UV.Add(Vector2.Lerp(Point(a), Point(b), t));
            RimWidth.Add(index, float.Lerp(widths[a], widths[b], t));
            return index;
        }

        void Clip(int a, int b, int c)
        {
            if (inside[a] == inside[b] && inside[b] == inside[c])
            {
                if (inside[a]) Faces.Add(new(nodes[a], nodes[b], nodes[c]));
                return;
            }
            // Rotate the odd corner to A without changing winding.
            if (inside[a] == inside[b]) (a, b, c) = (c, a, b);
            else if (inside[a] == inside[c]) (a, b, c) = (b, c, a);
            int p = Intersection(a, b), q = Intersection(a, c);
            if (inside[a]) Faces.Add(new(nodes[a], p, q));
            else
            {
                Faces.Add(new(p, nodes[b], nodes[c]));
                Faces.Add(new(p, nodes[c], q));
            }
            Rim.Add(inside[a] ? (p, q) : (q, p));
        }
        for (int i = 0; i < Size - Columns; i++)
        {
            if (i % Columns == Columns - 1) continue;
            Clip(i, i + 1, i + Columns);
            Clip(i + Columns + 1, i + Columns, i + 1);
        }
    }

    private void Cut(Vector3?[] loop, bool outer)
    {
        float Width(Vector2 p)
        {
            // Narrow the roll only on the approach to the bridge. The upper
            // forehead and the outside of each eye retain their full widths.
            float x = Math.Abs(p.X);
            float t = outer ? (p.Y > 0 ? 1 : x / 32) : Math.Clamp((x - 9) / 16, 0, 1);
            t = Math.Clamp(t, 0, 1);
            return 2 + (outer ? 3 : 1) * t * t * (3 - 2 * t);
        }
        for (int i = 1; i < loop.Length; i++)
        {
            var a = Unwrap(loop[i - 1]!.Value);
            var b = Unwrap(loop[i]!.Value);
            var d = b - a;
            if (d.LengthSquared() < 1e-12f) continue;
            int x = (int)MathF.Round(a.X / Step) + Columns / 2;
            int y = (int)MathF.Round(a.Y / Step) + Origin;
            // Dense Bézier samples are shorter than one grid cell. Only
            // cells near the boundary need a distance for edge clipping.
            for (int row = Math.Max(0, y - 3); row <= Math.Min(Rows - 1, y + 3); row++)
            {
                int start = row * Columns;
                float height = Point(start).Y;
                if ((a.Y > height) != (b.Y > height))
                {
                    float crossing = a.X + d.X * (height - a.Y) / d.Y;
                    for (int j = start; j < start + Columns && Point(j).X < crossing; j++)
                        inside[j] = !inside[j];
                }
                for (int col = Math.Max(0, x - 3); col <= Math.Min(Columns - 1, x + 3); col++)
                {
                    int j = start + col;
                    var p = Point(j);
                    var foot = a + d * Math.Clamp(Vector2.Dot(p - a, d) / d.LengthSquared(), 0, 1);
                    float distance = Vector2.Distance(p, foot);
                    if (distance >= distances[j]) continue;
                    distances[j] = distance;
                    widths[j] = Width(foot);
                }
            }
        }
    }
}
