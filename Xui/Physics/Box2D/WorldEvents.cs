// Adapted from Box2D v3.2.0 src/solver.c (movement and contact hit events).
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

public readonly record struct BodyMoveEvent(BodyId Body, Vector2 Position, float Angle, bool FellAsleep);
public readonly record struct ContactHitEvent(BodyId A, BodyId B, Vector2 Point, Vector2 Normal, float ApproachSpeed);

public sealed partial class Body
{
    internal bool WasAwake;
    public bool EnableHitEvents { get; set; }
}

public sealed partial class World
{
    private readonly List<BodyMoveEvent> moves = [];
    private readonly List<ContactHitEvent> hits = [];
    public ReadOnlySpan<BodyMoveEvent> BodyMoveEvents => CollectionsMarshal.AsSpan(moves);
    public ReadOnlySpan<ContactHitEvent> ContactHitEvents => CollectionsMarshal.AsSpan(hits);
    public float HitEventThreshold
    {
        get;
        set => field = value >= 0 && float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    } = 1;

    private void PublishMoves()
    {
        foreach (var b in SolverBodies)
        {
            bool slept = b.WasAwake && b.Sleeping;
            if (b.WasAwake || b.IsKinematic && b.InMotion) moves.Add(new(b.Id, b.Position, b.Angle, slept));
        }
    }

    private partial struct Contact
    {
        internal float Approach => -approachSpeed;
        internal Vector2 HitPoint => B.Type == BodyType.Static ? B.Position + rb : A.Position + ra;
        internal float NormalCompression => compression;
    }

    private void PublishHits(ReadOnlySpan<Contact> active)
    {
        for (int i = 0; i < active.Length;)
        {
            int end = i + PointCount(active, i);
            if (active[i].A.EnableHitEvents || active[i].B.EnableHitEvents)
            {
                float best = HitEventThreshold;
                int index = -1;
                for (int j = i; j < end; j++)
                    if (active[j].Approach > best && active[j].NormalCompression > 0)
                    {
                        best = active[j].Approach;
                        index = j;
                    }
                if (index >= 0)
                {
                    ref readonly var c = ref active[index];
                    hits.Add(new(c.A.Id, c.B.Id, c.HitPoint, c.Normal, best));
                }
            }
            i = end;
        }
    }
}
