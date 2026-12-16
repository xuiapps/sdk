// GJK and impact tolerance follow Box2D v3.2.0 src/distance.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public static partial class ConvexQuery
{
    // B's points are relative to its starting centre. World.Step integrates angle linearly.
    internal static float RotatingFraction(ConvexProxy a, ConvexProxy b, Vector2 delta, float angle, float limit)
        => AngularFraction(a, b, default, delta, 0, angle, limit, true);

    // Support points are relative to each rotation centre, offset points from A's centre to B's.
    internal static float AngularFraction(ConvexProxy a, ConvexProxy b, Vector2 offset, Vector2 delta,
        float angleA, float angleB, float limit, bool skipStartingContact)
    {
        const float slop = .005f;
        float target = MathF.Max(slop, a.Radius + b.Radius - slop);
        Span<Vector2> pointsA = stackalloc Vector2[a.Points.Length];
        Span<Vector2> pointsB = stackalloc Vector2[b.Points.Length];
        Span<Vertex> simplex = stackalloc Vertex[3];
        int count = 0;
        float t = 0;
        for (int iteration = 0; iteration < 64; iteration++)
        {
            Rotate(a.Points, pointsA, angleA * t);
            Rotate(b.Points, pointsB, angleB * t);
            var shapeA = new ConvexProxy(pointsA);
            var shift = offset + t * delta;
            var distance = CoreDistance(shapeA, new ConvexProxy(pointsB), shift, simplex, ref count);
            if (distance.Distance <= target + .25f * slop)
            {
                if (t > 0) return t;
                // At a previous stop, accept the contact only if the new velocities close the gap.
                float closing = Vector2.Dot(delta, distance.Normal)
                    + angleB * Body.Cross(distance.PointB - shift, distance.Normal)
                    - angleA * Body.Cross(distance.PointA, distance.Normal);
                if (!skipStartingContact && closing < 0) return 0;
                var initial = new Witness(0, distance.Distance, distance.PointA, distance.PointB - shift);
                if (!FindDeparture(a, b, initial, offset, delta, angleA, angleB, limit,
                    target + .75f * slop, .25f * slop, out t)) return t;
                count = 0;
                continue;
            }

            var n = distance.Normal;
            float linear = Vector2.Dot(delta, n);
            float advance = limit - t;
            // A fixed-orientation shape keeps the same support point along this plane.
            int firstA = angleA == 0 ? shapeA.Support(n) : 0;
            int endA = angleA == 0 ? firstA + 1 : pointsA.Length;
            for (int i = firstA; i < endA; i++)
            {
                var ra = pointsA[i];
                double speedA = angleA * Body.Cross(ra, n);
                double accelA = (double)angleA * angleA * ra.Length();
                foreach (var rb in pointsB)
                {
                    double gap = Vector2.Dot(rb + shift - ra, n) - target;
                    if (gap <= 0) return t;
                    double speed = linear + angleB * Body.Cross(rb, n) - speedA;
                    double accel = accelA + (double)angleB * angleB * rb.Length();
                    // gap + speed*h - accel*h*h/2 bounds the projected gap from below.
                    double root = Math.Sqrt(speed * speed + 2 * accel * gap);
                    double safe = speed < 0 ? 2 * gap / (root - speed) :
                        accel > 0 ? (speed + root) / accel : double.PositiveInfinity;
                    advance = MathF.Min(advance, (float)safe);
                }
            }
            if (advance >= limit - t) return limit;
            if (t + advance <= t) return t;
            t += advance;
        }
        return t; // Conservative stop if the iteration budget is exhausted.
    }

    private readonly record struct Witness(float Time, float Gap, Vector2 A, Vector2 B);

    // Search left-to-right: even a complete turn can have identical endpoint poses.
    private static bool FindDeparture(ConvexProxy a, ConvexProxy b, Witness left, Vector2 offset, Vector2 delta,
        float angleA, float angleB, float limit, float clearance, float tolerance, out float fraction)
    {
        Span<Vector2> pa = stackalloc Vector2[a.Points.Length];
        Span<Vector2> pb = stackalloc Vector2[b.Points.Length];
        Span<Witness> pending = stackalloc Witness[32];
        float speed = delta.Length() + RotationalSpeed(a.Points, angleA) + RotationalSpeed(b.Points, angleB);
        pending[0] = Measure(a, b, pa, pb, offset, delta, angleA, angleB, limit);
        int depth = 1, probes = 2;
        while (depth > 0)
        {
            var right = pending[depth - 1];
            float width = right.Time - left.Time;
            if (right.Gap > clearance && width * speed <= right.Gap - (clearance - 2 * tolerance))
            {
                fraction = right.Time;
                return true;
            }
            // Interpolate the two witnesses inside each convex core. Their separation
            // bounds the true distance above. Linear centre travel contributes no chord error.
            float bound = MathF.Max(left.Gap, right.Gap)
                + ChordError(left.A, right.A, width * angleA)
                + ChordError(left.B, right.B, width * angleB);
            if (right.Gap <= clearance && bound <= clearance + tolerance)
            {
                depth--;
                left = right;
                continue;
            }
            float mid = left.Time + .5f * width;
            if (probes++ >= 256 || depth == pending.Length || mid <= left.Time || mid >= right.Time)
            {
                fraction = left.Time; // Unresolved interval: clip conservatively.
                return false;
            }
            pending[depth++] = Measure(a, b, pa, pb, offset, delta, angleA, angleB, mid);
        }
        fraction = limit;
        return false;
    }

    private static float RotationalSpeed(ReadOnlySpan<Vector2> points, float angle)
    {
        float radiusSquared = 0;
        if (angle != 0)
            foreach (var point in points) radiusSquared = MathF.Max(radiusSquared, point.LengthSquared());
        return MathF.Abs(angle) * MathF.Sqrt(radiusSquared);
    }

    private static float ChordError(Vector2 start, Vector2 end, float angle)
    {
        if (angle == 0) return 0;
        // A twice differentiable curve deviates from its chord by at most max|f''| / 8
        // on [0,1]. Here f(u) rotates a linearly interpolated local witness.
        return (angle * angle * MathF.Max(start.Length(), end.Length())
            + 2 * MathF.Abs(angle) * Vector2.Distance(start, end)) / 8;
    }

    private static Witness Measure(ConvexProxy a, ConvexProxy b, Span<Vector2> pa, Span<Vector2> pb,
        Vector2 offset, Vector2 delta, float angleA, float angleB, float time)
    {
        Rotate(a.Points, pa, time * angleA);
        Rotate(b.Points, pb, time * angleB);
        var shift = offset + time * delta;
        Span<Vertex> simplex = stackalloc Vertex[3];
        int count = 0;
        var d = CoreDistance(new(pa), new(pb), shift, simplex, ref count);
        return new(time, d.Distance, Vector2.Transform(d.PointA, Matrix3x2.CreateRotation(-time * angleA)),
            Vector2.Transform(d.PointB - shift, Matrix3x2.CreateRotation(-time * angleB)));
    }

    private static void Rotate(ReadOnlySpan<Vector2> source, Span<Vector2> result, float angle)
    {
        if (angle == 0) { source.CopyTo(result); return; }
        var rotation = Matrix3x2.CreateRotation(angle);
        for (int i = 0; i < source.Length; i++) result[i] = Vector2.Transform(source[i], rotation);
    }
}
