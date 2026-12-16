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
                if (skipStartingContact) return limit;
                // At a previous stop, accept the contact only if the new velocities close the gap.
                float closing = Vector2.Dot(delta, distance.Normal)
                    + angleB * Body.Cross(distance.PointB - shift, distance.Normal)
                    - angleA * Body.Cross(distance.PointA, distance.Normal);
                return closing < 0 ? 0 : limit;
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

    private static void Rotate(ReadOnlySpan<Vector2> source, Span<Vector2> result, float angle)
    {
        if (angle == 0) { source.CopyTo(result); return; }
        var rotation = Matrix3x2.CreateRotation(angle);
        for (int i = 0; i < source.Length; i++) result[i] = Vector2.Transform(source[i], rotation);
    }
}
