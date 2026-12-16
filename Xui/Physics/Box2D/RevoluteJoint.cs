// Point constraint adapted from Box2D v3.2.0 src/revolute_joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed class RevoluteJoint : Joint
{
    private Body a, b;
    private Vector2 localA, localB;
    private readonly float referenceAngle, maxTorque;
    private float axialMass;
    private readonly (float Lower, float Upper)? limits;
    private float step, motorImpulse, lowerImpulse, upperImpulse;

    internal RevoluteJoint(Body a, Body b, Vector2 anchor, float maxTorque, (float Lower, float Upper)? limits)
    {
        this.a = a;
        this.b = b;
        localA = Rotate(anchor - a.Position, -a.Angle);
        localB = Rotate(anchor - b.Position, -b.Angle);
        referenceAngle = b.Angle - a.Angle;
        this.maxTorque = maxTorque;
        this.limits = limits;

    }

    /// <summary>Relative angle from the initial pose in radians, wrapped to ±π.</summary>
    public float Angle => MathF.IEEERemainder(b.Angle - a.Angle - referenceAngle, MathF.Tau);
    public float MotorTorque => step > 0 ? motorImpulse / step : 0;
    public float MotorSpeed
    {
        get;
        set
        {
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == field) return;
            field = value;
            a.Wake();
            b.Wake();
        }
    }

    private float springHertz, springDamping, targetAngle, springImpulse;
    private Softness springSoftness;

    /// <summary>Drive the relative hinge angle toward a target in radians. A frequency of zero disables the spring.</summary>
    public void SetSpring(float hertz, float dampingRatio, float target = 0)
    {
        if (!float.IsFinite(hertz) || hertz < 0) throw new ArgumentOutOfRangeException(nameof(hertz));
        if (!float.IsFinite(dampingRatio) || dampingRatio < 0) throw new ArgumentOutOfRangeException(nameof(dampingRatio));
        if (!float.IsFinite(target)) throw new ArgumentOutOfRangeException(nameof(target));
        springHertz = hertz;
        springDamping = dampingRatio;
        targetAngle = target;
        springImpulse = 0;
        a.Wake();
        b.Wake();
    }

    private Vector2 ra, rb, impulse, bias;
    private Softness softness;
    private float xx, xy, yy;

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        var (s, c) = MathF.SinCos(angle);
        return new(c * v.X - s * v.Y, s * v.X + c * v.Y);
    }

    internal override bool SuppressesCollision => false;
    internal override Body A => a;
    internal override Body B => b;
    public override Vector2 AnchorA => A.Position + Rotate(localA, A.Angle);
    public override Vector2 AnchorB => B.Position + Rotate(localB, B.Angle);

    internal bool Connects(Body body) => a == body || b == body;

    internal override Joint CloneFor(Body first, Body second)
    {
        var clone = (RevoluteJoint)MemberwiseClone();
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
        if (!warmStart) { impulse = default; springImpulse = motorImpulse = lowerImpulse = upperImpulse = 0; }
        step = seconds;
        float inertia = a.InvInertia + b.InvInertia;
        axialMass = inertia > 0 ? 1 / inertia : 0;
        springSoftness = Softness.Create(springHertz, springDamping, seconds);
        ra = Rotate(localA, a.Angle);
        rb = Rotate(localB, b.Angle);
        float mass = a.InvMass + b.InvMass;
        float k11 = mass + a.InvInertia * ra.Y * ra.Y + b.InvInertia * rb.Y * rb.Y;
        float k22 = mass + a.InvInertia * ra.X * ra.X + b.InvInertia * rb.X * rb.X;
        float k12 = -a.InvInertia * ra.X * ra.Y - b.InvInertia * rb.X * rb.Y;
        float det = k11 * k22 - k12 * k12;
        xx = k22 / det;
        yy = k11 / det;
        xy = -k12 / det;
        softness = Softness.Create(MathF.Min(60, .25f / seconds), 1, seconds);
        bias = softness.BiasRate * (a.Position + ra - b.Position - rb);
        ApplyTorque(springImpulse + motorImpulse + lowerImpulse - upperImpulse);
        Apply(impulse);
    }

    internal override void Solve(bool relax)
    {
        if (springHertz > 0)
        {
            float error = MathF.IEEERemainder(Angle - targetAngle, MathF.Tau);
            float speed = b.AngularVelocity - a.AngularVelocity;
            float change = -springSoftness.MassScale * axialMass * (speed + springSoftness.BiasRate * error)
                - springSoftness.ImpulseScale * springImpulse;
            springImpulse += change;
            ApplyTorque(change);
        }
        if (maxTorque > 0)
        {
            float old = motorImpulse;
            motorImpulse = Math.Clamp(old + axialMass * (MotorSpeed - b.AngularVelocity + a.AngularVelocity),
                -step * maxTorque, step * maxTorque);
            ApplyTorque(motorImpulse - old);
        }
        if (limits is { } stops)
        {
            float angle = Angle;
            SolveStop(angle - stops.Lower, 1, ref lowerImpulse, relax);
            SolveStop(stops.Upper - angle, -1, ref upperImpulse, relax);
        }
        Vector2 v = (relax ? Vector2.Zero : bias) + a.SpeedAt(ra) - b.SpeedAt(rb);
        Vector2 delta = new(xx * v.X + xy * v.Y, xy * v.X + yy * v.Y);
        if (!relax) delta = softness.MassScale * delta - softness.ImpulseScale * impulse;
        impulse += delta;
        Apply(delta);
    }

    private void SolveStop(float gap, float sign, ref float accumulated, bool relax)
    {
        bool correct = gap <= 0 && !relax;
        float bias = gap > 0 ? gap / step : correct ? softness.BiasRate * gap : 0;
        float change = -axialMass * (sign * (b.AngularVelocity - a.AngularVelocity) + bias);
        if (correct) change = softness.MassScale * change - softness.ImpulseScale * accumulated;
        float old = accumulated;
        accumulated = MathF.Max(0, old + change);
        ApplyTorque(sign * (accumulated - old));
    }

    private void ApplyTorque(float torqueImpulse)
    {
        if (a.InvMass > 0) a.AngularVelocity -= a.InvInertia * torqueImpulse;
        if (b.InvMass > 0) b.AngularVelocity += b.InvInertia * torqueImpulse;
    }

    private void Apply(Vector2 delta)
    {
        a.Apply(-delta, ra);
        b.Apply(delta, rb);
    }
}
