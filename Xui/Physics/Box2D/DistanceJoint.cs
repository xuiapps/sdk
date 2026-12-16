// Adapted from Box2D v3.2.0 src/distance_joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>A spring, rigid rod or force-limited winch between body-local anchors.</summary>
public sealed class DistanceJoint : Joint
{
    private Body a, b;
    internal override bool SuppressesCollision => false;
    internal override Body A => a;
    internal override Body B => b;
    internal bool Connects(Body body) => A == body || B == body;

    private Vector2 localA, localB;
    private float restLength;
    private readonly float frequency, damping, maxForce;
    private float minSpringForce = -float.MaxValue, maxSpringForce = float.MaxValue;
    private readonly (float Min, float Max)? limits;
    private readonly bool rigid;
    private float step, mass, impulse, lower, upper, motor;
    private Softness spring, guide;
    private Vector2 ra, rb, axis;
    private float length;

    internal DistanceJoint(Body a, Body b, Vector2 anchorA, Vector2 anchorB, float restLength,
        float frequency, float damping, (float Min, float Max)? limits, float maxForce, bool rigid)
    {
        this.a = a; this.b = b;
        localA = Rotate(anchorA - a.Position, -a.Angle);
        localB = Rotate(anchorB - b.Position, -b.Angle);
        this.restLength = restLength;
        this.frequency = frequency;
        this.damping = damping;
        this.limits = limits;
        this.maxForce = maxForce;
        this.rigid = rigid;
    }

    private static Vector2 Rotate(Vector2 v, float angle) => Vector2.Transform(v, Matrix3x2.CreateRotation(angle));
    public override Vector2 AnchorA => A.Position + Rotate(localA, A.Angle);
    public override Vector2 AnchorB => B.Position + Rotate(localB, B.Angle);
    public float Length => Vector2.Distance(AnchorA, AnchorB);
    public float MotorForce => step > 0 ? motor / step : 0;
    public float AxialForce => step > 0 ? (impulse + lower - upper + motor) / step : 0;
    public float SpringForce => step > 0 ? impulse / step : 0;
    public float RestLength
    {
        get => restLength;
        set
        {
            if (!(value > 0 && float.IsFinite(value))) throw new ArgumentOutOfRangeException(nameof(value));
            restLength = value;
            impulse = lower = upper = 0;
            A.Wake(); B.Wake();
        }
    }

    /// <summary>Limit signed axial spring force, in newtons. Negative force pulls the anchors together.</summary>
    public void SetSpringForceRange(float lowerForce, float upperForce)
    {
        if (!float.IsFinite(lowerForce) || !float.IsFinite(upperForce)) throw new ArgumentOutOfRangeException(nameof(lowerForce));
        minSpringForce = MathF.Min(lowerForce, upperForce);
        maxSpringForce = MathF.Max(lowerForce, upperForce);
        A.Wake(); B.Wake();
    }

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

    private void Geometry()
    {
        ra = Rotate(localA, A.Angle);
        rb = Rotate(localB, B.Angle);
        axis = PhysicsMath.Normalize(B.Position - A.Position + rb - ra, out length);
    }

    internal override Joint CloneFor(Body first, Body second)
    {
        var clone = (DistanceJoint)MemberwiseClone();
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
        if (!warmStart) { impulse = lower = upper = motor = 0; }
        step = seconds;
        Geometry();
        float ca = Body.Cross(ra, axis), cb = Body.Cross(rb, axis);
        float inverse = A.InvMass + B.InvMass + A.InvInertia * ca * ca + B.InvInertia * cb * cb;
        mass = inverse > 0 ? 1 / inverse : 0;
        if (frequency > 0) spring = Softness.Create(frequency, damping, step);
        guide = Softness.Create(MathF.Min(60, .25f / step), 2, step);
        Apply(impulse + lower - upper + motor);
    }

    private float Speed => Vector2.Dot(axis, B.SpeedAt(rb) - A.SpeedAt(ra));

    internal override void Solve(bool relax)
    {
        if (relax) Geometry();
        if (rigid || frequency > 0)
        {
            var soft = rigid ? guide : spring;
            float change = rigid && relax ? -mass * Speed :
                -soft.MassScale * mass * (Speed + soft.BiasRate * (length - restLength)) - soft.ImpulseScale * impulse;
            float previous = impulse;
            impulse = rigid ? previous + change : Math.Clamp(previous + change,step*minSpringForce,step*maxSpringForce);
            Apply(impulse-previous);
        }
        if (rigid) return;
        if (maxForce > 0)
        {
            float old = motor;
            motor = Math.Clamp(old + mass * (MotorSpeed - Speed), -step * maxForce, step * maxForce);
            Apply(motor - old);
        }
        if (limits is { } stop)
        {
            Limit(length - stop.Min, 1, ref lower, relax);
            Limit(stop.Max - length, -1, ref upper, relax);
        }
    }

    private void Limit(float gap, float sign, ref float accumulated, bool relax)
    {
        bool correct = gap <= 0 && !relax;
        float bias = gap > 0 ? gap / step : correct ? guide.BiasRate * gap : 0;
        float change = -mass * (sign * Speed + bias);
        if (correct) change = guide.MassScale * change - guide.ImpulseScale * accumulated;
        float old = accumulated;
        accumulated = MathF.Max(0, old + change);
        Apply(sign * (accumulated - old));
    }

    private void Apply(float change)
    {
        var p = change * axis;
        A.Apply(-p, ra);
        B.Apply(p, rb);
    }
}
