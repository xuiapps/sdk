// Ported from Box2D v3.2.0 src/weld_joint.c, independent angular and point constraints.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed class WeldJoint : Joint
{
    private Body a, b;
    internal override Body A => a;
    internal override Body B => b;
    private Vector2 localA, localB;
    private readonly float referenceAngle, linearHertz, angularHertz, damping;
    private Softness linear, angular;
    private float spinImpulse, dt;
    private Vector2 impulse;
    private static Vector2 Rotate(Vector2 v, float angle) => Vector2.Transform(v, Matrix3x2.CreateRotation(angle));
    public Vector2 AnchorA => A.Position + Rotate(localA, A.Angle);
    public Vector2 AnchorB => B.Position + Rotate(localB, B.Angle);
    public Vector2 Force => dt > 0 ? impulse / dt : default;
    public float Torque => dt > 0 ? spinImpulse / dt : 0;

    internal WeldJoint(Body a, Body b, Vector2 anchor, float linearHz, float angularHz, float dampingRatio)
    {
        this.a = a; this.b = b;
        localA = Rotate(anchor - a.Position, -a.Angle);
        localB = Rotate(anchor - b.Position, -b.Angle);
        referenceAngle = b.Angle - a.Angle;
        linearHertz = linearHz; angularHertz = angularHz; damping = dampingRatio;
    }

    internal override Joint CloneFor(Body first, Body second)
    {
        var clone = (WeldJoint)MemberwiseClone();
        clone.a = first;
        clone.b = second;
        return clone;
    }

    internal override void ShiftCenter(Body body, Vector2 shift)
    {
        if (A == body) localA -= shift;
        else localB -= shift;
    }

    internal override void Prepare(float step, bool warm)
    {
        dt = step;
        var hard = Softness.Create(MathF.Min(60, .25f / step), 2, step);
        linear = linearHertz == 0 ? hard : Softness.Create(linearHertz, damping, step);
        angular = angularHertz == 0 ? hard : Softness.Create(angularHertz, damping, step);
        if (!warm) { impulse = default; spinImpulse = 0; }
        A.Apply(-impulse, Rotate(localA, A.Angle));
        B.Apply(impulse, Rotate(localB, B.Angle));
        if (A.InvMass > 0) A.AngularVelocity -= A.InvInertia * spinImpulse;
        if (B.InvMass > 0) B.AngularVelocity += B.InvInertia * spinImpulse;
    }

    internal override void Solve(bool relax)
    {
        var angularScale = relax && angularHertz == 0 ? new Softness(0,1,0) : angular;
        float angle = MathF.IEEERemainder(B.Angle - A.Angle - referenceAngle, MathF.Tau);
        float inertia = A.InvInertia + B.InvInertia;
        float twist = inertia == 0 ? 0 : -angularScale.MassScale *
            (B.AngularVelocity - A.AngularVelocity + angularScale.BiasRate * angle) / inertia - angularScale.ImpulseScale * spinImpulse;
        spinImpulse += twist;
        if (A.InvMass > 0) A.AngularVelocity -= A.InvInertia * twist;
        if (B.InvMass > 0) B.AngularVelocity += B.InvInertia * twist;

        var ra = Rotate(localA, A.Angle); var rb = Rotate(localB, B.Angle);
        var scale = relax && linearHertz == 0 ? new Softness(0,1,0) : linear;
        var error = B.Position - A.Position + rb - ra;
        var speed = B.SpeedAt(rb) - A.SpeedAt(ra) + scale.BiasRate * error;
        float m = A.InvMass + B.InvMass;
        float xx = m + A.InvInertia * ra.Y * ra.Y + B.InvInertia * rb.Y * rb.Y;
        float xy = -A.InvInertia * ra.X * ra.Y - B.InvInertia * rb.X * rb.Y;
        float yy = m + A.InvInertia * ra.X * ra.X + B.InvInertia * rb.X * rb.X;
        var solution = new Vector2(yy * speed.X - xy * speed.Y, xx * speed.Y - xy * speed.X) / (xx * yy - xy * xy);
        var delta = -scale.MassScale * solution - scale.ImpulseScale * impulse;
        impulse += delta;
        A.Apply(-delta,ra); B.Apply(delta,rb);
    }
}

public sealed partial class World
{
    private readonly List<WeldJoint> welds = [];
    public WeldJoint AddWeld(Body a, Body b, Vector2 anchor, float linearHertz = 0, float angularHertz = 0, float dampingRatio = 1)
    {
        if (a == b || a.Owner != this || b.Owner != this || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("A weld requires two registered bodies including a dynamic body.");
        if (!float.IsFinite(anchor.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(anchor));
        var joint = new WeldJoint(a,b,anchor,FiniteNonnegative(linearHertz),FiniteNonnegative(angularHertz),FiniteNonnegative(dampingRatio));
        welds.Add(joint);
        graphJoints.Add(joint);
        islandsDirty = true;
        railPairs.Add(new(a,b)); railPairs.Add(new(b,a));
        a.Wake(); b.Wake();
        return joint;
    }

    public bool RemoveJoint(WeldJoint joint) => welds.Remove(joint) && ReleaseJoint(joint, true);
}
