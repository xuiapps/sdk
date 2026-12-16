// Four independent manifolds per batch, adapted from Box2D v3.2.0 src/contact_solver_wide.inl.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.Intrinsics;

namespace Xui.Physics.Box2D;

public sealed partial class World
{
    /// <summary>Use four-lane impulse kernels for independent contacts of the same graph color.</summary>
    public bool EnableWideContacts { get; set; }
    /// <summary>Allow eight-lane batches when wide contacts and 256-bit SIMD are available.</summary>
    public bool EnableEightLaneContacts { get; set; }
    private int eightBatches;
    public int LastEightLaneBatchCount => eightBatches;
    public int LastWideBatchCount { get; private set; }

    private static int PointCount(ReadOnlySpan<Contact> active, int first) =>
        first + 1 < active.Length && active[first].ShapeA == active[first + 1].ShapeA &&
        active[first].ShapeB == active[first + 1].ShapeB ? 2 : 1;

    private int SolveContactRange(Span<Contact> active, bool relax)
    {
        int batches = 0, eight = 0;
        for (int i = 0; i < active.Length;)
        {
            int points = PointCount(active, i);
            int next = i + points;
            if (EnableWideContacts && Vector.IsHardwareAccelerated && active[i].Color != Overflow &&
                i + 4 * points <= active.Length && active[i].Color == active[i + 4 * points - 1].Color &&
                PointCount(active, next) == points && PointCount(active, next + points) == points &&
                PointCount(active, next + 2 * points) == points)
            {
                if (EnableEightLaneContacts && Vector256.IsHardwareAccelerated &&
                    i + 8 * points <= active.Length && active[i].Color == active[i + 8 * points - 1].Color &&
                    PointCount(active, i + 4 * points) == points && PointCount(active, i + 5 * points) == points &&
                    PointCount(active, i + 6 * points) == points && PointCount(active, i + 7 * points) == points)
                {
                    var group = active.Slice(i, 8 * points);
                    for (int j = 0; j < points; j++) Contact.Normal8(group[j..], points, inverseStep, relax);
                    if (relax) SolveRolling(group, points);
                    if (relax) for (int j = 0; j < points; j++) Contact.Friction8(group[j..], points);
                    batches++; eight++;
                    i += 8 * points;
                    continue;
                }
                for (int j = 0; j < points; j++)
                    Contact.Normal4(ref active[i+j], ref active[i+j+points], ref active[i+j+2*points],
                        ref active[i+j+3*points], inverseStep, relax);
                if (relax) SolveRolling(active.Slice(i, 4 * points), points);
                if (relax)
                    for (int j = 0; j < points; j++)
                        Contact.Friction4(ref active[i+j], ref active[i+j+points], ref active[i+j+2*points], ref active[i+j+3*points]);
                batches++;
                i += 4 * points;
                continue;
            }

            for (int j = i; j < next; j++) active[j].SolveNormal(inverseStep, relax);
            if (relax) SolveRolling(active.Slice(i, points), points);
            if (relax) for (int j = i; j < next; j++) active[j].SolveFriction();
            i = next;
        }
        if (eight > 0) Interlocked.Add(ref eightBatches, eight);
        return batches;
    }

    private partial struct Contact
    {
        private readonly record struct NormalRow(float Speed, float Bias, float Scale, float Decay);

        private NormalRow Row(float invStep, bool relax)
        {
            float s = relax ? CurrentSeparation() : pushSeparation;
            float speed = Vector2.Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Normal);
            bool soft = !relax && s <= 0;
            float bias = s > 0 ? s * invStep : soft ? MathF.Max(softness.MassScale * softness.BiasRate * s, -pushSpeed) : 0;
            return new(speed, bias, soft ? softness.MassScale : 1, soft ? softness.ImpulseScale : 0);
        }

        private readonly record struct NormalPack(Vector4 Speed, Vector4 Bias, Vector4 Scale, Vector4 Decay,
            Vector4 Mass, Vector4 Old);

