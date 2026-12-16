// Adapted from Box2D v3.2.0 src/wheel_joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A sprung axle that permits independent wheel rotation about the anchor.</summary>
public sealed class WheelJoint : Joint
{
    private Body a, b;
    internal override Body A => a;
    internal override Body B => b;
    public override Vector2 AnchorA => A.Position + Rotate(localA, A.Angle);
    public override Vector2 AnchorB => B.Position + Rotate(localB, B.Angle);
    private readonly Vector2 localAxis;
    private Vector2 localA, localB;
    private readonly float hertz, damping, maxTorque;
    private Vector2 axis, perp;
    private float travel, offset, a1, a2, s1, s2, step;
    private float axialMass, lateralMass, angularMass, springImpulse, sideImpulse, motorImpulse;
    private Softness spring, guide;
    private readonly (float Lower, float Upper)? limits;
    private float lowerImpulse, upperImpulse;
    private static Vector2 Rotate(Vector2 v, float angle) => Vector2.Transform(v, Matrix3x2.CreateRotation(angle));

    internal WheelJoint(Body chassis, Body wheel, Vector2 anchor, Vector2 direction,
        float hertz, float damping, float maxTorque, (float Lower, float Upper)? limits)
    {
        this.a = chassis;
        this.b = wheel;
        localA = Rotate(anchor - A.Position, -A.Angle);
        localB = Rotate(anchor - B.Position, -B.Angle);
        localAxis = Rotate(direction, -A.Angle);
        this.limits = limits;
        this.hertz = hertz;
        this.damping = damping;
        this.maxTorque = maxTorque;
    }

    /// <summary>Target wheel speed relative to the chassis in radians per second.</summary>
    public float MotorSpeed
    {
        get;
        set
        {
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == field) return;
            field = value;
            A.Wake();
            B.Wake();
        }
    }

    public float MotorTorque => step > 0 ? motorImpulse / step : 0;
    public float Translation => Vector2.Dot(Rotate(localAxis, A.Angle),
        B.Position - A.Position + Rotate(localB, B.Angle) - Rotate(localA, A.Angle));

    private void Geometry()
    {
        var ra = Rotate(localA, A.Angle);
        var rb = Rotate(localB, B.Angle);
        var d = B.Position - A.Position + rb - ra;
        axis = Rotate(localAxis, A.Angle);
        perp = new(-axis.Y, axis.X);
        travel = Vector2.Dot(d, axis);
        offset = Vector2.Dot(d, perp);
        a1 = Body.Cross(d + ra, axis);
        a2 = Body.Cross(rb, axis);
        s1 = Body.Cross(d + ra, perp);
        s2 = Body.Cross(rb, perp);
    }

    internal override Joint CloneFor(Body first, Body second)
    {
        var clone = (WheelJoint)MemberwiseClone();
        clone.a = first;
        clone.b = second;
        return clone;
    }

    internal override void ShiftCenter(Body body, Vector2 shift)
    {
        if (A == body) localA -= shift;
        else localB -= shift;
    }

    internal override void Prepare(float seconds, bool warmStart)
    {
        if (!warmStart) { springImpulse = sideImpulse = motorImpulse = lowerImpulse = upperImpulse = 0; }
        step = seconds;
        Geometry();
        spring = Softness.Create(hertz, damping, step);
        guide = Softness.Create(MathF.Min(60, .25f / step), 2, step);
        float mass = A.InvMass + B.InvMass;
        lateralMass = 1 / (mass + A.InvInertia * s1 * s1 + B.InvInertia * s2 * s2);
        axialMass = 1 / (mass + A.InvInertia * a1 * a1 + B.InvInertia * a2 * a2);
        float inertia = A.InvInertia + B.InvInertia;
        angularMass = inertia > 0 ? 1 / inertia : 0;
        Apply(axis, a1, a2, springImpulse + lowerImpulse - upperImpulse);
        Apply(perp, s1, s2, sideImpulse);
        ApplyTorque(motorImpulse);
    }

    private float Speed(Vector2 direction, float armA, float armB) =>
        Vector2.Dot(direction, B.Velocity - A.Velocity) + armB * B.AngularVelocity - armA * A.AngularVelocity;

    internal override void Solve(bool relax)
    {
        if (relax) Geometry();
        float previous = motorImpulse;
        float delta = angularMass * (MotorSpeed - B.AngularVelocity + A.AngularVelocity);
        motorImpulse = Math.Clamp(previous + delta, -step * maxTorque, step * maxTorque);
        ApplyTorque(motorImpulse - previous);

        delta = -spring.MassScale * axialMass * (Speed(axis, a1, a2) + spring.BiasRate * travel)
            - spring.ImpulseScale * springImpulse;
        springImpulse += delta;
        Apply(axis, a1, a2, delta);

        if (limits is { } stops)
        {
            SolveStop(travel - stops.Lower, 1, ref lowerImpulse, relax);
            SolveStop(stops.Upper - travel, -1, ref upperImpulse, relax);
        }

        float speed = Speed(perp, s1, s2);
        delta = relax ? -lateralMass * speed :
            -guide.MassScale * lateralMass * (speed + guide.BiasRate * offset) - guide.ImpulseScale * sideImpulse;
        sideImpulse += delta;
        Apply(perp, s1, s2, delta);
    }

    private void SolveStop(float gap, float sign, ref float accumulated, bool relax)
    {
        bool correct = !relax && gap <= 0;
        float bias = gap > 0 ? gap / step : correct ? guide.BiasRate * gap : 0;
        float delta = -axialMass * (sign * Speed(axis, a1, a2) + bias);
        if (correct) delta = guide.MassScale * delta - guide.ImpulseScale * accumulated;
        float old = accumulated;
        accumulated = MathF.Max(0, old + delta);
        Apply(axis, a1, a2, sign * (accumulated - old));
    }

    private void ApplyTorque(float impulse)
    {
        if (A.InvMass > 0) A.AngularVelocity -= A.InvInertia * impulse;
        if (B.InvMass > 0) B.AngularVelocity += B.InvInertia * impulse;
    }

    private void Apply(Vector2 direction, float armA, float armB, float impulse)
    {
        var p = impulse * direction;
        if (A.InvMass > 0) A.Velocity -= A.InvMass * p;
        if (B.InvMass > 0) B.Velocity += B.InvMass * p;
        if (A.InvMass > 0) A.AngularVelocity -= A.InvInertia * armA * impulse;
        if (B.InvMass > 0) B.AngularVelocity += B.InvInertia * armB * impulse;
    }
}
