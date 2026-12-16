// Capsule inertia adapted from Box2D v3.2.0 src/geometry.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    /// <summary>Radius around the shape's core vertices, in metres.</summary>
    public float Radius { get; }

    /// <summary>Coefficient of restitution. The world uses the larger value from a contacting pair.</summary>
    public float Restitution
    {
        get;
        set => field = value >= 0 && float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    internal Body(Vector2 start, Vector2 end, float radius, float mass, bool chain = false)
    {
        if (!chain && !(radius > 0 && float.IsFinite(radius))) throw new ArgumentOutOfRangeException(nameof(radius));
        if (!(mass >= 0 && float.IsFinite(mass))) throw new ArgumentOutOfRangeException(nameof(mass));
        Vector2 axis = end - start;
        float length = axis.Length();
        if (!float.IsFinite(length)) throw new ArgumentException("Cap centres must have finite separation.");
        Position = start + .5f * axis;
        Radius = radius;
        float half = .5f * length;
        HalfSize = .5f * Vector2.Abs(axis) + new Vector2(radius);
        local = length == 0 ? [Vector2.Zero] : [-.5f * axis, .5f * axis];
        Vector2 normal = length == 0 ? default : -Perp(axis) / length;
        localNormals = length == 0 ? [Vector2.Zero] : [normal, -normal];
        corners = new Vector2[local.Length];
        normals = new Vector2[local.Length];
        if (mass == 0) return;
        float rr = radius * radius;
        float diskArea = MathF.PI * rr;
        float rectangleArea = 2 * radius * length;
        float centroid = 4 * radius / (3 * MathF.PI);
        float inertia = diskArea * (.5f * rr + half * half + 2 * half * centroid)
            + rectangleArea * (4 * rr + length * length) / 12;
        InvMass = 1 / mass;
        InvInertia = (diskArea + rectangleArea) / (mass * inertia);
    }
}
