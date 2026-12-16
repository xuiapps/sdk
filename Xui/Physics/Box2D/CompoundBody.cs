// Compound mass, local centers and shape ownership adapted from Box2D v3.2.0 src/body.c and src/shape.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A world-scoped fixture identity. Removed identities are never reused.</summary>
public readonly record struct ShapeId(long WorldId, long Serial);

public sealed partial class Body
{
    internal Body? Parent;
    internal Body Rigid => Parent ?? this;
    internal CollisionFilter EffectiveFilter => Parent != null && !HasFilterOverride ? Parent.Filter : Filter;
    internal bool HasFilterOverride;
    internal SurfaceMaterial? MaterialOverride;
    public ShapeId PrimaryShape => FixtureId;
    internal List<Body>? Fixtures;
    internal Vector2 FixtureCenter, LocalCenter;
    internal float FixtureMass, FixtureInertia, UnitMass, UnitInertia;
    internal ShapeId FixtureId;
    internal int ProxyIndex = -1;
    /// <summary>World position of the local frame used to attach fixtures.</summary>
    public Vector2 Origin => Position - RotateLocal(LocalCenter);
    internal Vector2 RotateLocal(Vector2 v) => Vector2.Transform(v, Matrix3x2.CreateRotation(Angle));
}

public sealed partial class World
{
    private readonly List<Body> shapes = [];
    private readonly Dictionary<ShapeId,Body> fixtureIds = [];
    private long nextShapeSerial;

