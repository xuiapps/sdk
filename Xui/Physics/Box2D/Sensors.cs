// Overlap collection and event transitions adapted from Box2D v3.2.0, src/sensor.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    public bool IsSensor { get; internal set; }
    public bool EnableSensorEvents { get; set; }
}

public readonly record struct SensorOverlap(Body Sensor, Body Visitor);

public sealed partial class World
{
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
        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            body.UpdateBounds();
            broadPhase.Update(i, new(body.Min, body.Max));
        }

        overlaps.Clear();
        membership.Clear();
        entries.Clear();
        exits.Clear();
        foreach (var sensor in sensors)
        {
            if (!sensor.EnableSensorEvents) continue;
            foreach (int index in broadPhase.QueryBodies(new(sensor.Min, sensor.Max)))
            {
                var visitor = bodies[index];
                if (sensor == visitor || !visitor.EnableSensorEvents ||
                    (sensor.Filter.MaskBits & visitor.Filter.CategoryBits) == 0 ||
                    !sensor.Filter.Allows(visitor.Filter) || !OverlapsShape(sensor, visitor)) continue;
                var pair = new SensorOverlap(sensor, visitor);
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

    private static bool OverlapsShape(Body a, Body b)
    {
        Span<Vector2> first = stackalloc Vector2[a.CornerCount];
        Span<Vector2> second = stackalloc Vector2[b.CornerCount];
        for (int i = 0; i < first.Length; i++) first[i] = a.Corner(i) - a.Position;
        for (int i = 0; i < second.Length; i++) second[i] = b.Corner(i) - a.Position;
        return ConvexQuery.Distance(new(first, a.Radius), new(second, b.Radius)).Distance < 10f / 8388608f;
    }
}
