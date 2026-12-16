// Static-scene sweep and centroid fallback adapted from Box2D v3.2.0, src/solver.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    internal float MinimumExtent, MaximumExtent;

    /// <summary>Fraction of the last step's displacement allowed by continuous collision.</summary>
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
            MinimumExtent = MathF.Min(MinimumExtent, Radius + MathF.Abs(Vector2.Dot(Corner(i) - Position, Normal(i))));
    }
}

public sealed partial class World
{
    /// <summary>Sweep fast translating and rotating solids against static scenery.</summary>
    public bool EnableContinuous { get; set; } = true;

    private float StaticSweep(Body body, Vector2 delta, float angle)
    {
        if (!EnableContinuous || body.IsSensor) return 1;
        bool rotating = angle != 0 && body.CornerCount > 1;
        if (rotating)
        {
            if (delta.Length() + MathF.Abs(angle) * body.MaximumExtent <= .5f * body.MinimumExtent) return 1;
        }
        else if (delta.LengthSquared() <= .25f * body.MinimumExtent * body.MinimumExtent) return 1;

        var swept = new Aabb(Vector2.Min(body.Min, body.Min + delta), Vector2.Max(body.Max, body.Max + delta));
        if (rotating)
        {
            var end = body.Position + delta;
            var extent = new Vector2(body.MaximumExtent);
            swept = new(Vector2.Min(body.Position, end) - extent, Vector2.Max(body.Position, end) + extent);
        }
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
            if (other.InvMass != 0 || (other.IsKinematic && other.InMotion) || other.IsSensor || !body.Filter.Allows(other.Filter) || railPairs.Contains(new(body, other))) continue;
            if (other.IsChainSegment && ((!other.SupportsHullTerrain && body.CornerCount != 1) ||
                Body.Cross(other.Corner(1) - other.Corner(0), body.Position - other.Corner(0)) > 0)) continue;
            var points = scenery[..other.CornerCount];
            for (int i = 0; i < points.Length; i++) points[i] = other.Corner(i) - body.Position;
            var obstacle = new ConvexProxy(points, other.Radius);
            if (rotating)
            {
                float stop = ConvexQuery.RotatingFraction(obstacle, projectile, delta, angle, fraction);
                if (stop < fraction && (!other.IsChainSegment || AcceptTerrainHit(other, body, stop * delta, stop * angle)))
                    fraction = stop;
                continue;
            }
            var hit = ConvexQuery.Cast(obstacle, projectile, delta, fraction);
            if (hit.Hit && hit.Fraction == 0) hit = ConvexQuery.Cast(obstacle, inner, delta, fraction);
            if (hit.Hit && hit.Fraction > 0 && (!other.IsChainSegment ||
                AcceptTerrainHit(other, body, hit.Fraction * delta, 0)))
                fraction = hit.Fraction;
        }
        return fraction;
    }

    private static bool AcceptTerrainHit(Body terrain, Body body, Vector2 delta, float angle)
    {
        var center = body.Position + delta;
        if (body.CornerCount == 1) return terrain.Terrain.Collide(new(center, body.Radius)).Count != 0;
        Span<Vector2> vertices = stackalloc Vector2[body.CornerCount];
        var turn = Matrix3x2.CreateRotation(angle);
        for (int i = 0; i < vertices.Length; i++)
            vertices[i] = center + Vector2.Transform(body.Corner(i) - body.Position, turn);
        return terrain.Terrain.CollideHull(vertices, center, body.Radius).Count != 0;
    }
}
