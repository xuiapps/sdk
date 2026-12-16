// Ported from Box2D v3.2.0 src/mover.c.
// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A unit normal and signed plane offset in the mover's displacement space.</summary>
public struct CollisionPlane(Vector2 normal, float offset, float pushLimit = float.MaxValue, bool clipVelocity = true)
{
    public Vector2 Normal = normal;
    public float Offset = offset;
    public float PushLimit = pushLimit;
    public bool ClipVelocity = clipVelocity;
    public float Push { get; internal set; }
}

public readonly record struct PlaneSolution(Vector2 Delta, int Iterations);

/// <summary>Project a character displacement against its collision planes, then clip its velocity.</summary>
public static class CharacterMover
{
    public static PlaneSolution Solve(Vector2 targetDelta, Span<CollisionPlane> planes)
    {
        foreach (ref var plane in planes)
        {
            if (!(MathF.Abs(plane.Normal.LengthSquared() - 1) < .001f && float.IsFinite(plane.Offset) && plane.PushLimit >= 0))
                throw new ArgumentException("Supply unit normals, finite offsets and nonnegative push limits.", nameof(planes));
            plane.Push = 0;
        }
        var delta = targetDelta;
        int iteration = 0;
        for (; iteration < 20; iteration++)
        {
            float totalPush = 0;
            foreach (ref var plane in planes)
            {
                float separation = Vector2.Dot(plane.Normal, delta) - plane.Offset + .005f;
                float previous = plane.Push;
                plane.Push = Math.Clamp(previous - separation, 0, plane.PushLimit);
                float change = plane.Push - previous;
                delta += change * plane.Normal;
                totalPush += MathF.Abs(change);
            }
            if (totalPush < .005f) break;
        }
        return new(delta, iteration);
    }

    public static Vector2 ClipVelocity(Vector2 velocity, ReadOnlySpan<CollisionPlane> planes)
    {
        foreach (ref readonly var plane in planes)
            if (plane.Push != 0 && plane.ClipVelocity)
                velocity -= MathF.Min(0, Vector2.Dot(velocity, plane.Normal)) * plane.Normal;
        return velocity;
    }
}
