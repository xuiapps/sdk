// Shape ray tests adapted from Box2D v3.2.0 src/geometry.c and src/physics_world.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public readonly record struct QueryFilter(ulong CategoryBits, ulong MaskBits)
{
    public static QueryFilter Default => new(1, ulong.MaxValue);
    internal bool Allows(Body b) => (CategoryBits & b.EffectiveFilter.MaskBits) != 0 && (MaskBits & b.EffectiveFilter.CategoryBits) != 0;
}

public sealed partial class Body
{
    internal World? Owner;
    internal int DenseIndex;
    internal bool BoundsQueued;
    partial void PoseChanged() => Owner?.QueueBounds(this);
}

public sealed partial class World
{
    private readonly List<Body> changedPoses = [];

    internal void QueueBounds(Body b)
    {
        if (b.BoundsQueued) return;
        b.BoundsQueued = true;
        changedPoses.Add(b);
    }

    private void SyncQueryBounds()
    {
        foreach (var b in changedPoses)
        {
            b.BoundsQueued = false;
            if (b.Fixtures == null)
            {
                b.UpdateBounds();
                broadPhase.Update(b.ProxyIndex, new(b.Min, b.Max));
            }
            else foreach (var fixture in b.Fixtures)
            {
                SyncFixture(fixture);
                broadPhase.Update(fixture.ProxyIndex,new(fixture.Min,fixture.Max));
            }
        }
        changedPoses.Clear();
    }

    /// <summary>Cast against registered shapes. Equal fractions select the earliest registered body.</summary>
    public CastResult CastRay(Ray ray, out BodyId id, QueryFilter? filter = null, bool includeSensors = true) =>
        CastRay(ray, out id, out _, filter, includeSensors);

    public CastResult CastRay(Ray ray, out BodyId id, out ShapeId fixture, QueryFilter? filter = null, bool includeSensors = true)
    {
        fixture = default;
        var end = ray.Origin + ray.Translation * ray.MaxFraction;
        if (!(ray.MaxFraction >= 0 && float.IsFinite(end.LengthSquared()) && float.IsFinite(ray.Origin.LengthSquared())))
            throw new ArgumentOutOfRangeException(nameof(ray));
        SyncQueryBounds();
        var query = filter ?? QueryFilter.Default;
        id = default;
        CastResult best = default;
        foreach (int i in broadPhase.QueryBodies(new(Vector2.Min(ray.Origin, end), Vector2.Max(ray.Origin, end))))
        {
            var body = shapes[i];
            if ((!includeSensors && body.IsSensor) || !query.Allows(body)) continue;
            var hit = ShapeRay.Cast(body, ray);
            if (!hit.Hit || (best.Hit && hit.Fraction >= best.Fraction)) continue;
            best = hit;
            id = body.Rigid.Id;
            fixture = body.FixtureId;
            ray = ray with { MaxFraction = hit.Fraction };
        }
        return best;
    }

