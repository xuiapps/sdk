// Overlap collection and event transitions adapted from Box2D v3.2.0, src/sensor.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    /// <summary>Report timed crossings during linear travel when this body is a sensor.</summary>
    public bool EnableSensorSweeps { get; set; }
    public bool IsSensor { get; internal set; }
    public bool EnableSensorEvents { get; set; }
}

public readonly record struct SensorOverlap(Body Sensor, Body Visitor, ShapeId SensorShape = default, ShapeId VisitorShape = default)
{
    public SensorOverlap(Body sensor, Body visitor) : this(sensor, visitor, sensor.PrimaryShape, visitor.PrimaryShape) { }
}

public readonly record struct SensorCrossing(Body Sensor, Body Visitor, float Fraction, bool Entering, ShapeId SensorShape = default, ShapeId VisitorShape = default);

public sealed partial class World
{
    private readonly List<SensorCrossing> crossings = [];
    /// <summary>Transitions during translation in the last step, ordered by fraction of the full step.</summary>
    public ReadOnlySpan<SensorCrossing> SensorCrossings => CollectionsMarshal.AsSpan(crossings);
    private readonly List<Body> sensors = [];
    private List<SensorOverlap> lastOverlaps = [], overlaps = [];
    private HashSet<SensorOverlap> lastMembership = [], membership = [];
    private readonly List<SensorOverlap> entries = [], exits = [];
    public ReadOnlySpan<SensorOverlap> SensorBeginEvents => CollectionsMarshal.AsSpan(entries);
    public ReadOnlySpan<SensorOverlap> SensorEndEvents => CollectionsMarshal.AsSpan(exits);
    public ReadOnlySpan<SensorOverlap> SensorOverlaps => CollectionsMarshal.AsSpan(lastOverlaps);

    private void UpdateSensors()
    {
        // Native samples final transforms, after integration and constraints.
        SyncQueryBounds();

        overlaps.Clear();
        membership.Clear();
        entries.Clear();
        exits.Clear();
        foreach (var sensor in sensors)
        {
            if (!sensor.EnableSensorEvents) continue;
            foreach (int index in broadPhase.QueryBodies(new(sensor.Min, sensor.Max)))
            {
                var visitor = shapes[index];
                if (sensor.Rigid == visitor.Rigid || !visitor.EnableSensorEvents ||
                    (sensor.EffectiveFilter.MaskBits & visitor.EffectiveFilter.CategoryBits) == 0 ||
                    !sensor.EffectiveFilter.Allows(visitor.EffectiveFilter) || !OverlapsShape(sensor, visitor)) continue;
                var pair = new SensorOverlap(sensor.Rigid, visitor.Rigid, sensor.FixtureId, visitor.FixtureId);
                overlaps.Add(pair);
                membership.Add(pair);
                if (!lastMembership.Contains(pair)) entries.Add(pair);
            }
        }
        foreach (var pair in lastOverlaps)
            if (!membership.Contains(pair)) exits.Add(pair);
        (membership, lastMembership) = (lastMembership, membership);
        (overlaps, lastOverlaps) = (lastOverlaps, overlaps);
    }

    private void SweepSensors(float dt, int substep, int count)
    {
        if (!sensors.Exists(static s => s.EnableSensorEvents && s.EnableSensorSweeps)) return;
        int firstCrossing = crossings.Count;
        Vector2 reach = default;
        foreach (var b in shapes)
            if (b.EnableSensorEvents) reach = Vector2.Max(reach, Vector2.Abs(Travel(b, dt) * b.Rigid.MotionFraction));
        foreach (var sensor in sensors)
        {
            if (!sensor.EnableSensorSweeps || !sensor.EnableSensorEvents || Turn(sensor, dt) != 0) continue;
            var bounds = TravelBounds(sensor, dt);
            foreach (int i in broadPhase.QueryBodies(new(bounds.Lower - reach, bounds.Upper + reach)))
            {
                var visitor = shapes[i];
                if (visitor.Rigid == sensor.Rigid || !visitor.EnableSensorEvents || Turn(visitor, dt) != 0 ||
                    (sensor.EffectiveFilter.MaskBits & visitor.EffectiveFilter.CategoryBits) == 0 ||
                    !sensor.EffectiveFilter.Allows(visitor.EffectiveFilter) || !bounds.Overlaps(TravelBounds(visitor, dt))) continue;
                SweepSensorPair(sensor, visitor, dt);
            }
        }
        if (count > 1)
            for (int i = firstCrossing; i < crossings.Count; i++)
                crossings[i] = crossings[i] with { Fraction = (substep + crossings[i].Fraction) / count };
        if (substep != count - 1) return;
        crossings.Sort(static (a, b) =>
        {
            int order = a.Fraction.CompareTo(b.Fraction);
            return order != 0 ? order : b.Entering.CompareTo(a.Entering);
        });
    }

