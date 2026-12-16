// Adapted from Box2D v3.2.0 src/physics_world.c and src/shape.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class World
{
    /// <summary>Apply a radial impulse to each dynamic fixture using its projected width and linear falloff.</summary>
    public void Explode(Vector2 origin, float radius, float falloff, float impulsePerLength, ulong mask = ulong.MaxValue)
    {
        CheckNonnegative(radius);
        CheckNonnegative(falloff);
        if (!float.IsFinite(origin.LengthSquared()) || !float.IsFinite(impulsePerLength))
            throw new ArgumentOutOfRangeException(nameof(origin));
        var pad = new Vector2(radius + falloff);
        SyncQueryBounds();
        Span<Vector2> points = stackalloc Vector2[32];
        var center = new ConvexProxy([Vector2.Zero]);
        foreach (int i in broadPhase.QueryBodies(new(origin-pad,origin+pad)))
        {
            var shape = shapes[i];
            var body = shape.Rigid;
            if (body.Type != BodyType.Dynamic || (shape.EffectiveFilter.CategoryBits & mask) == 0) continue;
            var core = points[..shape.CornerCount];
            for (int j = 0; j < core.Length; j++) core[j] = shape.Corner(j)-origin;
            var d = ConvexQuery.Distance(new(core,shape.Radius),center);
            if (d.Distance > radius + falloff) continue;
            var point = d.Distance == 0 ? shape.Position-origin : d.PointA;
            var direction = point.LengthSquared() > 1.4211e-12f ? Vector2.Normalize(point) : shape.X;
            var line = Body.Perp(direction);
            float min = Vector2.Dot(core[0],line), max = min;
            foreach (var vertex in core)
            {
                float projection = Vector2.Dot(vertex,line);
                min = MathF.Min(min,projection);
                max = MathF.Max(max,projection);
            }
            float scale = d.Distance > radius && falloff > 0 ? Math.Clamp((radius + falloff-d.Distance)/falloff,0,1) : 1;
            var impulse = impulsePerLength * (max-min + 2*shape.Radius) * scale * direction;
            body.Wake();
            body.Apply(impulse,origin-body.Position+point);
        }
    }
}
