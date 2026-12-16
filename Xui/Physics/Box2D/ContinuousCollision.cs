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
        if (body.Fixtures != null)
        {
            float earliest = 1;
            foreach (var fixture in body.Fixtures)
                earliest = MathF.Min(earliest, StaticSweep(fixture,delta,angle));
            return earliest;
        }
        var pivot = body.Rigid.Position;
        float reach = body.MaximumExtent + Vector2.Distance(body.Position,pivot);
        bool rotating = angle != 0 && (body.CornerCount > 1 || body.Position != pivot);
        if (rotating)
        {
            if (delta.Length() + MathF.Abs(angle) * reach <= .5f * body.MinimumExtent) return 1;
        }
        else if (delta.LengthSquared() <= .25f * body.MinimumExtent * body.MinimumExtent) return 1;

        var swept = new Aabb(Vector2.Min(body.Min, body.Min + delta), Vector2.Max(body.Max, body.Max + delta));
        if (rotating)
        {
            var end = pivot + delta;
            var extent = new Vector2(reach);
            swept = new(Vector2.Min(pivot, end) - extent, Vector2.Max(pivot, end) + extent);
        }
        Span<Vector2> moving = stackalloc Vector2[body.CornerCount];
        for (int i = 0; i < moving.Length; i++) moving[i] = body.Corner(i) - pivot;
        var projectile = new ConvexProxy(moving, body.Radius);
        ReadOnlySpan<Vector2> center = [body.Position - pivot];
        var inner = new ConvexProxy(center, .25f * body.MinimumExtent);
        Span<Vector2> scenery = stackalloc Vector2[32];
        float fraction = 1;
        foreach (int index in broadPhase.QueryBodies(swept))
        {
            var other = shapes[index];
            if (other.Rigid == body.Rigid || other.Rigid.InvMass != 0 || (other.Rigid.IsKinematic && other.Rigid.InMotion) || other.IsSensor || !body.EffectiveFilter.Allows(other.EffectiveFilter) || railPairs.Contains(new(body.Rigid, other.Rigid))) continue;
            if (other.IsChainSegment && ((!other.SupportsHullTerrain && body.CornerCount != 1) ||
                Body.Cross(other.Corner(1) - other.Corner(0), body.Position - other.Corner(0)) > 0)) continue;
            var points = scenery[..other.CornerCount];
            for (int i = 0; i < points.Length; i++) points[i] = other.Corner(i) - pivot;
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
        var turn = Matrix3x2.CreateRotation(angle);
        var pivot = body.Rigid.Position;
        var center = pivot + delta + Vector2.Transform(body.Position - pivot,turn);
        if (body.CornerCount == 1) return terrain.Terrain.Collide(new(center, body.Radius)).Count != 0;
        Span<Vector2> vertices = stackalloc Vector2[body.CornerCount];
        for (int i = 0; i < vertices.Length; i++)
            vertices[i] = center + Vector2.Transform(body.Corner(i) - body.Position, turn);
        return terrain.Terrain.CollideHull(vertices, center, body.Radius).Count != 0;
    }
}
