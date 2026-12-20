using Xui.Apps.DemoApp.Pages.FaceModels;
using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Tests.DemoApp.HeadFit;

/// <summary>All lengths in mm. Positive X is the tracked left eye, Y up, Z forward.
/// Surface landmarks carry a triangle and barycentric coordinates for reuse on the mesh.</summary>
internal sealed class Anatomy
{
    internal record Hit(Vector3 Point, Triangle Face, Vector3 Barycentric);
    internal record Guide(string Name, Hit?[] Samples);
    internal record Coverage(string Eye, float BearingDegrees, float HalfAngleDegrees, Vector3 AtPlane, bool Limited);
    internal Dictionary<string, Hit> Marks { get; } = [];
    internal Dictionary<string, Vector3> Eyes { get; } = [];
    internal List<Guide> Paths { get; } = [];
    internal List<Coverage> Sight { get; } = [];
    private readonly HeadSurface mesh;
    private readonly List<Triangle>[] rows = Enumerable.Range(0, Top - Bottom + 1).Select(_ => new List<Triangle>()).ToArray();

    internal Anatomy(HeadSurface surface)
    {
        mesh = surface;
        foreach (var t in mesh.Faces)
        {
            float a = P(t.A).Y, b = P(t.B).Y, c = P(t.C).Y;
            for (int j = (int)MathF.Floor(Math.Min(a, Math.Min(b, c))); j <= Math.Max(a, Math.Max(b, c)); j++)
                rows[j - Bottom].Add(t);
        }
        FindNose();
        if (Over(0, 40) is { } forehead)
            Marks.Add("Forehead", forehead);
        foreach (int side in new[] { -1, 1 })
            Side(side);
        if (Marks.TryGetValue("NoseRoot", out var root))
        {
            // Trace over both brows, then return up the bridge. Front projection
            // follows the measured nose rather than taking a chord through it.
            var loop = Sample(960, t =>
            {
                float x = 68 * MathF.Cos(t), y = 6 + 38 * MathF.Sin(t);
                if (y < 0)
                    y += (root.Point.Y + 24) * MathF.Exp(-x * x / 340);
                return Over(x, y);
            });
            Paths.Add(new("VR", loop));
        }
    }

    private Vector3 P(int k) => mesh.Nodes[k].Point;

    // Exact triangle intersection in either XY (front) or ZY (profile).
    // No nearest-point fallback across unsupported areas.
    internal Hit? Over(float x, float y, int side = 0)
    {
        if (y < Bottom || y >= Top)
            return null;
        Hit? hit = null;
        float best = float.NegativeInfinity;
        float X(Vector3 p) => side == 0 ? p.X : p.Z;
        foreach (var t in rows[(int)MathF.Floor(y) - Bottom])
        {
            var a = P(t.A);
            if (Math.Abs(X(a) - x) > 6)
                continue;
            var b = P(t.B) - a;
            var c = P(t.C) - a;
            float dx = x - X(a), dy = y - a.Y;
            float det = X(b) * c.Y - X(c) * b.Y;
            if (Math.Abs(det) < 1e-6f)
                continue;
            float u = (dx * c.Y - dy * X(c)) / det;
            float v = (dy * X(b) - dx * b.Y) / det;
            if (u < -1e-5f || v < -1e-5f || u + v > 1.00001f)
                continue;
            var p = a + u * b + v * c;
            float depth = side == 0 ? p.Z : side * p.X;
            if (depth <= best || side != 0 && depth < 45)
                continue;
            best = depth;
            hit = new(p, t, new(1 - u - v, u, v));
        }
        return hit;
    }

    private void FindNose()
    {
        // Find a local ridge in each row. Average the upper cap of the ridge
        // to avoid jumping between nearly tied pixels on a broad, asymmetric tip.
        var profile = new Dictionary<int, Hit>();
        for (int y = -55; y <= 24; y++)
        {
            var points = Enumerable.Range(-12, 25).Select(x => Over(x, y)).OfType<Hit>().ToArray();
            if (points.Length < 14)
                continue;
            float peak = points.Max(h => h.Point.Z);
            var cap = points.Where(h => h.Point.Z > peak - 1.5f).ToArray();
            float x = cap.Average(h => h.Point.X) * Math.Clamp((10 - y) / 18f, 0, 1);
            if (Over(x, y) is { } hit)
                profile[y] = hit;
        }
        // Regularize the trace only. Return an exact intersection on the skin.
        var scores = new Dictionary<int, float>();
        foreach (int y in profile.Keys)
        {
            float z = 0, mass = 0;
            for (int j = -5; j <= 5; j++)
                if (profile.TryGetValue(y + j, out var h))
                {
                    float w = 6 - Math.Abs(j);
                    z += w * h.Point.Z;
                    mass += w;
                }
            if (mass >= 30)
                scores[y] = z / mass;
        }
        void Mark(string name, int min, int max, int sign)
        {
            var candidates = scores.Keys.Where(y => y >= min && y <= max &&
                scores.ContainsKey(y - 4) && scores.ContainsKey(y + 4) &&
                sign * (scores[y] - scores[y - 4]) > .05f && sign * (scores[y] - scores[y + 4]) > .05f).ToArray();
            if (candidates.Length == 0)
                return;
            int k = candidates.MaxBy(y => sign * scores[y]);
            var window = scores.Keys.Where(y => Math.Abs(y - k) <= 4).ToArray();
            float W(int y) => MathF.Exp(sign * (scores[y] - scores[k]) * 2);
            float y0 = window.Sum(y => W(y) * y) / window.Sum(W);
            float x0 = window.Sum(y => W(y) * profile[y].Point.X) / window.Sum(W);
            if (Over(x0, y0) is { } hit)
                Marks[name] = hit;
        }
        Mark("NoseTip", -48, -12, 1);
        Mark("NoseRoot", -6, 18, -1);
        if (Marks.TryGetValue("NoseTip", out var tip))
        {
            int start = (int)MathF.Ceiling(tip.Point.Y);
            Paths.Add(new("Ridge", Enumerable.Range(start, 63 - start)
                .Select(y => y > 20 ? Over(0, y) : profile.GetValueOrDefault(y)).ToArray()));
        }
    }