    private void SweepSensorPair(Body sensor, Body visitor, float dt)
    {
        var ds = Travel(sensor, dt);
        var dv = Travel(visitor, dt);
        if (ds == default && dv == default) return;
        Span<Vector2> pointsA = stackalloc Vector2[sensor.CornerCount];
        Span<Vector2> pointsB = stackalloc Vector2[visitor.CornerCount];
        for (int i = 0; i < pointsA.Length; i++) pointsA[i] = sensor.Corner(i) - sensor.Position;
        for (int i = 0; i < pointsB.Length; i++) pointsB[i] = visitor.Corner(i) - sensor.Position;
        var a = new ConvexProxy(pointsA, sensor.Radius);
        var b = new ConvexProxy(pointsB, visitor.Radius);
        float first = MathF.Min(sensor.Rigid.MotionFraction, visitor.Rigid.MotionFraction);
        var middle = first * (dv - ds);
        RecordInterval(sensor, visitor, a, b, default, middle, 0, first);
        float last = MathF.Max(sensor.Rigid.MotionFraction, visitor.Rigid.MotionFraction);
        var end = visitor.Rigid.MotionFraction * dv - sensor.Rigid.MotionFraction * ds;
        RecordInterval(sensor, visitor, a, b, middle, end - middle, first, last);
    }

    private void RecordInterval(Body sensor, Body visitor, ConvexProxy a, ConvexProxy b,
        Vector2 start, Vector2 displacement, float from, float to)
    {
        if (displacement == default || !ConvexQuery.SweptOverlap(a, b, start, displacement)) return;
        float earliestExit = from;
        if (!ConvexQuery.SweptOverlap(a, b, start, default))
        {
            float entry = Boundary(a, b, start, displacement);
            earliestExit = from + (to - from) * entry;
            crossings.Add(new(sensor.Rigid, visitor.Rigid, earliestExit, true, sensor.FixtureId, visitor.FixtureId));
        }
        var end = start + displacement;
        if (!ConvexQuery.SweptOverlap(a, b, end, default))
        {
            float reverse = Boundary(a, b, end, -displacement);
            crossings.Add(new(sensor.Rigid, visitor.Rigid, MathF.Max(earliestExit, to - (to - from) * reverse), false, sensor.FixtureId, visitor.FixtureId));
        }
    }

    private static float Boundary(ConvexProxy a, ConvexProxy b, Vector2 start, Vector2 displacement)
    {
        // Prefix overlap is monotone even if a narrow sensor lies between both endpoints.
        float lo = 0, hi = 1;
        for (int i = 0; i < 22; i++)
        {
            float mid = (lo + hi) / 2;
            if (ConvexQuery.SweptOverlap(a, b, start, mid * displacement)) hi = mid;
            else lo = mid;
        }
        return hi;
    }

    private static bool OverlapsShape(Body a, Body b)
    {
        Span<Vector2> first = stackalloc Vector2[a.CornerCount];
        Span<Vector2> second = stackalloc Vector2[b.CornerCount];
        for (int i = 0; i < first.Length; i++) first[i] = a.Corner(i) - a.Position;
        for (int i = 0; i < second.Length; i++) second[i] = b.Corner(i) - a.Position;
        return ConvexQuery.Distance(new(first, a.Radius), new(second, b.Radius)).Distance < 10f / 8388608f;
    }
}
