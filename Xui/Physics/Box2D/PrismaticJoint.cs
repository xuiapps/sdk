// Motor, unilateral travel limits and coupled rail constraint adapted from
// Box2D v3.2.0 src/prismatic_joint.c. SPDX-License-Identifier: MIT
// SPDX-FileCopyrightText: 2023 Erin Catto
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A slider along A's local rail. Distances are metres, force is newtons.</summary>
public sealed class PrismaticJoint : Joint
{
    private Body a, b;
    internal override Body A => a;
    internal override Body B => b;
    private readonly Vector2 localAxis;
    private Vector2 localA, localB;
    private readonly float referenceAngle, lower, upper, maxForce;
    private Softness softness;
    private Vector2 axis, perp;
    private float a1, a2, s1, s2, axialMass, k11, k12, k22, determinant;
    private float travel, sideError, angleError, dt, motor, low, high, side, twist;
    private static Vector2 Rotate(Vector2 v, float angle) => Vector2.Transform(v, Matrix3x2.CreateRotation(angle));

    internal PrismaticJoint(Body a, Body b, Vector2 anchor, Vector2 direction, float lower, float upper, float maxForce)
    {
        this.a = a; this.b = b;
        localA = Rotate(anchor - a.Position, -a.Angle);
        localB = Rotate(anchor - b.Position, -b.Angle);
        localAxis = Rotate(direction, -a.Angle);
        referenceAngle = b.Angle - a.Angle;
        this.lower = lower; this.upper = upper; this.maxForce = maxForce;
    }

    public float Translation => Vector2.Dot(Rotate(localAxis, A.Angle),
        B.Position + Rotate(localB, B.Angle) - A.Position - Rotate(localA, A.Angle));
    public float MotorForce => dt > 0 ? motor / dt : 0;
    public float MotorSpeed
    {
        get;
        set
        {
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == field) return;
            field = value;
            A.Wake(); B.Wake();
        }
    }

    public override Vector2 AnchorA => A.Position + Rotate(localA, A.Angle);
    public override Vector2 AnchorB => B.Position + Rotate(localB, B.Angle);
    internal bool Connects(Body body) => A == body || B == body;

    internal override Joint CloneFor(Body first, Body second)
    {
        var clone = (PrismaticJoint)MemberwiseClone();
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
        if (!warmStart) { motor = low = high = side = twist = 0; }
        dt = seconds;
        softness = Softness.Create(MathF.Min(60, .25f / dt), 2, dt);
        UpdateGeometry();
        Apply(axis, a1, a2, motor + low - high, 0);
        Apply(perp, s1, s2, side, twist);
    }

    private void UpdateGeometry()
    {
        var ra = Rotate(localA, A.Angle);
        var rb = Rotate(localB, B.Angle);
        var d = B.Position - A.Position + rb - ra;
        axis = Rotate(localAxis, A.Angle);
        perp = new(-axis.Y, axis.X);
        travel = Vector2.Dot(axis, d);
        sideError = Vector2.Dot(perp, d);
        angleError = MathF.IEEERemainder(B.Angle - A.Angle - referenceAngle, 2 * MathF.PI);
        a1 = Body.Cross(d + ra, axis); a2 = Body.Cross(rb, axis);
        s1 = Body.Cross(d + ra, perp); s2 = Body.Cross(rb, perp);
        float mass = A.InvMass + B.InvMass;
        axialMass = 1 / (mass + A.InvInertia * a1 * a1 + B.InvInertia * a2 * a2);
        k11 = mass + A.InvInertia * s1 * s1 + B.InvInertia * s2 * s2;
        k12 = A.InvInertia * s1 + B.InvInertia * s2;
        k22 = A.InvInertia + B.InvInertia;
        determinant = k11 * k22 - k12 * k12;
    }

    private float Speed(Vector2 direction, float armA, float armB) =>
        Vector2.Dot(direction, B.Velocity - A.Velocity) + armB * B.AngularVelocity - armA * A.AngularVelocity;

    internal override void Solve(bool relax)
    {
        if (relax) UpdateGeometry();
        float old = motor;
        motor = Math.Clamp(old + axialMass * (MotorSpeed - Speed(axis, a1, a2)), -dt * maxForce, dt * maxForce);
        Apply(axis, a1, a2, motor - old, 0);
        Limit(travel - lower, 1, ref low, relax);
        Limit(upper - travel, -1, ref high, relax);

        float bias = relax ? 0 : softness.BiasRate;
        float v = Speed(perp, s1, s2) + bias * sideError;
        float w = B.AngularVelocity - A.AngularVelocity + bias * angleError;
        float lateral = determinant > 0 ? (k12 * w - k22 * v) / determinant : -v / k11;
        float angular = determinant > 0 ? (k12 * v - k11 * w) / determinant : 0;
        if (!relax)
        {
            lateral = softness.MassScale * lateral - softness.ImpulseScale * side;
            angular = softness.MassScale * angular - softness.ImpulseScale * twist;
        }
        side += lateral; twist += angular;
        Apply(perp, s1, s2, lateral, angular);
    }

    private void Limit(float distance, float sign, ref float impulse, bool relax)
    {
        if (distance > 0 && distance >= .25f * (upper - lower))
        {
            impulse = 0;
            return;
        }
        bool soft = !relax && distance <= 0;
        float bias = distance > 0 ? MathF.Min(distance, 1) / dt : soft ? softness.BiasRate * distance : 0;
        float old = impulse;
        float delta = -axialMass * (sign * Speed(axis, a1, a2) + bias);
        if (soft) delta = softness.MassScale * delta - softness.ImpulseScale * old;
        impulse = MathF.Max(0, old + delta);
        Apply(axis, a1, a2, sign * (impulse - old), 0);
    }

    private void Apply(Vector2 direction, float armA, float armB, float linear, float angular)
    {
        var p = direction * linear;
        if (A.InvMass > 0) A.Velocity -= A.InvMass * p;
        if (A.InvMass > 0) A.AngularVelocity -= A.InvInertia * (armA * linear + angular);
        if (B.InvMass > 0) B.Velocity += B.InvMass * p;
        if (B.InvMass > 0) B.AngularVelocity += B.InvInertia * (armB * linear + angular);
    }
}
