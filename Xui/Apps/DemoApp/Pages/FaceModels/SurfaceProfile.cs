using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>All lengths in mm. Positive X is the tracked left eye, Y up, Z forward.
/// Surface landmarks carry a triangle and barycentric coordinates for reuse on the mesh.</summary>
internal class SurfaceProfile
{
    internal record Hit(Vector3 Point, Triangle Face, Vector3 Barycentric);
    internal record Guide(string Name, Hit?[] Samples);
    internal Dictionary<string, Hit> Marks { get; } = [];
    internal List<Guide> Paths { get; } = [];
    protected readonly HeadSurface mesh;
    private readonly float maxReach;
    private readonly List<Triangle>[] rows = Enumerable.Range(0, Top - Bottom + 1).Select(_ => new List<Triangle>()).ToArray();

    internal SurfaceProfile(HeadSurface surface)
    {
        mesh = surface;
        foreach (var t in mesh.Faces)
        {
            maxReach = Math.Max(maxReach, Math.Max(Vector3.Distance(P(t.A), P(t.B)), Vector3.Distance(P(t.A), P(t.C))));
            float a = P(t.A).Y, b = P(t.B).Y, c = P(t.C).Y;
            for (int j = (int)MathF.Floor(Math.Min(a, Math.Min(b, c))); j <= Math.Max(a, Math.Max(b, c)); j++)
                rows[j - Bottom].Add(t);
        }
        FindNose();
    }

    protected Vector3 P(int k) => mesh.Nodes[k].Point;

    // Exact triangle intersection in either XY (front) or ZY (profile).
    // No nearest-point fallback across unsupported areas.
    internal Hit? Over(float x, float y, int side = 0) => side == 0
        ? Intersect(x, y, Vector3.UnitX, Vector3.UnitZ, float.NegativeInfinity)
        : Intersect(x, y, Vector3.UnitZ, side * Vector3.UnitX, 45);

    // Follow the same projection around the temples as the reconstruction.
    // Only return a point if the ray intersects a measured triangle.
    internal Vector3? Snap(Vector3 point)
    {
        var origin = ProjectionOrigin(point);
        var direction = Math.Abs(point.X) <= Flat ? Vector3.UnitZ : Vector3.Normalize(point - origin);
        var across = Vector3.Cross(Vector3.UnitY, direction);
        return Intersect(Vector3.Dot(point, across), point.Y, across, direction, Vector3.Dot(origin, direction))?.Point;
    }

    // A front-facing ray can hit the far lip of a steep nose. Search the
    // local measured triangles in 3D, including their edges at coverage gaps.
    internal Vector3? Closest(Vector3 point, float radius, float excludeEyes = 0)
    {
        float best = radius * radius;
        // Every point of a measured triangle is at most maxReach from A.
        // Reject distant faces before fetching the other vertices on each sweep.
        float reachSquared = (radius + maxReach) * (radius + maxReach);
        Vector3? result = null;
        int first = Math.Max(Bottom, (int)MathF.Floor(point.Y - radius));
        int last = Math.Min(Top, (int)MathF.Floor(point.Y + radius));
        for (int row = first; row <= last; row++)
        foreach (var t in rows[row - Bottom])
        {
            var a = P(t.A);
            if (Vector3.DistanceSquared(a, point) > reachSquared) continue;
            var b = P(t.B);
            var c = P(t.C);
            // Each triangle may occur in multiple rows. Visit only its first
            // row in the search interval.
            if (row > first && Math.Min(a.Y, Math.Min(b.Y, c.Y)) < row) continue;
            var min = Vector3.Min(a, Vector3.Min(b, c));
            var max = Vector3.Max(a, Vector3.Max(b, c));
            if (Vector3.DistanceSquared(point, Vector3.Clamp(point, min, max)) > best) continue;
            var nearest = ClosestOnTriangle(point, a, b, c);
            float distance = Vector3.DistanceSquared(point, nearest);
            if (distance <= best && (excludeEyes <= 0 || mesh.EyeDistance(nearest) > excludeEyes))
                (best, result) = (distance, nearest);
        }
        return result;
    }

    internal static Vector3 ClosestOnTriangle(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
    {
        var normal = Vector3.Cross(b - a, c - a);
        float area = normal.LengthSquared();
        if (area > 1e-10f &&
            Vector3.Dot(Vector3.Cross(b - a, point - a), normal) >= 0 &&
            Vector3.Dot(Vector3.Cross(c - b, point - b), normal) >= 0 &&
            Vector3.Dot(Vector3.Cross(a - c, point - c), normal) >= 0)
            return point - normal * (Vector3.Dot(point - a, normal) / area);

        float best = float.PositiveInfinity;
        Vector3 result = default;
        Edge(a, b); Edge(b, c); Edge(c, a);
        return result;

        void Edge(Vector3 a, Vector3 b)
        {
            var d = b - a;
            float length = d.LengthSquared();
            Test(length < 1e-10f ? a : a + d * Math.Clamp(Vector3.Dot(point - a, d) / length, 0, 1));
        }

        void Test(Vector3 p)
        {
            float distance = Vector3.DistanceSquared(point, p);
            if (distance <= best) (best, result) = (distance, p);
        }
    }

    private Hit? Intersect(float x, float y, Vector3 across, Vector3 forward, float minimum)
    {
        if (y < Bottom || y >= Top)
            return null;
        Hit? hit = null;
        float best = float.NegativeInfinity;
        float X(Vector3 p) => Vector3.Dot(p, across);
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
            float depth = Vector3.Dot(p, forward);
            if (depth <= best || depth < minimum)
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

}
