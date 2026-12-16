// Static-scene sweep and centroid fallback adapted from Box2D v3.2.0, src/solver.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    internal float MinimumExtent, MaximumExtent;

    /// <summary>Fraction of the last step's displacement allowed by the static-scene sweep.</summary>
    public float MotionFraction { get; internal set; } = 1;

    internal void MeasureExtent()
    {
        float coreRadiusSquared = 0;
        for (int i = 0; i < CornerCount; i++)
            coreRadiusSquared = MathF.Max(coreRadiusSquared, Vector2.DistanceSquared(Corner(i), Position));
        MaximumExtent = Radius + MathF.Sqrt(coreRadiusSquared);
        if (CornerCount <= 2) { MinimumExtent = Radius; return; }
        MinimumExtent = float.MaxValue;
        for (int i = 0; i < CornerCount; i++)
            MinimumExtent = MathF.Min(MinimumExtent, MathF.Abs(Vector2.Dot(Corner(i) - Position, Normal(i))));
    }
}

public sealed partial class World
{
    /// <summary>Sweep fast translating solids against static scenery. Spinning circles are supported.</summary>
    public bool EnableContinuous { get; set; } = true;

    private float StaticSweep(Body body, Vector2 delta)
    {
        if (!EnableContinuous || body.IsSensor || (body.AngularVelocity != 0 && body.CornerCount > 1) ||
            delta.LengthSquared() <= .25f * body.MinimumExtent * body.MinimumExtent) return 1;

        var swept = new Aabb(Vector2.Min(body.Min, body.Min + delta), Vector2.Max(body.Max, body.Max + delta));
        Span<Vector2> moving = stackalloc Vector2[body.CornerCount];
        for (int i = 0; i < moving.Length; i++) moving[i] = body.Corner(i) - body.Position;
        var projectile = new ConvexProxy(moving, body.Radius);
        ReadOnlySpan<Vector2> center = [Vector2.Zero];
        var inner = new ConvexProxy(center, .25f * body.MinimumExtent);
        Span<Vector2> scenery = stackalloc Vector2[32];
        float fraction = 1;
        foreach (int index in broadPhase.QueryBodies(swept))
        {
            var other = bodies[index];
            if (other.InvMass != 0 || other.IsSensor || !body.Filter.Allows(other.Filter) || railPairs.Contains(new(body, other))) continue;
            var points = scenery[..other.CornerCount];
            for (int i = 0; i < points.Length; i++) points[i] = other.Corner(i) - body.Position;
            var obstacle = new ConvexProxy(points, other.Radius);
            var hit = ConvexQuery.Cast(obstacle, projectile, delta, fraction);
            if (hit.Hit && hit.Fraction == 0) hit = ConvexQuery.Cast(obstacle, inner, delta, fraction);
            if (hit.Hit && hit.Fraction > 0) fraction = hit.Fraction;
        }
        return fraction;
    }
}