        private static NormalPack GatherNormals(ref Contact a, ref Contact b, ref Contact c, ref Contact d,
            float invStep, bool relax)
        {
            var a1 = a.Row(invStep, relax); var b1 = b.Row(invStep, relax);
            var c1 = c.Row(invStep, relax); var d1 = d.Row(invStep, relax);
            return new(new(a1.Speed,b1.Speed,c1.Speed,d1.Speed), new(a1.Bias,b1.Bias,c1.Bias,d1.Bias),
                new(a1.Scale,b1.Scale,c1.Scale,d1.Scale), new(a1.Decay,b1.Decay,c1.Decay,d1.Decay),
                new(a.normalMass,b.normalMass,c.normalMass,d.normalMass), new(a.Impulse.X,b.Impulse.X,c.Impulse.X,d.Impulse.X));
        }

        internal static void Normal4(ref Contact a, ref Contact b, ref Contact c, ref Contact d, float invStep, bool relax)
        {
            var p = GatherNormals(ref a, ref b, ref c, ref d, invStep, relax);
            var change = -p.Mass * (p.Scale * p.Speed + p.Bias) - p.Decay * p.Old;
            var next = Vector4.Max(Vector4.Zero, p.Old + change);
            a.StoreNormal(next.X); b.StoreNormal(next.Y); c.StoreNormal(next.Z); d.StoreNormal(next.W);
        }

        private static Vector256<float> Join(Vector4 a, Vector4 b) => Vector256.Create(a.AsVector128(), b.AsVector128());

        internal static void Normal8(Span<Contact> contacts, int stride, float invStep, bool relax)
        {
            var lo = GatherNormals(ref contacts[0], ref contacts[stride], ref contacts[2*stride], ref contacts[3*stride], invStep, relax);
            var hi = GatherNormals(ref contacts[4*stride], ref contacts[5*stride], ref contacts[6*stride], ref contacts[7*stride], invStep, relax);
            var old = Join(lo.Old, hi.Old);
            var change = -Join(lo.Mass,hi.Mass) * (Join(lo.Scale,hi.Scale) * Join(lo.Speed,hi.Speed) + Join(lo.Bias,hi.Bias))
                - Join(lo.Decay,hi.Decay) * old;
            var next = Vector256.Max(Vector256<float>.Zero, old + change);
            for (int i = 0; i < 8; i++) contacts[i * stride].StoreNormal(next[i]);
        }

        private void StoreNormal(float next)
        {
            float delta = next - Impulse.X;
            compression += delta;
            Apply(delta * Normal);
            Impulse.X = next;
        }

        private float TangentSpeed() => Vector2.Dot(B.SpeedAt(rb) - A.SpeedAt(ra), Tangent) + conveyor;

        private readonly record struct FrictionPack(Vector4 Speed, Vector4 Mass, Vector4 Limit, Vector4 Old);

        private static FrictionPack GatherFriction(ref Contact a, ref Contact b, ref Contact c, ref Contact d) =>
            new(new(a.TangentSpeed(),b.TangentSpeed(),c.TangentSpeed(),d.TangentSpeed()),
                new(a.tangentMass,b.tangentMass,c.tangentMass,d.tangentMass),
                new(a.friction*a.Impulse.X,b.friction*b.Impulse.X,c.friction*c.Impulse.X,d.friction*d.Impulse.X),
                new(a.Impulse.Y,b.Impulse.Y,c.Impulse.Y,d.Impulse.Y));

        internal static void Friction4(ref Contact a, ref Contact b, ref Contact c, ref Contact d)
        {
            var p = GatherFriction(ref a, ref b, ref c, ref d);
            var next = Vector4.Clamp(p.Old - p.Speed * p.Mass, -p.Limit, p.Limit);
            a.StoreFriction(next.X); b.StoreFriction(next.Y); c.StoreFriction(next.Z); d.StoreFriction(next.W);
        }

        internal static void Friction8(Span<Contact> contacts, int stride)
        {
            var lo = GatherFriction(ref contacts[0], ref contacts[stride], ref contacts[2*stride], ref contacts[3*stride]);
            var hi = GatherFriction(ref contacts[4*stride], ref contacts[5*stride], ref contacts[6*stride], ref contacts[7*stride]);
            var limit = Join(lo.Limit,hi.Limit);
            var next = Vector256.Clamp(Join(lo.Old,hi.Old) - Join(lo.Speed,hi.Speed) * Join(lo.Mass,hi.Mass), -limit, limit);
            for (int i = 0; i < 8; i++) contacts[i * stride].StoreFriction(next[i]);
        }

        private void StoreFriction(float next)
        {
            Apply((next - Impulse.Y) * Tangent);
            Impulse.Y = next;
        }
    }
}
