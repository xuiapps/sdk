// Adapted from Box2D v3.2.0 src/body.c and src/solver.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    private Vector2 force;
    private float torque;
    public float Mass => InvMass == 0 ? 0 : 1 / InvMass;
    public float RotationalInertia => InvInertia == 0 ? 0 : 1 / InvInertia;
    public float GravityScale { get; set => field = float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value)); } = 1;
    public float LinearDamping { get; set => field = Nonnegative(value); }
    public float AngularDamping { get; set => field = Nonnegative(value); }

    private static float Nonnegative(float value) =>
        value >= 0 && float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));

    private bool AcceptLoad(bool wake)
    {
        if (wake && Sleeping && InvMass > 0) Wake();
        return IsAwake;
    }

    private static void CheckVector(Vector2 v)
    {
        if (!float.IsFinite(v.X) || !float.IsFinite(v.Y)) throw new ArgumentOutOfRangeException(nameof(v));
    }

    /// <summary>Accumulate a world-space force in newtons until the next step.</summary>
    public void ApplyForce(Vector2 value, Vector2 point, bool wake = true)
    {
        CheckVector(value); CheckVector(point);
        if (!AcceptLoad(wake)) return;
        force += value;
        torque += Cross(point - Position, value);
    }

    public void ApplyForceToCenter(Vector2 value, bool wake = true) => ApplyForce(value, Position, wake);

    public void ApplyTorque(float value, bool wake = true)
    {
        if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (AcceptLoad(wake)) torque += value;
    }

    /// <summary>Immediately apply an impulse in N·s at a world-space point.</summary>
    public void ApplyLinearImpulse(Vector2 value, Vector2 point, bool wake = true)
    {
        CheckVector(value); CheckVector(point);
        if (!AcceptLoad(wake)) return;
        Apply(value, point - Position);
        Owner?.LimitSpeed(this);
    }

    public void ApplyLinearImpulseToCenter(Vector2 value, bool wake = true) => ApplyLinearImpulse(value, Position, wake);

    public void ApplyAngularImpulse(float value, bool wake = true)
    {
        if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (AcceptLoad(wake)) AngularVelocity += InvInertia * value;
    }

    internal void IntegrateLoads(Vector2 gravity, float seconds)
    {
        Velocity = Velocity / (1 + seconds * LinearDamping)
            + (seconds * InvMass) * force + (seconds * GravityScale) * gravity;
        AngularVelocity = AngularVelocity / (1 + seconds * AngularDamping) + seconds * InvInertia * torque;
    }

    internal void FinishLoads(Vector2 gravity, float seconds, bool lastSubstep)
    {
        if (MotionFraction < 1)
        {
            float remaining = (1 - MotionFraction) * seconds;
            Velocity -= remaining * (GravityScale * gravity + InvMass * force);
            AngularVelocity -= remaining * InvInertia * torque;
        }
        if (lastSubstep) ClearLoads();
    }
}
