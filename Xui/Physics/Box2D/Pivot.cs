// Point constraint adapted from Box2D v3.2.0 src/revolute_joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

internal sealed class Pivot(Body a, Body b, Vector2 anchor)
{
    private readonly Vector2 localA = Rotate(anchor - a.Position, -a.Angle);
    private readonly Vector2 localB = Rotate(anchor - b.Position, -b.Angle);
    private Vector2 ra, rb, impulse, bias;
    private Softness softness;
    private float xx, xy, yy;

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        var (s, c) = MathF.SinCos(angle);
        return new(c * v.X - s * v.Y, s * v.X + c * v.Y);
    }

    internal Body A => a;
    internal Body B => b;
    internal bool IsActive => a.IsAwake || b.IsAwake;

    internal bool Connects(Body body) => a == body || b == body;

    internal void Prepare(float seconds)
    {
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
        Apply(impulse);
    }

    internal void Solve(bool relax)
    {
        Vector2 v = (relax ? Vector2.Zero : bias) + a.SpeedAt(ra) - b.SpeedAt(rb);
        Vector2 delta = new(xx * v.X + xy * v.Y, xy * v.X + yy * v.Y);
        if (!relax) delta = softness.MassScale * delta - softness.ImpulseScale * impulse;
        impulse += delta;
        Apply(delta);
    }

    private void Apply(Vector2 delta)
    {
        a.Apply(-delta, ra);
        b.Apply(delta, rb);
    }
}