    /// <summary>Create an empty rigid body. Attach shapes in its local frame. Density is kg/m².</summary>
    public Body AddCompound(Vector2 origin, BodyType type = BodyType.Dynamic)
    {
        if (!float.IsFinite(origin.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(origin));
        if (type is < BodyType.Static or > BodyType.Dynamic) throw new ArgumentOutOfRangeException(nameof(type));
        var body = new Body(origin, Vector2.One, type == BodyType.Dynamic ? 1 : 0)
        {
            Fixtures = [], IsKinematic = type == BodyType.Kinematic
        };
        return Register(body, false);
    }

    /// <summary>Attach a circle, capsule or strictly convex polygon with optional skin.</summary>
    public ShapeId AttachShape(Body body, ConvexProxy localShape, float density, bool isSensor = false)
    {
        if (body?.Owner != this || body.Fixtures == null) throw new ArgumentException("Supply a registered compound body.");
        var points = localShape.Points;
        CheckNonnegative(density);
        var unit = ShapeMass.Compute(localShape, 1);
        var data = new MassData(unit.Mass * density, unit.Center, unit.RotationalInertia * density);
        if (!float.IsFinite(data.Mass) || !float.IsFinite(data.RotationalInertia) ||
            !float.IsFinite(data.Center.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(localShape));
        Body fixture = points.Length switch
        {
            1 => new Body(points[0], points[0], localShape.Radius, 0),
            2 => new Body(points[0], points[1], localShape.Radius, 0),
            _ => new Body(default, points, localShape.Radius, data with { Mass = 0 })
        };
        fixture.Parent = body;
        fixture.FixtureCenter = data.Center;
        fixture.UnitMass = unit.Mass;
        fixture.UnitInertia = unit.RotationalInertia;
        fixture.FixtureMass = data.Mass;
        fixture.FixtureInertia = data.RotationalInertia;
        fixture.IsSensor = isSensor;
        fixture.EnableSensorEvents = true;
        fixture.FixtureId = new(worldId, checked(++nextShapeSerial));
        fixture.UpdateBounds();
        fixture.MeasureExtent();
        body.Fixtures.Add(fixture);
        RecomputeCompoundMass(body);
        SyncFixture(fixture);
        AddProxy(fixture);
        fixtureIds.Add(fixture.FixtureId,fixture);
        if (isSensor) sensors.Add(fixture);
        return fixture.FixtureId;
    }

    public bool TryGetShapeBody(ShapeId id, out Body? body)
    {
        bool found = fixtureIds.TryGetValue(id,out var fixture);
        body = fixture?.Rigid;
        return found;
    }

    public bool SetShapeFilter(ShapeId id, CollisionFilter filter)
    {
        if (!fixtureIds.TryGetValue(id,out var fixture)) return false;
        fixture.HasFilterOverride = true;
        fixture.Filter = filter;
        fixture.Rigid.FilterChanged = true;
        fixture.Rigid.Wake();
        return true;
    }

    public bool SetFixtureDensity(ShapeId id, float density)
    {
        if (!fixtureIds.TryGetValue(id,out var fixture) || fixture.Parent == null) return false;
        CheckNonnegative(density);
        float mass = fixture.UnitMass * density, inertia = fixture.UnitInertia * density;
        if (!float.IsFinite(mass) || !float.IsFinite(inertia)) throw new ArgumentOutOfRangeException(nameof(density));
        fixture.FixtureMass = mass;
        fixture.FixtureInertia = inertia;
        RecomputeCompoundMass(fixture.Parent);
        return true;
    }

    public bool RemoveShape(ShapeId id)
    {
        if (!fixtureIds.TryGetValue(id,out var fixture) || fixture.Parent == null) return false;
        fixtureIds.Remove(id);
        var body = fixture.Rigid;
        body.Fixtures!.Remove(fixture);
        RemoveProxy(fixture);
        for (int i = contacts.Count - 1; i >= 0; i--)
        {
            var c = contacts[i];
            if (c.ShapeA != fixture && c.ShapeB != fixture) continue;
            contacts.RemoveAt(i);
            c.A.Wake();
            c.B.Wake();
        }
        if (fixture.IsSensor) sensors.Remove(fixture);
        RecomputeCompoundMass(body);
        return true;
    }

    private void RecomputeCompoundMass(Body body)
    {
        float mass = 0, inertia = 0;
        Vector2 center = default;
        foreach (var f in body.Fixtures!)
        {
            mass += f.FixtureMass;
            center += f.FixtureMass * f.FixtureCenter;
        }
        if (mass > 0) center /= mass;
        foreach (var f in body.Fixtures)
            inertia += f.FixtureInertia + f.FixtureMass * Vector2.DistanceSquared(f.FixtureCenter,center);
        var type = body.Type;
        body.StoredInvMass = mass > 0 ? 1/mass : 1;
        body.StoredInvInertia = inertia > 0 ? 1/inertia : 0;
        if (type == BodyType.Dynamic)
        {
            body.InvMass = body.StoredInvMass;
            body.InvInertia = body.StoredInvInertia;
        }
        var shift = center - body.LocalCenter;
        var translation = body.RotateLocal(shift);
        body.Position += translation;
        body.Velocity += body.AngularVelocity * Body.Perp(translation);
        body.LocalCenter = center;
        float reach = 0;
        foreach (var f in body.Fixtures) reach = MathF.Max(reach,Vector2.Distance(f.FixtureCenter,center) + f.MaximumExtent);
        body.MaximumExtent = reach;
        body.Wake();
        body.FilterChanged = true;
        foreach (var joint in graphJoints)
        {
            if (joint.A != body && joint.B != body) continue;
            joint.ShiftCenter(body,shift);
            joint.ResetImpulse = true;
        }
        topologyChanged = true;
        QueueBounds(body);
    }

    private static void SyncFixture(Body fixture)
    {
        var parent = fixture.Rigid;
        fixture.Angle = parent.Angle;
        fixture.Position = parent.Position + parent.RotateLocal(fixture.FixtureCenter - parent.LocalCenter);
        fixture.UpdateBounds();
    }

    private void AddProxy(Body shape)
    {
        shape.ProxyIndex = shapes.Count;
        shapes.Add(shape);
        broadPhase.Add(new(shape.Min,shape.Max),shape.Rigid.InvMass != 0);
    }

    private void RemoveProxy(Body shape)
    {
        int index = shape.ProxyIndex;
        broadPhase.Remove(index);
        shapes.RemoveAt(index);
        for (int i = index; i < shapes.Count; i++) shapes[i].ProxyIndex = i;
        shape.ProxyIndex = -1;
    }
}
