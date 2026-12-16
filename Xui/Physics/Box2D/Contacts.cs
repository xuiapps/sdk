// Ported from Box2D v3.2.0, src/manifold.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-FileCopyrightText: 2026 Erin Catto (collision.h)
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A capsule has two distinct cap centres and a shared radius.</summary>
public readonly record struct Capsule(Vector2 Center1, Vector2 Center2, float Radius);

/// <summary>Rigid transform from shape B into shape A's local frame. Cos and Sin represent a unit rotation.</summary>
public readonly record struct Transform(Vector2 Translation, float Cos, float Sin)
{
    public static Transform Identity => new(default, 1, 0);
    public Vector2 Apply(Vector2 p) => new(
        (Cos * p.X - Sin * p.Y) + Translation.X,
        (Sin * p.X + Cos * p.Y) + Translation.Y);
}

public readonly record struct ManifoldPoint(Vector2 Point, float Separation, ushort Id);

/// <summary>Points and normal are in shape A's frame. Only the first Count points are active.</summary>
public readonly record struct LocalManifold(Vector2 Normal, ManifoldPoint First, ManifoldPoint Second, int Count);

public static class Contacts
{
    // Native defaults with one length unit per metre.
    private const float SpeculativeDistance = 4 * .005f;

    public static LocalManifold Collide(Circle a, Circle b, Transform bToA) =>
        FromCenters(a.Center, a.Radius, bToA.Apply(b.Center), b.Radius);

    public static LocalManifold Collide(Capsule a, Circle b, Transform bToA)
    {
        Vector2 center = bToA.Apply(b.Center);
        Vector2 edge = a.Center2 - a.Center1;
        float s1 = Vector2.Dot(center - a.Center1, edge);
        float s2 = Vector2.Dot(a.Center2 - center, edge);
        Vector2 closest;
        if (s1 < 0) closest = a.Center1;
        else if (s2 < 0) closest = a.Center2;
        else closest = a.Center1 + (s1 / edge.LengthSquared()) * edge;
        return FromCenters(closest, a.Radius, center, b.Radius);
    }

    private static LocalManifold FromCenters(Vector2 a, float radiusA, Vector2 b, float radiusB)
    {
        Vector2 normal = PhysicsMath.Normalize(b - a, out float distance);
        float separation = distance - radiusA - radiusB;
        if (separation > SpeculativeDistance) return default;
        Vector2 pointA = a + radiusA * normal;
        Vector2 pointB = b - radiusB * normal;
        return new(normal, new(.5f * pointA + .5f * pointB, separation, 0), default, 1);
    }
}
