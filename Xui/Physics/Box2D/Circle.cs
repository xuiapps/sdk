// Ported from Box2D v3.2.0, src/geometry.c and include/box2d/math_functions.h.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-FileCopyrightText: 2026 Erin Catto (collision.h)
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A ray uses a translation vector, with its endpoint at Origin + MaxFraction * Translation.</summary>
public readonly record struct Ray(Vector2 Origin, Vector2 Translation, float MaxFraction = 1);

public readonly record struct CastResult(bool Hit, Vector2 Normal, Vector2 Point, float Fraction);
public readonly record struct MassData(float Mass, Vector2 Center, float RotationalInertia);

public readonly record struct Circle(Vector2 Center, float Radius)
{
    public bool Contains(Vector2 point) => Vector2.DistanceSquared(point, Center) <= Radius * Radius;

    public MassData ComputeMass(float density)
    {
        float rr = Radius * Radius;
        float mass = density * MathF.PI * rr;
        return new(mass, Center, mass * .5f * rr);
    }

    /// <summary>An initial overlap returns the origin, a zero normal and a fraction of zero.</summary>
    public CastResult CastRay(Ray ray)
    {
        Vector2 start = ray.Origin - Center;
        float rr = Radius * Radius;
        Vector2 direction = PhysicsMath.Normalize(ray.Translation, out float length);
        if (length != 0)
        {
            float projection = -Vector2.Dot(start, direction);
            Vector2 closest = start + projection * direction;
            float cc = closest.LengthSquared();
            if (cc > rr) return default;
            float distance = projection - MathF.Sqrt(rr - cc);
            if (distance >= 0 && distance <= ray.MaxFraction * length)
            {
                Vector2 normal = PhysicsMath.Normalize(start + distance * direction, out _);
                return new(true, normal, Center + Radius * normal, distance / length);
            }
        }
        return start.LengthSquared() < rr ? new(true, default, ray.Origin, 0) : default;
    }
}

internal static class PhysicsMath
{
    internal static Vector2 Normalize(Vector2 vector, out float length)
    {
        // Box2D uses 1000 * FLT_MIN (smallest positive normal float).
        float squared = vector.LengthSquared();
        if (squared > 1000 * 1.17549435e-38f)
        {
            length = MathF.Sqrt(squared);
            return (1 / length) * vector;
        }
        length = 0;
        return default;
    }
}
