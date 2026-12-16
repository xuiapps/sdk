// GJK and impact tolerance follow Box2D v3.2.0 src/distance.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public static partial class ConvexQuery
{
    // B's points are relative to its starting centre. World.Step integrates angle linearly.
    internal static float RotatingFraction(ConvexProxy a, ConvexProxy b, Vector2 delta, float angle, float limit)
    {
        const float slop = .005f;
        float target = MathF.Max(slop, a.Radius + b.Radius - slop);
        Span<Vector2> rotated = stackalloc Vector2[b.Points.Length];
        Span<Vertex> simplex = stackalloc Vertex[3];
        int count = 0;
        float t = 0;
        for (int iteration = 0; iteration < 64; iteration++)
        {
            var rotation = Matrix3x2.CreateRotation(angle * t);
            for (int i = 0; i < rotated.Length; i++)
                rotated[i] = Vector2.Transform(b.Points[i], rotation);
            var shape = new ConvexProxy(rotated);
            var distance = CoreDistance(a, shape, t * delta, simplex, ref count);
            if (distance.Distance <= target + .25f * slop)
                return t == 0 ? limit : t; // Existing contacts belong to the discrete solver.

            var n = distance.Normal;
            float plane = Vector2.Dot(a.Points[a.Support(n)], n) + target;
            float linear = Vector2.Dot(delta, n);
            float advance = limit - t;
            foreach (var r in rotated)
            {
                // For this vertex, projected gap after h is at least gap + speed*h - accel*h*h/2.
                // Its first positive root bounds when the separating plane can first be reached.
                double gap = Vector2.Dot(r + t * delta, n) - plane;
                if (gap <= 0) return t;
                double speed = linear + angle * Body.Cross(r, n);
                double accel = (double)angle * angle * r.Length();
                double root = Math.Sqrt(speed * speed + 2 * accel * gap);
                double safe = speed < 0 ? 2 * gap / (root - speed) :
                    accel > 0 ? (speed + root) / accel : double.PositiveInfinity;
                advance = MathF.Min(advance, (float)safe);
            }
            if (advance >= limit - t) return limit;
            if (t + advance <= t) return t;
            t += advance;
        }
        return t; // Conservative stop if the iteration budget is exhausted.
    }
}
