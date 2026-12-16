using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>Look up the corresponding live objects in an independent world fork.</summary>
public sealed class WorldRemap
{
    internal readonly Dictionary<Body, Body> Bodies = [];
    internal readonly Dictionary<Joint, Joint> Joints = [];
    internal readonly Dictionary<ShapeId, ShapeId> Shapes = [];
    public Body Resolve(Body original) => Bodies[original];
    public T Resolve<T>(T original) where T : Joint => (T)Joints[original];
    public ShapeId Resolve(ShapeId original) => Shapes[original];
}

public sealed partial class Body
{
    internal Body ForkBody()
    {
        var clone = (Body)MemberwiseClone();
        // Local vertices and normals are immutable. World-space caches change each step.
        clone.corners = (Vector2[]?)corners?.Clone();
        clone.normals = (Vector2[]?)normals?.Clone();
        clone.Fixtures = Fixtures == null ? null : [];
        clone.Owner = null;
        clone.Parent = null;
        clone.BoundsQueued = false;
        return clone;
    }
}

public sealed partial class World
{
    /// <summary>Capture the current state into an independently mutable world, including warm
    /// starts, sleep and pending loads. Call between steps. Workers are assigned by the caller.</summary>
    public World Fork(out WorldRemap handles)
    {
        SyncQueryBounds();
        var copy = new World
        {
            Gravity = Gravity, EnableSleep = EnableSleep, EnableContinuous = EnableContinuous,
            EnableRestitutionPropagation = EnableRestitutionPropagation, EnableWarmStarting = EnableWarmStarting,
            RestitutionThreshold = RestitutionThreshold, ContactHertz = ContactHertz,
            ContactDampingRatio = ContactDampingRatio, ContactPushSpeed = ContactPushSpeed,
            MaxLinearSpeed = MaxLinearSpeed, HitEventThreshold = HitEventThreshold,
            EnableWideContacts = EnableWideContacts, EnableEightLaneContacts = EnableEightLaneContacts,
            LastWideBatchCount = LastWideBatchCount, eightBatches = eightBatches,
            LastParallelStageCount = LastParallelStageCount, LastParallelJointStageCount = LastParallelJointStageCount,
            topologyChanged = topologyChanged, islandsDirty = islandsDirty,
            islands = (Island[])islands.Clone(), IslandRebuildCount = IslandRebuildCount,
            inverseStep = inverseStep, nextShapeSerial = nextShapeSerial, freeBodySlot = freeBodySlot
        };
        var map = handles = new WorldRemap();
        Body Clone(Body body)
        {
            if (map.Bodies.TryGetValue(body,out var existing)) return existing;
            var clone = body.ForkBody();
            map.Bodies.Add(body,clone);
            if (body.Id != default) clone.Id = body.Id with { WorldId = copy.worldId };
            if (body.FixtureId != default)
            {
                clone.FixtureId = body.FixtureId with { WorldId = copy.worldId };
                map.Shapes.Add(body.FixtureId, clone.FixtureId);
            }
            if (body.Parent != null) clone.Parent = Clone(body.Parent);
            return clone;
        }
        foreach (var b in bodies)
        {
            var c = Clone(b);
            c.Owner = copy;
            copy.bodies.Add(c);
        }
        foreach (var slot in bodySlots)
        {
            var c = slot;
            if (slot.Body != null) c.Body = Clone(slot.Body);
            copy.bodySlots.Add(c);
        }
        foreach (var shape in shapes)
        {
            var c = Clone(shape);
            copy.AddProxy(c);
            if (c.IsSensor) copy.sensors.Add(c);
            if (c.Parent == null) continue;
            c.Parent.Fixtures!.Add(c);
            copy.fixtureIds.Add(c.FixtureId,c);
        }
        foreach (var joint in graphJoints)
        {
            var c = joint.CloneFor(Clone(joint.A),Clone(joint.B));
            map.Joints.Add(joint,c);
            copy.graphJoints.Add(c);
            switch (c)
            {
                case DistanceJoint spring: copy.springs.Add(spring); break;
                case RevoluteJoint pivot: copy.pivots.Add(pivot); break;
                case PrismaticJoint slider: copy.sliders.Add(slider); break;
                case WheelJoint wheel: copy.wheels.Add(wheel); break;
                case WeldJoint weld: copy.welds.Add(weld); break;
                default: throw new InvalidOperationException("Unregistered joint type.");
            }
        }
        BodyPair Pair(BodyPair p) => new(Clone(p.A), Clone(p.B));
        foreach (var p in railPairs) copy.railPairs.Add(Pair(p));
        foreach (var p in lastManifolds) copy.lastManifolds.Add(Pair(p));
        foreach (var p in began) copy.began.Add(Pair(p));
        foreach (var p in ended) copy.ended.Add(Pair(p));
        foreach (var p in contacts)
        {
            var c = p;
            c.A = Clone(p.A); c.B = Clone(p.B);
            c.ShapeA = Clone(p.ShapeA); c.ShapeB = Clone(p.ShapeB);
            copy.contacts.Add(c);
        }
        foreach (var ((a,b,feature), impulse) in previous) copy.previous.Add((Clone(a),Clone(b),feature),impulse);
        foreach (var ((a,b),color) in oldColors) copy.oldColors.Add((Clone(a),Clone(b)),color);
        ShapeId Id(ShapeId id) => id == default ? default : id with { WorldId = copy.worldId };
        SensorOverlap Overlap(SensorOverlap p) => new(Clone(p.Sensor),Clone(p.Visitor),Id(p.SensorShape),Id(p.VisitorShape));
        foreach (var p in lastOverlaps)
        {
            var c = Overlap(p);
            copy.lastOverlaps.Add(c);
            copy.lastMembership.Add(c);
        }
        foreach (var p in entries) copy.entries.Add(Overlap(p));
        foreach (var p in exits) copy.exits.Add(Overlap(p));
        foreach (var p in crossings) copy.crossings.Add(p with
        {
            Sensor = Clone(p.Sensor), Visitor = Clone(p.Visitor), SensorShape = Id(p.SensorShape), VisitorShape = Id(p.VisitorShape)
        });
        foreach (var p in moves) copy.moves.Add(p with { Body = p.Body with { WorldId = copy.worldId } });
        foreach (var p in hits) copy.hits.Add(p with { A = p.A with { WorldId = copy.worldId }, B = p.B with { WorldId = copy.worldId } });
        return copy;
    }
}
