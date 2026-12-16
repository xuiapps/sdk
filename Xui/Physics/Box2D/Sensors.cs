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

    // SAT for convex cores expanded by a disk. Edge normals handle faces;
    // vertex-pair directions cover the curved arcs between adjacent faces.
    private static bool OverlapsShape(Body a, Body b)
    {
        const double tolerance = 10.0 / 8388608.0;
        double radius = a.Radius + (double)b.Radius + tolerance;
        for (int i = 0; i < a.CornerCount; i++)
        {
            if (Separated(a, b, a.Normal(i), radius)) return false;
            for (int j = 0; j < b.CornerCount; j++)
                if (Separated(a, b, b.Corner(j) - a.Corner(i), radius)) return false;
        }
        for (int j = 0; j < b.CornerCount; j++)
            if (Separated(a, b, b.Normal(j), radius)) return false;
        return true;
    }

    private static bool Separated(Body a, Body b, Vector2 axis, double radius)
    {
        if (axis == Vector2.Zero) return false;
        var (minA, maxA) = Project(a, axis);
        var (minB, maxB) = Project(b, axis);
        double gap = Math.Max(minA - maxB, minB - maxA);
        return gap > 0 && gap * gap >= radius * radius * ((double)axis.X * axis.X + (double)axis.Y * axis.Y);
    }

    private static (double Min, double Max) Project(Body body, Vector2 axis)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int i = 0; i < body.CornerCount; i++)
        {
            var vertex = body.Corner(i);
            double distance = (double)axis.X * vertex.X + (double)axis.Y * vertex.Y;
            min = Math.Min(min, distance);
            max = Math.Max(max, distance);
        }
        return (min, max);
    }
}
