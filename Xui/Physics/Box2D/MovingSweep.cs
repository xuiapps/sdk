// Translation into the target frame follows Box2D v3.2.0 src/distance.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    /// <summary>Also sweep linear motion against non-bullet dynamic solids.</summary>
    public bool IsBullet { get; set; }
}

public sealed partial class World
{
    private struct SweepPair(Body bullet, Body target)
    {
        public readonly Body Bullet = bullet, Target = target;
        public float Time;
        public bool Resolved;
    }

    private readonly List<SweepPair> sweepPairs = [];

    private static bool Translates(Body b) => b.CornerCount == 1 || b.AngularVelocity == 0;
    private static Vector2 Travel(Body b, float dt) => b.IsAwake ? b.Velocity * dt : default;

    private static Aabb TravelBounds(Body body, Vector2 delta) =>
        new(Vector2.Min(body.Min, body.Min + delta), Vector2.Max(body.Max, body.Max + delta));

    private void ClipMovingPairs(float dt)
    {
        // Query start-pose proxies with room for targets to enter the bullet's path.
        Vector2 reach = default;
        foreach (var b in bodies)
            if (b.InvMass != 0 && !b.IsBullet && !b.IsSensor && Translates(b))
                reach = Vector2.Max(reach, Vector2.Abs(Travel(b, dt)));
        sweepPairs.Clear();
        foreach (var bullet in bodies)
        {
            if (!bullet.IsBullet || bullet.IsSensor || bullet.InvMass == 0 || !Translates(bullet)) continue;
            var path = TravelBounds(bullet, Travel(bullet, dt));
            // Include the speculative skin used by the narrow phase.
            var padding = new Vector2(SpeculativeDistance);
            var corridor = new Aabb(path.Lower - padding, path.Upper + padding);
            var box = new Aabb(corridor.Lower - reach, corridor.Upper + reach);
            foreach (int i in broadPhase.QueryBodies(box))
            {
                var target = bodies[i];
                if (target.InvMass == 0 || target.IsBullet || target.IsSensor || !Translates(target) ||
                    !bullet.Filter.Allows(target.Filter) || railPairs.Contains(new(bullet, target))) continue;
                if (corridor.Overlaps(TravelBounds(target, Travel(target, dt)))) sweepPairs.Add(new(bullet, target));
            }
        }

        // A stop can make a later collision disappear, or let a following body catch up.
        // Re-evaluate the remaining paths after each earliest group of impacts.
        var pairs = CollectionsMarshal.AsSpan(sweepPairs);
        while (true)
        {
            float earliest = 1;
            foreach (ref var pair in pairs)
            {
                if (pair.Resolved) continue;
                pair.Time = PairTime(pair.Bullet, pair.Target, dt);
                earliest = MathF.Min(earliest, pair.Time);
            }
            if (earliest >= 1) return;
            foreach (ref var pair in pairs)
            {
                if (pair.Resolved || pair.Time != earliest) continue;
                pair.Resolved = true;
                pair.Bullet.MotionFraction = MathF.Min(earliest, pair.Bullet.MotionFraction);
                pair.Target.MotionFraction = MathF.Min(earliest, pair.Target.MotionFraction);
                pair.Bullet.Wake();
                pair.Target.Wake();
            }
        }
    }

    private static float PairTime(Body bullet, Body target, float dt)
    {
        var a = Travel(target, dt);
        var b = Travel(bullet, dt);
        float first = MathF.Min(target.MotionFraction, bullet.MotionFraction);
        float end = MathF.Max(target.MotionFraction, bullet.MotionFraction);
        Span<Vector2> fixedPoints = stackalloc Vector2[target.CornerCount];
        Span<Vector2> movingPoints = stackalloc Vector2[bullet.CornerCount];
        for (int i = 0; i < fixedPoints.Length; i++) fixedPoints[i] = target.Corner(i) - target.Position;
        for (int i = 0; i < movingPoints.Length; i++) movingPoints[i] = bullet.Corner(i) - target.Position;
        var obstacle = new ConvexProxy(fixedPoints, target.Radius);
        var moving = new ConvexProxy(movingPoints, bullet.Radius);
        var relative = b - a;
        if (first > 0 && relative != default)
        {
            var hit = ConvexQuery.Cast(obstacle, moving, relative, first);
            if (hit.Hit && hit.Fraction > 0) return hit.Fraction;
        }
        if (end <= first) return 1;
        // Beyond the first stop only the other body advances.
        for (int i = 0; i < movingPoints.Length; i++) movingPoints[i] += first * relative;
        relative = bullet.MotionFraction > first ? b : -a;
        if (relative == default) return 1;
        var later = ConvexQuery.Cast(obstacle, moving, relative, end - first);
        if (!later.Hit) return 1;
        if (later.Fraction == 0 && Vector2.Dot(ConvexQuery.Distance(obstacle, moving).Normal, relative) >= 0)
            return 1;
        return first + later.Fraction;
    }
}
