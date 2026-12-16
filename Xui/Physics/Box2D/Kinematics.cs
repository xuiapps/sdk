// Body modes and target transforms adapted from Box2D v3.2.0 src/body.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public enum BodyType { Static, Kinematic, Dynamic }

public sealed partial class Body
{
    internal float StoredInvMass, StoredInvInertia;
    internal void ClearLoads()
    {
        force = default;
        torque = 0;
    }

    internal bool IsKinematic { get; set; }
    public BodyType Type => IsKinematic ? BodyType.Kinematic : InvMass > 0 ? BodyType.Dynamic : BodyType.Static;
    internal bool InMotion => IsAwake || (IsKinematic && (Velocity != default || AngularVelocity != 0));

    /// <summary>Set prescribed velocities to reach a kinematic pose over the next interval.</summary>
    public void SetTargetTransform(Vector2 center, float angle, float seconds)
    {
        if (!IsKinematic) throw new InvalidOperationException("A target transform requires a kinematic body.");
        if (!float.IsFinite(center.LengthSquared()) || !float.IsFinite(angle) || !(seconds > 0 && float.IsFinite(1 / seconds)))
            throw new ArgumentOutOfRangeException(nameof(seconds));
        Velocity = (center - Position) / seconds;
        AngularVelocity = MathF.IEEERemainder(angle - Angle, MathF.Tau) / seconds;
    }
}

public sealed partial class World
{
    /// <summary>Change motion type in place. A previously dynamic body recovers its mass.
    /// For an originally static shape, mass is computed at the supplied density.</summary>
    public void SetBodyType(Body body, BodyType type, float density = 1)
    {
        if (body?.Owner != this) throw new ArgumentException("Supply a registered body.", nameof(body));
        if (type is < BodyType.Static or > BodyType.Dynamic) throw new ArgumentOutOfRangeException(nameof(type));
        if (body.Type == type) return;
        if (body.IsChainSegment && type != BodyType.Static) throw new ArgumentException("Chain terrain must be static.");
        if (!(density > 0 && float.IsFinite(density))) throw new ArgumentOutOfRangeException(nameof(density));
        if (body.InvMass != 0)
        {
            body.StoredInvMass = body.InvMass;
            body.StoredInvInertia = body.InvInertia;
        }
        else if (type == BodyType.Dynamic && body.StoredInvMass == 0)
        {
            float mass, inertia;
            if (body.Vertices.IsEmpty)
            {
                var size = 2 * body.HalfSize;
                mass = density * size.X * size.Y;
                inertia = mass * size.LengthSquared() / 12;
            }
            else if (body.Vertices.Length > ConvexHull.MaxPoints)
            {
                // AddPolygon also accepts prevalidated Xui polygons with up to 32 corners.
                // Integrate this existing core around its centroid.
                var points = body.Vertices;
                float twiceArea = 0, moment = 0;
                for (int i = 0; i < points.Length; i++)
                {
                    var a = points[i];
                    var b = points[(i+1)%points.Length];
                    float cross = Body.Cross(a,b);
                    twiceArea += cross;
                    moment += cross * (a.LengthSquared() + Vector2.Dot(a,b) + b.LengthSquared());
                }
                mass = density * twiceArea / 2;
                inertia = density * moment / 12;
            }
            else
            {
                var unit = ShapeMass.Compute(new(body.Vertices,body.Radius),density);
                mass = unit.Mass;
                inertia = unit.RotationalInertia;
            }
            if (!(mass > 0 && inertia > 0 && float.IsFinite(1/mass) && float.IsFinite(1/inertia)
                && float.IsFinite(mass) && float.IsFinite(inertia))) throw new ArgumentOutOfRangeException(nameof(density));
            body.StoredInvMass = 1/mass;
            body.StoredInvInertia = 1/inertia;
        }
        body.InvMass = type == BodyType.Dynamic ? body.StoredInvMass : 0;
        body.InvInertia = type == BodyType.Dynamic ? body.StoredInvInertia : 0;
        body.IsKinematic = type == BodyType.Kinematic;
        if (type == BodyType.Static)
        {
            body.Velocity = default;
            body.AngularVelocity = 0;
        }
        body.ClearLoads();
        body.Wake();
        body.FilterChanged = true;
        if (body.Fixtures == null) broadPhase.SetDynamic(body.ProxyIndex, type == BodyType.Dynamic);
        else foreach (var fixture in body.Fixtures) broadPhase.SetDynamic(fixture.ProxyIndex,type == BodyType.Dynamic);
        topologyChanged = true;
        foreach (var joint in graphJoints)
        {
            if (joint.A != body && joint.B != body) continue;
            joint.Color = -1;
            joint.ResetImpulse = true;
            joint.A.Wake();
            joint.B.Wake();
        }
    }

    public Body AddKinematicBox(Vector2 center, Vector2 size, bool isSensor = false) =>
        Prescribe(AddBox(center, size, 0, isSensor));
    public Body AddKinematicCircle(Vector2 center, float radius, bool isSensor = false) =>
        Prescribe(AddCircle(center, radius, 0, isSensor));
    public Body AddKinematicCapsule(Vector2 a, Vector2 b, float radius, bool isSensor = false) =>
        Prescribe(AddCapsule(a, b, radius, 0, isSensor));
    public Body AddKinematicPolygon(Vector2 origin, ReadOnlySpan<Vector2> vertices, bool isSensor = false) =>
        Prescribe(AddPolygon(origin, vertices, 0, isSensor));

    private static Body Prescribe(Body body)
    {
        body.IsKinematic = true;
        return body;
    }
}
