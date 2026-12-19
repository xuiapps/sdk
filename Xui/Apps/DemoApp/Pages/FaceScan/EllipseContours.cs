using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class EllipseContours
{
    public readonly record struct Segment(Vector3 A, Vector3 B);
    public sealed record RimArc(int FromStation, int ToStation, Vector3 From, Vector3 To,
        float FromRadius, float ToRadius, Segment[] Segments, Segment[] Estimated);
    public Segment[][] Levels { get; private set; } = [];
    public RimArc[] Arcs { get; private set; } = [];
    public RimArc[] InnerArcs { get; private set; } = [];

    // A supported triangular height field allows several crossings at the same angle,
    // including the two flanks of a protruding nose. Empty depth cells stay empty.
    private const float Step = 3;
    private readonly record struct Node(Vector3 Point, float Radius, bool LowConfidence = false);

    internal static EllipseContours Build(FaceGeometryPlan plan, MaskSurface surface,
        (Vector3? Inner, Vector3? Outer) left, (Vector3? Inner, Vector3? Outer) right,
        ControlSurface controlSurface, CancellationToken token)
    {
        float Radius(Vector3 p) => MathF.Sqrt(RawDepthPoints.EllipticalRadiusSquared(plan.ToHead(p) - plan.Origin));
        var grid = DepthGrid(surface.Observations(lowConfidence: false), token);
        var nodes = grid.ToDictionary(kv => kv.Key, kv => new Node(kv.Value, Radius(kv.Value)));
        var levels = Enumerable.Range(1, 5).Select(_ => new List<Segment>()).ToArray();
        var arcs = new List<(RimArc Arc, Vector3 Pivot, List<Segment> Edges)>();
        void AddRim(bool outer, Vector3? leftTemple, Vector3? rightTemple)
        {
            var stations = plan.RimStations(outer, leftTemple, rightTemple);
            var known = Enumerable.Range(0, stations.Length).Where(i => stations[i].HasValue).ToArray();
            for (int i = 0; i < known.Length; i++)
            {
                int from = known[i], to = known[(i + 1) % known.Length];
                var a = stations[from]!.Value;
                var b = stations[to]!.Value;
                // The inner bridge can lie above eye level. Sweep each nose flank
                // about its own eye so the search stays under and beside that eye.
                // The ellipsoidal radius itself always uses the midpoint of both eyes.
                var pivot = Vector3.Zero;
                if (!outer && (from, to) is (0, 1) or (7, 0))
                    pivot.X = (from == 0 ? 1 : -1) * plan.EyeSpan / 2;
                if (Cross(a - pivot, b - pivot) <= 0 && (from + 1) % stations.Length != to) continue;
                arcs.Add((new(from, to, a, b, Radius(a), Radius(b), [], []), pivot, []));
            }
        }
        AddRim(true, left.Outer, right.Outer);
        int outerCount = arcs.Count;
        AddRim(false, left.Inner, right.Inner);

        void Triangle(Node a, Node b, Node c)
        {
            controlSurface.Add(a.Point, b.Point, c.Point);
            for (int i = 0; i < levels.Length; i++)
            {
                float target = RawDepthPoints.HorizontalRadiusMm * (i + 1) / levels.Length;
                if (Crossing(a.Point, b.Point, c.Point, a.Radius - target, b.Radius - target,
                    c.Radius - target) is { } s) levels[i].Add(s);
            }
            for (int index = 0; index < arcs.Count; index++)
            {
                var (arc, pivot, edges) = arcs[index];
                float direction = Math.Sign(Cross(arc.From - pivot, arc.To - pivot));
                if (direction == 0) continue;
                float StartPlane(Vector3 p) => direction * Cross(arc.From - pivot, p - pivot);
                float EndPlane(Vector3 p) => direction * Cross(p - pivot, arc.To - pivot);
                if (StartPlane(a.Point) < 0 && StartPlane(b.Point) < 0 && StartPlane(c.Point) < 0 ||
                    EndPlane(a.Point) < 0 && EndPlane(b.Point) < 0 && EndPlane(c.Point) < 0) continue;
                float Residual(Node n)
                {
                    float d1 = Vector3.Distance(n.Point, arc.From), d2 = Vector3.Distance(n.Point, arc.To);
                    return n.Radius - float.Lerp(arc.FromRadius, arc.ToRadius, d1 / (d1 + d2));
                }
                void Cut(Node u, Node v, Node w, int refinements)
                {
                    if (Crossing(u.Point, v.Point, w.Point, Residual(u), Residual(v), Residual(w)) is not { } edge) return;
                    if (!Clip(ref edge, StartPlane(edge.A), StartPlane(edge.B)) ||
                        !Clip(ref edge, EndPlane(edge.A), EndPlane(edge.B))) return;
                    if (pivot.X != 0)
                    {
                        // When a flank is missing, its ray may still hit the opposite
                        // cheek. Stop at this scan's bridge instead of borrowing that hit.
                        float bridgeX = arc.FromStation == 0 ? arc.From.X : arc.To.X;
                        float side = Math.Sign(pivot.X);
                        if (!Clip(ref edge, side * (edge.A.X - bridgeX), side * (edge.B.X - bridgeX))) return;
                    }
                    // The interpolated radius can bend sharply at an inner landmark.
                    // Subdivide on the measured plane until the crossing matches it.
                    Node At(Vector3 p) => new(p, Radius(p));
                    if (refinements > 0 && (Math.Abs(Residual(At(edge.A))) > .12f ||
                        Math.Abs(Residual(At(edge.B))) > .12f ||
                        Math.Abs(Residual(At((edge.A + edge.B) / 2))) > .12f))
                    {
                        var uv = At((u.Point + v.Point) / 2);
                        var vw = At((v.Point + w.Point) / 2);
                        var wu = At((w.Point + u.Point) / 2);
                        Cut(u, uv, wu, refinements - 1);
                        Cut(uv, v, vw, refinements - 1);
                        Cut(wu, vw, w, refinements - 1);
                        Cut(uv, vw, wu, refinements - 1);
                    }
                    else edges.Add(edge);
                }
                Cut(a, b, c, index < outerCount ? 0 : 3);
            }
        }

        VisitTriangles(nodes, Triangle, token);
        foreach (var ((x, y), a) in nodes)
        {
            bool east = nodes.TryGetValue((x + 1, y), out var b);
            bool north = nodes.TryGetValue((x, y + 1), out var c);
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

        // Supplement only empty hit-test cells. Keep the confidence-filtered contour
        // geometry and prefer its intersections whenever the control has one.
        var weak = DepthGrid(surface.Observations(lowConfidence: true), token);
        int trustedCount = nodes.Count;
        foreach (var (key, p) in weak)
            nodes.TryAdd(key, new(p, Radius(p), LowConfidence: true));
        if (nodes.Count > trustedCount)
        {
            var fallback = new ControlSurface();
            controlSurface.LowConfidence = fallback;
            VisitTriangles(nodes, (a, b, c) =>
            {
                if (a.LowConfidence || b.LowConfidence || c.LowConfidence)
                    fallback.Add(a.Point, b.Point, c.Point);
            }, token);
        }

        var traced = arcs.Select(pair => Trace(pair.Arc, pair.Pivot, pair.Edges)).ToArray();
        return new() { Levels = levels.Select(l => l.ToArray()).ToArray(),
            Arcs = traced[..outerCount], InnerArcs = traced[outerCount..] };
    }

    private static void VisitTriangles(Dictionary<(int X, int Y), Node> nodes, Action<Node, Node, Node> visit,
        CancellationToken token)
    {
        void Triangle(Node a, Node b, Node c)
        {
            if (Math.Max(a.Point.Z, Math.Max(b.Point.Z, c.Point.Z)) -
                Math.Min(a.Point.Z, Math.Min(b.Point.Z, c.Point.Z)) > 13) return;
            visit(a, b, c);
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
        }
        // The diagonally opposite three corners also form a measured triangle when
        // the lower-left cell is absent.
        foreach (var ((x, y), b) in nodes)
            if (!nodes.ContainsKey((x - 1, y)) && nodes.TryGetValue((x, y + 1), out var d) &&
                nodes.TryGetValue((x - 1, y + 1), out var c)) Triangle(b, d, c);
    }

    private static float Cross(Vector3 a, Vector3 b) => a.X * b.Y - a.Y * b.X;

    // March around the rim in order. A shell can cross both nose flanks on the same
    // ray; retain the continuous branch leading between the two known landmarks.
    private static RimArc Trace(RimArc arc, Vector3 pivot, List<Segment> edges)
    {
        var from = arc.From - pivot;
        var to = arc.To - pivot;
        float start = MathF.Atan2(from.Y, from.X);
        float sweep = MathF.Atan2(Cross(from, to), from.X * to.X + from.Y * to.Y);
        int steps = Math.Max(2, (int)MathF.Ceiling(Math.Abs(sweep) * 90 / MathF.PI));
        var measured = new List<Segment>();
        var estimated = new List<Segment>();
        bool inferredStation = (arc.FromStation + 1) % 8 != arc.ToStation;
        var last = arc.From;
        int previous = 0;
        bool Observed(Vector3 p) => edges.Any(e => Vector3.DistanceSquared(p, e.A) < Step * Step * 4 ||
            Vector3.DistanceSquared(p, e.B) < Step * Step * 4);
        bool fromObserved = Observed(arc.From), toObserved = Observed(arc.To);
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            var next = arc.To;
            if (i < steps)
            {
                var guide = Vector3.Lerp(arc.From, arc.To, t);
                float angle = start + t * sweep;
                var ray = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0);
                float best = float.PositiveInfinity;
                foreach (var e in edges)
                {
                    float a = Cross(ray, e.A - pivot), b = Cross(ray, e.B - pivot);
                    if (a * b > 0 || a == b) continue;
                    var point = Vector3.Lerp(e.A, e.B, a / (a - b));
                    float score = Vector3.DistanceSquared(point, last) + .25f * Vector3.DistanceSquared(point, guide);
                    if (score >= best) continue;
                    best = score;
                    next = point;
                }
                if (!float.IsFinite(best)) continue;
            }
            bool supported = !inferredStation && i == previous + 1 && Vector3.DistanceSquared(last, next) <= 100 &&
                (previous != 0 || fromObserved) && (i != steps || toObserved);
            (supported ? measured : estimated).Add(new(last, next));
            last = next;
            previous = i;
        }
        return arc with { Segments = measured.ToArray(), Estimated = estimated.ToArray() };
    }

    private static Dictionary<(int X, int Y), Vector3> DepthGrid(
        IEnumerable<(Vector3 Point, float Weight)> observations, CancellationToken token)
    {
        var bins = new Dictionary<(int, int), List<(float Depth, float Weight)>>();
        foreach (var (p, weight) in observations)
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
