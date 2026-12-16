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

public readonly record struct MoverHit(BodyId Body, ShapeId Shape, Vector2 Point, CollisionPlane Plane);

public sealed partial class World
{
    /// <summary>Collect capsule collision planes in displacement space. Returns the total even if the buffer is short.</summary>
    public int CollideMover(Capsule mover, Span<MoverHit> hits, QueryFilter? filter = null)
    {
        if (!(mover.Radius > 0 && float.IsFinite(mover.Radius))) throw new ArgumentOutOfRangeException(nameof(mover));
        var proxy = new ConvexProxy([mover.Center1,mover.Center2]);
        var pad = new Vector2(mover.Radius);
        var bounds = new Aabb(Vector2.Min(mover.Center1,mover.Center2)-pad,Vector2.Max(mover.Center1,mover.Center2)+pad);
        var query = filter ?? QueryFilter.Default;
        SyncQueryBounds();
        Span<Vector2> vertices = stackalloc Vector2[32];
        int count = 0;
        foreach (int i in broadPhase.QueryBodies(bounds))
        {
            var shape = shapes[i];
            if (shape.IsSensor || !query.Allows(shape)) continue;
            var core = vertices[..shape.CornerCount];
            for (int j = 0; j < core.Length; j++) core[j] = shape.Corner(j);
            var result = ConvexQuery.Distance(new(core),proxy);
            float push = mover.Radius + shape.Radius - result.Distance;
            if (push < 0 || result.Normal.LengthSquared() < .99f) continue;
            if (count < hits.Length) hits[count] = new(shape.Rigid.Id,shape.FixtureId,result.PointA,new(result.Normal,push));
            count++;
        }
        return count;
    }

    /// <summary>Cast a character capsule with encroachment. Initial overlaps do not block escape.</summary>
    public float CastMover(Capsule mover, Vector2 translation, QueryFilter? filter = null)
    {
        if (!(mover.Radius > 0 && float.IsFinite(mover.Radius)) || !float.IsFinite(translation.LengthSquared()))
            throw new ArgumentOutOfRangeException(nameof(mover));
        var proxy = new ConvexProxy([mover.Center1,mover.Center2],mover.Radius);
        var pad = new Vector2(mover.Radius+SpeculativeDistance);
        var min = Vector2.Min(mover.Center1,mover.Center2) - pad;
        var max = Vector2.Max(mover.Center1,mover.Center2) + pad;
        var query = filter ?? QueryFilter.Default;
        float fraction = 1;
        Span<Vector2> vertices = stackalloc Vector2[32];
        SyncQueryBounds();
        foreach (int i in broadPhase.QuerySweep(new(min,max), translation, 1))
        {
            var shape = shapes[i];
            if (shape.IsSensor || !query.Allows(shape)) continue;
            var core = vertices[..shape.CornerCount];
            for (int j = 0; j < core.Length; j++) core[j] = shape.Corner(j);
            if (shape.IsChainSegment && Body.Cross(core[1]-core[0],.5f*(mover.Center1+mover.Center2)-core[0]) > 0) continue;
            var hit = ConvexQuery.Cast(new(core,shape.Radius),proxy,translation,fraction,canEncroach:true);
            if (hit.Hit && hit.Fraction > 0) fraction = hit.Fraction;
        }
        return fraction;
    }
}