    /// <summary>Find shapes that overlap the supplied world-space convex proxy. Returns total hits,
    /// even if the destination only has room for a prefix.</summary>
    public int Overlap(ConvexProxy shape, Span<BodyId> destination, QueryFilter? filter = null, bool includeSensors = true)
    {
        if (shape.Points.IsEmpty) throw new ArgumentException("Supply at least one support point.", nameof(shape));
        var min = shape.Points[0]; var max = min;
        foreach (var point in shape.Points) { min = Vector2.Min(min, point); max = Vector2.Max(max, point); }
        var pad = new Vector2(shape.Radius);
        var query = filter ?? QueryFilter.Default;
        SyncQueryBounds();
        Span<Vector2> vertices = stackalloc Vector2[32];
        int count = 0;
        foreach (int i in broadPhase.QueryBodies(new(min - pad, max + pad)))
        {
            var body = shapes[i];
            if ((!includeSensors && body.IsSensor) || !query.Allows(body)) continue;
            var core = vertices[..body.CornerCount];
            for (int j = 0; j < core.Length; j++) core[j] = body.Corner(j);
            if (!ConvexQuery.SweptOverlap(shape, new(core, body.Radius), default, default)) continue;
            if (count < destination.Length) destination[count] = body.Rigid.Id;
            count++;
        }
        return count;
    }
    /// <summary>Find the first impact of a translating convex proxy in world coordinates.</summary>
    public CastResult CastShape(ConvexProxy shape, Vector2 translation, out BodyId id,
        float maxFraction = 1, QueryFilter? filter = null, bool includeSensors = true)
    {
        if (shape.Points.IsEmpty) throw new ArgumentException("Supply at least one support point.", nameof(shape));
        var end = maxFraction * translation;
        if (!(maxFraction >= 0 && float.IsFinite(end.LengthSquared()))) throw new ArgumentOutOfRangeException(nameof(maxFraction));
        var min = shape.Points[0]; var max = min;
        foreach (var p in shape.Points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        var pad = new Vector2(shape.Radius + World.SpeculativeDistance);
        var bounds = new Aabb(min + Vector2.Min(end, default) - pad, max + Vector2.Max(end, default) + pad);
        Span<Vector2> vertices = stackalloc Vector2[32];
        var query = filter ?? QueryFilter.Default;
        SyncQueryBounds();
        CastResult best = default;
        id = default;
        foreach (int i in broadPhase.QueryBodies(bounds))
        {
            var b = shapes[i];
            if ((!includeSensors && b.IsSensor) || !query.Allows(b)) continue;
            var core = vertices[..b.CornerCount];
            for (int j = 0; j < core.Length; j++) core[j] = b.Corner(j);
            if (b.IsChainSegment)
            {
                Vector2 centroid = default;
                foreach (var point in shape.Points) centroid += point;
                if (Body.Cross(core[1] - core[0], centroid / shape.Points.Length - core[0]) > 0) continue;
            }
            var hit = ConvexQuery.Cast(new(core, b.Radius), shape, translation, best.Hit ? best.Fraction : maxFraction);
            if (!hit.Hit || (best.Hit && hit.Fraction >= best.Fraction)) continue;
            best = hit;
            id = b.Rigid.Id;
        }
        return best;
    }

}

internal static class ShapeRay
{
    internal static CastResult Cast(Body b, Ray ray)
    {
        if (b.CornerCount == 1) return new Circle(b.Position, b.Radius).CastRay(ray);
        if (b.IsChainSegment) return Segment(b.Corner(0), b.Corner(1), ray);
        if (b.CornerCount == 2) return Capsule(b.Corner(0), b.Corner(1), b.Radius, ray);
        if (b.Radius > 0)
        {
            Span<Vector2> vertices = stackalloc Vector2[b.CornerCount];
            for (int i = 0; i < vertices.Length; i++) vertices[i] = b.Corner(i);
            ReadOnlySpan<Vector2> origin = [ray.Origin];
            return ConvexQuery.Cast(new(vertices, b.Radius), new(origin), ray.Translation, ray.MaxFraction);
        }
        float lo = 0, hi = ray.MaxFraction;
        Vector2 normal = default;
        for (int i = 0; i < b.CornerCount; i++)
        {
            var n = b.Normal(i);
            float numerator = Vector2.Dot(n, b.Corner(i) - ray.Origin);
            float denominator = Vector2.Dot(n, ray.Translation);
            if (denominator == 0 && numerator < 0) return default;
            if (denominator < 0 && numerator < lo * denominator) { lo = numerator / denominator; normal = n; }
            if (denominator > 0 && numerator < hi * denominator) hi = numerator / denominator;
            if (hi < lo) return default;
        }
        return new(true, normal, ray.Origin + lo * ray.Translation, lo);
    }

    private static CastResult Segment(Vector2 a, Vector2 b, Ray ray)
    {
        var axis = PhysicsMath.Normalize(b - a, out float length);
        var normal = -Body.Perp(axis);
        float numerator = Vector2.Dot(normal, a - ray.Origin);
        float denominator = Vector2.Dot(normal, ray.Translation);
        if (numerator > 0 || denominator == 0) return default;
        float t = numerator / denominator;
        if (t < 0 || t > ray.MaxFraction) return default;
        var point = ray.Origin + t * ray.Translation;
        float s = Vector2.Dot(point - a, axis);
        return s >= 0 && s <= length ? new(true, normal, point, t) : default;
    }

    private static CastResult Capsule(Vector2 a, Vector2 b, float radius, Ray ray)
    {
        var axis = PhysicsMath.Normalize(b - a, out float length);
        if (length < 1.1920929e-7f) return new Circle(a, radius).CastRay(ray);
        var q = ray.Origin - a;
        float along = Vector2.Dot(q, axis);
        if ((q - along * axis).LengthSquared() < radius * radius)
        {
            if (along < 0 || along > length) return new Circle(along < 0 ? a : b, radius).CastRay(ray);
            return new(true, default, ray.Origin, 0);
        }
        var n = -Body.Perp(axis);
        var direction = PhysicsMath.Normalize(ray.Translation, out float rayLength);
        float denominator = -Body.Cross(axis, direction);
        if (MathF.Abs(denominator) < 1.1920929e-7f) return default;
        var right = q - radius * n;
        var left = q + radius * n;
        float t1 = Body.Cross(axis, right) / denominator;
        float t2 = Body.Cross(axis, left) / denominator;
        float t = MathF.Min(t1, t2);
        if (t < 0 || t > rayLength * ray.MaxFraction) return default;
        float s = -Body.Cross(t1 < t2 ? right : left, direction) / denominator;
        if (s < 0 || s > length) return new Circle(s < 0 ? a : b, radius).CastRay(ray);
        n = t1 < t2 ? n : -n;
        return new(true, n, Vector2.Lerp(a, b, s / length) + radius * n, t / rayLength);
    }
}
