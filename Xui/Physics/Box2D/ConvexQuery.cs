// Adapted from Box2D v3.2.0, src/distance.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using static System.Numerics.Vector2;

namespace Xui.Physics.Box2D;

/// <summary>A convex hull of support points expanded by Radius. Supply both proxies in the same frame.</summary>
public readonly ref struct ConvexProxy
{
    internal readonly ReadOnlySpan<Vector2> Points;
    public readonly float Radius;

    public ConvexProxy(ReadOnlySpan<Vector2> points, float radius = 0)
    {
        if (points.Length is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(points));
        if (!(radius >= 0 && float.IsFinite(radius))) throw new ArgumentOutOfRangeException(nameof(radius));
        foreach (var point in points)
            if (!float.IsFinite(point.X) || !float.IsFinite(point.Y)) throw new ArgumentOutOfRangeException(nameof(points));
        Points = points;
        Radius = radius;
    }

    internal int Support(Vector2 direction)
    {
        int best = 0;
        float value = Dot(Points[0], direction);
        for (int i = 1; i < Points.Length; i++)
        {
            float candidate = Dot(Points[i], direction);
            if (candidate > value) { value = candidate; best = i; }
        }
        return best;
    }
}

public readonly record struct ConvexDistance(float Distance, Vector2 PointA, Vector2 PointB, Vector2 Normal);

public static partial class ConvexQuery
{
    private struct Vertex(int i, int j, Vector2 a, Vector2 b)
    {
        public int I = i, J = j;
        public Vector2 A = a, B = b, W = a - b;
        public float Weight = 1;
    }

    public static ConvexDistance Distance(ConvexProxy a, ConvexProxy b)
    {
        Span<Vertex> simplex = stackalloc Vertex[3];
        int count = 0;
        var core = CoreDistance(a, b, default, simplex, ref count);
        return new(MathF.Max(0, core.Distance - a.Radius - b.Radius),
            core.PointA + a.Radius * core.Normal, core.PointB - b.Radius * core.Normal, core.Normal);
    }

    /// <summary>Translate B against stationary A. The hit point lies on A and the normal points towards B.</summary>
    public static CastResult Cast(ConvexProxy a, ConvexProxy b, Vector2 translation,
        float maxFraction = 1, bool canEncroach = false)
    {
        if (!float.IsFinite(translation.X) || !float.IsFinite(translation.Y))
            throw new ArgumentOutOfRangeException(nameof(translation));
        if (!(float.IsFinite(maxFraction) && maxFraction >= 0)) throw new ArgumentOutOfRangeException(nameof(maxFraction));
        const float slop = .005f;
        float target = MathF.Max(slop, a.Radius + b.Radius - slop);
        float fraction = 0;
        Span<Vertex> simplex = stackalloc Vertex[3];
        int count = 0;
        for (int i = 0; i < 20; i++)
        {
            var d = CoreDistance(a, b, fraction * translation, simplex, ref count);
            if (d.Distance < target + .25f * slop)
            {
                if (i > 0) return new(true, d.Normal, d.PointA + a.Radius * d.Normal, fraction);
                if (!canEncroach || d.Distance <= 2 * slop)
                    return new(true, default, .5f * (d.PointA + a.Radius * d.Normal + d.PointB - b.Radius * d.Normal), 0);
                target = d.Distance - slop;
            }
            float approach = Dot(translation, d.Normal);
            if (approach >= 0) return default;
            fraction += (target - d.Distance) / approach;
            if (fraction >= maxFraction) return default;
        }
        return default;
    }

    internal static bool SweptOverlap(ConvexProxy a, ConvexProxy b, Vector2 offset, Vector2 sweep)
    {
        Span<Vertex> simplex = stackalloc Vertex[3];
        int count = 0;
        var core = CoreDistance(a, b, offset, simplex, ref count, sweep);
        return core.Distance - a.Radius - b.Radius < 10f / 8388608f;
    }

