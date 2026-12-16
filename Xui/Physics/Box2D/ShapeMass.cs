// Ported from Box2D v3.2.0 src/geometry.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public static class ShapeMass
{
    /// <summary>Compute mass, centroid and inertia about the centroid for an ordered convex core.
    /// Rounded polygon mass uses the upstream offset-vertex approximation.</summary>
    public static MassData Compute(ConvexProxy shape, float density)
    {
        if (!(density >= 0 && float.IsFinite(density))) throw new ArgumentOutOfRangeException(nameof(density));
        var points = shape.Points;
        if (points.IsEmpty) throw new ArgumentException("Supply at least one core point.", nameof(shape));
        if (points.Length == 1) return new Circle(points[0], shape.Radius).ComputeMass(density);
        if (points.Length == 2)
        {
            float length = Vector2.Distance(points[0], points[1]), r = shape.Radius;
            float disk = density * MathF.PI * r * r, bar = density * 2 * r * length;
            float half = length / 2, centroid = 4 * r / (3 * MathF.PI);
            float inertia = disk * (.5f * r * r + half * half + 2 * half * centroid)
                + bar * (4 * r * r + length * length) / 12;
            return new(disk + bar, .5f * (points[0] + points[1]), inertia);
        }
        if (!ConvexHull.IsValid(points)) throw new ArgumentException("Supply a validated counterclockwise hull.", nameof(shape));
        Span<Vector2> vertices = stackalloc Vector2[points.Length];
        points.CopyTo(vertices);
        if (shape.Radius > 0)
        {
            var previous = Normal(points[^1], points[0]);
            for (int i = 0; i < points.Length; i++)
            {
                var next = Normal(points[i], points[(i+1) % points.Length]);
                vertices[i] += 1.412f * shape.Radius * PhysicsMath.Normalize(previous + next, out _);
                previous = next;
            }
        }

        Vector2 center = default;
        float area = 0, moment = 0;
        for (int i = 1; i < vertices.Length - 1; i++)
        {
            var a = vertices[i] - vertices[0];
            var b = vertices[i+1] - vertices[0];
            float cross = Body.Cross(a, b);
            area += .5f * cross;
            center += (cross / 6) * (a + b);
            moment += (cross / 12) * (a.LengthSquared() + Vector2.Dot(a,b) + b.LengthSquared());
        }
        center /= area;
        float mass = density * area;
        return new(mass, vertices[0] + center, density * moment - mass * center.LengthSquared());
    }

    private static Vector2 Normal(Vector2 a, Vector2 b) => PhysicsMath.Normalize(-Body.Perp(b-a), out _);
}

public sealed partial class Body
{
    internal Body(Vector2 origin, ReadOnlySpan<Vector2> hull, float radius, MassData data) : this(origin, hull, 0)
    {
        var offset = origin + data.Center - Position;
        Position = origin + data.Center;
        HalfSize = default;
        for (int i = 0; i < local!.Length; i++)
        {
            local[i] -= offset;
            HalfSize = Vector2.Max(HalfSize, Vector2.Abs(local[i]));
        }
        HalfSize += new Vector2(radius);
        Radius = radius;
        if (data.Mass <= 0) return;
        InvMass = 1 / data.Mass;
        InvInertia = 1 / data.RotationalInertia;
    }
}

public sealed partial class World
{
    public Body AddRoundedHull(Vector2 origin, ReadOnlySpan<Vector2> points, float radius, float density, bool isSensor = false)
    {
        Span<Vector2> hull = stackalloc Vector2[ConvexHull.MaxPoints];
        int n = ConvexHull.Compute(points,hull);
        if (n == 0) throw new ArgumentException("The points do not span a convex area.", nameof(points));
        var core = hull[..n];
        var mass = ShapeMass.Compute(new(core, radius), density);
        if (!float.IsFinite((origin + mass.Center).LengthSquared()) ||
            !float.IsFinite(mass.Mass) || !float.IsFinite(mass.RotationalInertia) ||
            (density > 0 && (mass.Mass <= 0 || mass.RotationalInertia <= 0)))
            throw new ArgumentException("The hull must have representable mass properties.");
        return Register(new Body(origin, core, radius, mass), isSensor);
    }
}
