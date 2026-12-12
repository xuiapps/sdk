using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class EllipseContours
{
    public readonly record struct Segment(Vector3 A, Vector3 B);
    public sealed record TempleArc(Vector3 Temple, Vector3 Brow, float TempleRadius, float BrowRadius, Segment[] Segments);
    public Segment[][] Levels { get; private set; } = [];
    public TempleArc[] Arcs { get; private set; } = [];

    // A supported triangular height field allows several crossings at the same angle,
    // including the two flanks of a protruding nose. Empty depth cells stay empty.
    private const float Step = 3;
    private readonly record struct Node(Vector3 Point, float Radius);

    internal static EllipseContours Build(FaceGeometryPlan plan, MaskSurface surface, Vector3? left, Vector3? right,
        CancellationToken token)
    {
        float Radius(Vector3 p) => MathF.Sqrt(RawDepthPoints.EllipticalRadiusSquared(plan.ToHead(p) - plan.Origin));
        var grid = DepthGrid(surface, token);
        var nodes = grid.ToDictionary(kv => kv.Key, kv => new Node(kv.Value, Radius(kv.Value)));
        var levels = Enumerable.Range(1, 5).Select(_ => new List<Segment>()).ToArray();
        var arcs = new List<(TempleArc Arc, List<Segment> Edges)>();
        foreach (var temple in new[] { left, right })
        {
            if (temple is not { } green) continue;
            foreach (var blue in plan.VerticalLandmarks)
                if (blue.Y > 25 && blue.X * green.X > 0)
                    arcs.Add((new(green, blue, Radius(green), Radius(blue), []), []));
        }

        void Triangle(Node a, Node b, Node c)
        {
            if (Math.Max(a.Point.Z, Math.Max(b.Point.Z, c.Point.Z)) -
                Math.Min(a.Point.Z, Math.Min(b.Point.Z, c.Point.Z)) > 13) return;
            for (int i = 0; i < levels.Length; i++)
            {
                float target = RawDepthPoints.HorizontalRadiusMm * (i + 1) / levels.Length;
                if (Crossing(a.Point, b.Point, c.Point, a.Radius - target, b.Radius - target,
                    c.Radius - target) is { } s) levels[i].Add(s);
            }
            foreach (var (arc, edges) in arcs)
            {
                float EndPlane(Vector3 p) => Math.Sign(arc.Temple.X) * (p.X * arc.Brow.Y - p.Y * arc.Brow.X);
                if (Math.Max(a.Point.Y, Math.Max(b.Point.Y, c.Point.Y)) < 0 ||
                    EndPlane(a.Point) < 0 && EndPlane(b.Point) < 0 && EndPlane(c.Point) < 0) continue;
                float Residual(Node n)
                {
                    float fromTemple = Vector3.Distance(n.Point, arc.Temple);
                    float fromBrow = Vector3.Distance(n.Point, arc.Brow);
                    return n.Radius - float.Lerp(arc.TempleRadius, arc.BrowRadius, fromTemple / (fromTemple + fromBrow));
                }
                if (Crossing(a.Point, b.Point, c.Point, Residual(a), Residual(b), Residual(c)) is not { } segment) continue;
                if (!Clip(ref segment, segment.A.Y, segment.B.Y) ||
                    !Clip(ref segment, EndPlane(segment.A), EndPlane(segment.B))) continue;
                Vector3 Pin(Vector3 p)
                {
                    if (Math.Abs(p.Y) < .001f && Vector3.Distance(p, arc.Temple) < Step * 2) return arc.Temple;
                    if (Math.Abs(EndPlane(p)) < .05f && Vector3.Distance(p, arc.Brow) < Step * 2) return arc.Brow;
                    return p;
                }
                edges.Add(new(Pin(segment.A), Pin(segment.B)));
            }
        }

        foreach (var ((x, y), a) in nodes)
        {
            token.ThrowIfCancellationRequested();
            bool east = nodes.TryGetValue((x + 1, y), out var b);
            bool north = nodes.TryGetValue((x, y + 1), out var c);
            bool diagonal = nodes.TryGetValue((x + 1, y + 1), out var d);
            if (east && north) Triangle(a, b, c);
            if (east && north && diagonal) Triangle(b, d, c);
            else if (diagonal && east) Triangle(a, b, d);
            else if (diagonal && north) Triangle(a, d, c);
            // Capture clips at 100%, so a triangle seldom straddles the last shell.
            // Retain measured crop-boundary edges within one cell of that shell.
            void Rim(Node neighbor, bool boundary)
            {
                float radius = RawDepthPoints.HorizontalRadiusMm;
                if (boundary && a.Radius >= radius - Step && neighbor.Radius >= radius - Step &&
                    a.Radius <= radius && neighbor.Radius <= radius && Math.Abs(a.Point.Z - neighbor.Point.Z) <= 10)
                    levels[^1].Add(new(a.Point, neighbor.Point));
            }
            if (east) Rim(b, !north || !nodes.ContainsKey((x, y - 1)));
            if (north) Rim(c, !east || !nodes.ContainsKey((x - 1, y)));
        }
        // The diagonally opposite three corners also form a measured triangle when
        // the lower-left cell is absent.
        foreach (var ((x, y), b) in nodes)
            if (!nodes.ContainsKey((x - 1, y)) && nodes.TryGetValue((x, y + 1), out var d) &&
                nodes.TryGetValue((x - 1, y + 1), out var c)) Triangle(b, d, c);

        return new() { Levels = levels.Select(l => l.ToArray()).ToArray(),
            Arcs = arcs.Select(pair => pair.Arc with { Segments = pair.Edges.ToArray() }).ToArray() };
    }

    private static Dictionary<(int X, int Y), Vector3> DepthGrid(MaskSurface surface, CancellationToken token)
    {
        var bins = new Dictionary<(int, int), List<(float Depth, float Weight)>>();
        foreach (var (p, weight) in surface.Observations())
        {
            var key = ((int)MathF.Round(p.X / Step), (int)MathF.Round(p.Y / Step));
            if (!bins.TryGetValue(key, out var samples)) bins.Add(key, samples = []);
            samples.Add((p.Z, weight));
        }
        var depths = new Dictionary<(int, int), float>();
        foreach (var (key, samples) in bins)
        {
            token.ThrowIfCancellationRequested();
            samples.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            float remaining = samples.Sum(s => s.Weight) / 2;
            foreach (var sample in samples)
                if ((remaining -= sample.Weight) <= 0) { depths.Add(key, sample.Depth); break; }
        }
        var grid = new Dictionary<(int, int), Vector3>();
        foreach (var ((x, y), z) in depths)
        {
            float sum = 0, total = 0;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (depths.TryGetValue((x + dx, y + dy), out var nz) && Math.Abs(nz - z) <= 8)
                {
                    float w = (dx == 0 ? 2 : 1) * (dy == 0 ? 2 : 1);
                    sum += w * nz;
                    total += w;
                }
            grid.Add((x, y), new(x * Step, y * Step, sum / total));
        }
        return grid;
    }

    private static Segment? Crossing(Vector3 a, Vector3 b, Vector3 c, float fa, float fb, float fc)
    {
        if ((fa < 0) == (fb < 0) && (fb < 0) == (fc < 0)) return null;
        if ((fa < 0) == (fb < 0)) return new(Vector3.Lerp(c, a, fc / (fc - fa)), Vector3.Lerp(c, b, fc / (fc - fb)));
        if ((fb < 0) == (fc < 0)) return new(Vector3.Lerp(a, b, fa / (fa - fb)), Vector3.Lerp(a, c, fa / (fa - fc)));
        return new(Vector3.Lerp(b, a, fb / (fb - fa)), Vector3.Lerp(b, c, fb / (fb - fc)));
    }

    private static bool Clip(ref Segment s, float a, float b)
    {
        if (a < 0 && b < 0) return false;
        if ((a < 0) != (b < 0))
        {
            var p = Vector3.Lerp(s.A, s.B, a / (a - b));
            s = a < 0 ? new(p, s.B) : new(s.A, p);
        }
        return true;
    }
}
