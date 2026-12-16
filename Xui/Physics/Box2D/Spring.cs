// Centred-anchor, unlimited spring mode from Box2D v3.2.0 src/distance_joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

internal sealed class Spring(Body a, Body b, float restLength, float stiffness, float damping)
{
    private readonly float axialMass = 1 / (a.InvMass + b.InvMass);
    private float impulse;
    private Softness softness;

    internal Body A => a;
    internal Body B => b;
    internal bool IsActive => a.IsAwake || b.IsAwake;

    internal bool Connects(Body body) => a == body || b == body;

    internal void Prepare(float step)
    {
        float omega = MathF.Sqrt(stiffness / axialMass);
        softness = Softness.Create(omega / (2 * MathF.PI), damping / (2 * axialMass * omega), step);
        Apply(impulse * PhysicsMath.Normalize(b.Position - a.Position, out _));
    }

    internal void Solve()
    {
        Vector2 axis = PhysicsMath.Normalize(b.Position - a.Position, out float length);
        float speed = Vector2.Dot(b.Velocity - a.Velocity, axis);
        float bias = softness.BiasRate * (length - restLength);
        float change = -axialMass * softness.MassScale * (speed + bias) - softness.ImpulseScale * impulse;
        impulse += change;
        Apply(change * axis);
    }

    private void Apply(Vector2 p)
    {
        a.Velocity -= a.InvMass * p;
        b.Velocity += b.InvMass * p;
    }
}
