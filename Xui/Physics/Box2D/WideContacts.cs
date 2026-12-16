// Four independent manifolds per batch, adapted from Box2D v3.2.0 src/contact_solver_wide.inl.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public sealed partial class World
{
    /// <summary>Use four-lane impulse kernels for independent contacts of the same graph color.</summary>
    public bool EnableWideContacts { get; set; }
    public int LastWideBatchCount { get; private set; }

    private static int PointCount(ReadOnlySpan<Contact> active, int first) =>
        first + 1 < active.Length && active[first].A == active[first + 1].A &&
        active[first].B == active[first + 1].B ? 2 : 1;

    private int SolveContactRange(Span<Contact> active, bool relax)
    {
        int batches = 0;
        for (int i = 0; i < active.Length;)
        {
            int points = PointCount(active, i);
            int next = i + points;
            if (EnableWideContacts && Vector.IsHardwareAccelerated && active[i].Color != Overflow &&
                i + 4 * points <= active.Length && active[i].Color == active[i + 4 * points - 1].Color &&
                PointCount(active, next) == points && PointCount(active, next + points) == points &&
                PointCount(active, next + 2 * points) == points)
            {
                for (int j = 0; j < points; j++)
                    Contact.Normal4(ref active[i+j], ref active[i+j+points], ref active[i+j+2*points],
                        ref active[i+j+3*points], inverseStep, relax);
                if (relax)
                    for (int j = 0; j < points; j++)
                        Contact.Friction4(ref active[i+j], ref active[i+j+points], ref active[i+j+2*points], ref active[i+j+3*points]);
                batches++;
                i += 4 * points;
                continue;
            }

            for (int j = i; j < next; j++) active[j].SolveNormal(inverseStep, relax);
            if (relax) for (int j = i; j < next; j++) active[j].SolveFriction();
            i = next;
        }
        return batches;
    }

    private partial struct Contact
    {
        private readonly record struct NormalRow(float Speed, float Bias, float Scale, float Decay);

        private NormalRow Row(float invStep, bool relax)
        {
            float s = relax ? CurrentSeparation() : separation;
            float speed = Vector2.Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Normal);
            bool soft = !relax && s <= 0;
            float bias = s > 0 ? s * invStep : soft ? MathF.Max(softness.MassScale * softness.BiasRate * s, -pushSpeed) : 0;
            return new(speed, bias, soft ? softness.MassScale : 1, soft ? softness.ImpulseScale : 0);
        }

        internal static void Normal4(ref Contact a, ref Contact b, ref Contact c, ref Contact d, float invStep, bool relax)
        {
            var a1 = a.Row(invStep, relax); var b1 = b.Row(invStep, relax);
            var c1 = c.Row(invStep, relax); var d1 = d.Row(invStep, relax);
            var speed = new Vector4(a1.Speed,b1.Speed,c1.Speed,d1.Speed);
            var bias = new Vector4(a1.Bias,b1.Bias,c1.Bias,d1.Bias);
            var scale = new Vector4(a1.Scale,b1.Scale,c1.Scale,d1.Scale);
            var decay = new Vector4(a1.Decay,b1.Decay,c1.Decay,d1.Decay);
            var mass = new Vector4(a.normalMass,b.normalMass,c.normalMass,d.normalMass);
            var old = new Vector4(a.Impulse.X,b.Impulse.X,c.Impulse.X,d.Impulse.X);
            var change = -mass * (scale * speed + bias) - decay * old;
            var next = Vector4.Max(Vector4.Zero, old + change);
            a.StoreNormal(next.X); b.StoreNormal(next.Y); c.StoreNormal(next.Z); d.StoreNormal(next.W);
        }

        private void StoreNormal(float next)
        {
            float delta = next - Impulse.X;
            compression += delta;
            Apply(delta * Normal);
            Impulse.X = next;
        }

        private float TangentSpeed() => Vector2.Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Tangent);

        internal static void Friction4(ref Contact a, ref Contact b, ref Contact c, ref Contact d)
        {
            var speed = new Vector4(a.TangentSpeed(),b.TangentSpeed(),c.TangentSpeed(),d.TangentSpeed());
            var mass = new Vector4(a.tangentMass,b.tangentMass,c.tangentMass,d.tangentMass);
            var mu = new Vector4(a.friction,b.friction,c.friction,d.friction);
            var normal = new Vector4(a.Impulse.X,b.Impulse.X,c.Impulse.X,d.Impulse.X);
            var old = new Vector4(a.Impulse.Y,b.Impulse.Y,c.Impulse.Y,d.Impulse.Y);
            var limit = mu * normal;
            var next = Vector4.Clamp(old - speed * mass, -limit, limit);
            a.StoreFriction(next.X); b.StoreFriction(next.Y); c.StoreFriction(next.Z); d.StoreFriction(next.W);
        }

        private void StoreFriction(float next)
        {
            Apply((next - Impulse.Y) * Tangent);
            Impulse.Y = next;
        }
    }
}