    private static Hit?[] Sample(int count, Func<float, Hit?> sample) =>
        Enumerable.Range(0, count + 1).Select(i => sample(i * MathF.Tau / count)).ToArray();

    private void Side(int side)
    {
        string name = side > 0 ? "Left" : "Right";
        float eye = side * mesh.EyeHalfSpan;
        Eyes[name] = new(eye, 0, 0);
        var brow = Enumerable.Range(9, 21).Select(y => Over(eye, y)).OfType<Hit>().ToArray();
        if (brow.Length > 10)
        {
            float peak = brow.Max(h => h.Point.Z);
            float Weight(Hit h) => MathF.Exp((h.Point.Z - peak) * 2);
            float y = brow.Sum(h => h.Point.Y * Weight(h)) / brow.Sum(Weight);
            if (Over(eye, y) is { } mark)
                Marks[name + "Brow"] = mark;
        }
        if (Over(eye, -22) is { } cheek)
            Marks[name + "Cheek"] = cheek;
        if (Over(-38, 0, side) is { } temple)
            Marks[name + "Temple"] = temple;
        Paths.Add(new(name + "Goggle", Sample(288, t =>
            Over(eye + side * (2 + 23 * MathF.Cos(t)), -2 + 17 * MathF.Sin(t)))));
        // Estimate the visible outer ear from lateral prominence relative to
        // the adjacent temple. This cannot identify the canal behind a fold.
        var patch = new List<Vector3>();
        for (int y = -46; y <= 6; y += 2)
        {
            if (Over(-61, y, side) is not { } basePoint)
                continue;
            for (int z = -78; z >= -117; z -= 2)
                if (Over(z, y, side) is { } h && side * (h.Point.X - basePoint.Point.X) > 6)
                    patch.Add(h.Point);
        }
        float endZ = -76, endY = 5;
        if (patch.Count >= 30)
        {
            float centerZ = patch.Average(p => p.Z), centerY = patch.Average(p => p.Y);
            // The mean can land in a real scan gap. Anchor to the closest
            // supported patch sample, keeping the estimate explicitly provisional.
            var closest = patch.MinBy(p => Vector2.DistanceSquared(new(p.Y, p.Z), new(centerY, centerZ)));
            var center = Over(closest.Z, closest.Y, side);
            if (center is not null)
            {
                Marks[name + "EarEstimate"] = center;
                centerZ = center.Point.Z;
                centerY = center.Point.Y;
                endZ = centerZ;
                endY = patch.Max(p => p.Y) + 3;
                Paths.Add(new(name + "Audio", Sample(200, t =>
                    Over(centerZ + 27 * MathF.Cos(t), centerY + 36 * MathF.Sin(t), side))));
            }
        }
        foreach (bool strap in new[] { true, false })
        {
            var line = new List<Hit?>();
            float startY = strap ? 16 : 3;
            var front = Over(side * 59, startY);
            if (front is null)
                continue;
            for (int i = 0; i <= 85; i++)
            {
                float t = i / 85f;
                line.Add(Over(float.Lerp(front.Point.Z, endZ, t), float.Lerp(startY, strap ? endY + 14 : endY, t), side));
            }
            Paths.Add(new(name + (strap ? "Strap" : "Arm"), line.ToArray()));
        }
        TraceSight(name, eye);
    }

    // Geometric envelope for a specified aperture, not a visual-field measurement.
    // Intersect vertical radial half-planes through the pupil with mesh triangles.
    private void TraceSight(string eye, float x)
    {
        const float reach = 15, cap = 75 * MathF.PI / 180;
        var origin = new Vector3(x, 0, 12);
        var near = mesh.Faces.Where(t => Math.Max(P(t.A).Z, Math.Max(P(t.B).Z, P(t.C).Z)) > origin.Z).ToArray();
        for (int i = 0; i < 48; i++)
        {
            float a = MathF.Tau * i / 48;
            var radial = new Vector3(MathF.Cos(a), MathF.Sin(a), 0);
            var cross = new Vector3(-radial.Y, radial.X, 0);
            float limit = MathF.Tan(cap);
            void Edge(Vector3 p, Vector3 q)
            {
                float b = Vector3.Dot(p, cross), c = Vector3.Dot(q, cross);
                if (b * c > 0 || b == c)
                    return;
                var h = Vector3.Lerp(p, q, b / (b - c));
                float r = Vector3.Dot(h, radial);
                if (h.Z > 0 && r > 6)
                    limit = Math.Min(limit, r / h.Z);
            }
            foreach (var t in near)
            {
                var a0 = P(t.A) - origin;
                if (Math.Abs(Vector3.Dot(a0, cross)) > 6)
                    continue;
                var b = P(t.B) - origin;
                var c = P(t.C) - origin;
                Edge(a0, b);
                Edge(b, c);
                Edge(c, a0);
            }
            Sight.Add(new(eye, i * 7.5f, MathF.Atan(limit) * 180 / MathF.PI,
                origin + Vector3.UnitZ * reach + radial * (limit * reach), limit < MathF.Tan(cap)));
        }
    }
}