    private static ConvexDistance CoreDistance(ConvexProxy a, ConvexProxy b, Vector2 offset,
        Span<Vertex> simplex, ref int count, Vector2 sweep = default)
    {
        if (a.Points.IsEmpty || b.Points.IsEmpty) throw new ArgumentException("Both proxies need support points.");
        if (count == 0) { simplex[0] = new(0, 0, a.Points[0], b.Points[0] + offset); count = 1; }
        else for (int i = 0; i < count; i++)
        {
            int ia = simplex[i].I, ib = simplex[i].J;
            var pointB = ib < b.Points.Length ? b.Points[ib] + offset : b.Points[ib - b.Points.Length] + offset + sweep;
            simplex[i] = new(ia, ib, a.Points[ia], pointB);
        }

        Span<(int, int)> saved = stackalloc (int, int)[3];
        Vector2 direction = default;
        for (int iteration = 0; iteration < 20; iteration++)
        {
            int previous = count;
            for (int i = 0; i < count; i++) saved[i] = (simplex[i].I, simplex[i].J);
            direction = Reduce(simplex, ref count);
            if (count == 3 || direction.LengthSquared() < 1.17549435e-35f) break;
            int ia = a.Support(direction), ib = b.Support(-direction);
            var pointB = b.Points[ib] + offset;
            // The swept core is the convex hull of B at the ends of its translation.
            if (sweep != default && Dot(direction, sweep) < 0)
            {
                ib += b.Points.Length;
                pointB += sweep;
            }
            if (saved[..previous].Contains((ia, ib))) break;
            simplex[count++] = new(ia, ib, a.Points[ia], pointB);
            if (iteration == 19) direction = Reduce(simplex, ref count);
        }

        Vector2 pa = default, pb = default;
        for (int i = 0; i < count; i++)
        {
            pa += simplex[i].Weight * simplex[i].A;
            pb += simplex[i].Weight * simplex[i].B;
        }
        if (count == 3) return new(0, pa, pa, default);
        var normal = PhysicsMath.Normalize(direction, out float length);
        return new(length == 0 ? 0 : Vector2.Distance(pa, pb), pa, pb, normal);
    }

    // Voronoi regions of the simplex, in upstream tie-breaking order.
    private static Vector2 Reduce(Span<Vertex> s, ref int count)
    {
        var a = s[0];
        if (count == 1) return -a.W;
        var b = s[1];
        var ab = b.W - a.W;
        float abA = Dot(b.W, ab), abB = -Dot(a.W, ab);
        if (count == 2)
        {
            if (abB <= 0) return Point(s, ref count, a);
            if (abA <= 0) return Point(s, ref count, b);
            return Edge(s, ref count, a, b, abA, abB);
        }
        var c = s[2];
        var ac = c.W - a.W;
        var bc = c.W - b.W;
        float acA = Dot(c.W, ac), acC = -Dot(a.W, ac);
        float bcB = Dot(c.W, bc), bcC = -Dot(b.W, bc);
        float area = Body.Cross(ab, ac);
        float wa = area * Body.Cross(b.W, c.W), wb = area * Body.Cross(c.W, a.W), wc = area * Body.Cross(a.W, b.W);
        if (abB <= 0 && acC <= 0) return Point(s, ref count, a);
        if (abA > 0 && abB > 0 && wc <= 0) return Edge(s, ref count, a, b, abA, abB);
        if (acA > 0 && acC > 0 && wb <= 0) return Edge(s, ref count, a, c, acA, acC);
        if (abA <= 0 && bcC <= 0) return Point(s, ref count, b);
        if (acA <= 0 && bcB <= 0) return Point(s, ref count, c);
        if (bcB > 0 && bcC > 0 && wa <= 0) return Edge(s, ref count, c, b, bcC, bcB);
        float inv = 1 / (wa + wb + wc);
        s[0].Weight = wa * inv;
        s[1].Weight = wb * inv;
        s[2].Weight = wc * inv;
        return default;
    }

    private static Vector2 Point(Span<Vertex> s, ref int count, Vertex a)
    {
        a.Weight = 1;
        s[0] = a;
        count = 1;
        return -a.W;
    }

    private static Vector2 Edge(Span<Vertex> s, ref int count, Vertex a, Vertex b, float wa, float wb)
    {
        float inv = 1 / (wa + wb);
        a.Weight = wa * inv;
        b.Weight = wb * inv;
        s[0] = a;
        s[1] = b;
        count = 2;
        var edge = b.W - a.W;
        return Body.Cross(a.W + b.W, edge) * new Vector2(-edge.Y, edge.X);
    }
}
