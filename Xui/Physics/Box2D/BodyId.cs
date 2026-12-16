// World-scoped generation checks adapted from Box2D v3.2.0 include/box2d/id.h and src/body.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

/// <summary>A world-scoped identity. Its slot can be reused after destruction.</summary>
public readonly record struct BodyId(long WorldId, int Slot, uint Generation);

public sealed partial class Body
{
    public BodyId Id { get; internal set; }
}

public sealed partial class World
{
    private struct BodySlot
    {
        internal Body? Body;
        internal uint Generation;
        internal int NextFree;
    }

    private static long nextWorldId;
    private readonly long worldId = Interlocked.Increment(ref nextWorldId);
    private readonly List<BodySlot> bodySlots = [];
    private int freeBodySlot = -1;

    private void AssignId(Body body)
    {
        int index = freeBodySlot;
        if (index < 0)
        {
            index = bodySlots.Count;
            bodySlots.Add(new BodySlot { Generation = 1, NextFree = -1 });
        }
        ref var slot = ref CollectionsMarshal.AsSpan(bodySlots)[index];
        freeBodySlot = slot.NextFree;
        slot.Body = body;
        body.Id = new(worldId, index, slot.Generation);
    }

    private void RetireId(BodyId id)
    {
        ref var slot = ref CollectionsMarshal.AsSpan(bodySlots)[id.Slot];
        slot.Body = null;
        if (slot.Generation == uint.MaxValue) return;
        slot.Generation++;
        slot.NextFree = freeBodySlot;
        freeBodySlot = id.Slot;
    }

    public bool TryGetBody(BodyId id, [NotNullWhen(true)] out Body? body)
    {
        if (id.WorldId == worldId && (uint)id.Slot < (uint)bodySlots.Count)
        {
            ref var slot = ref CollectionsMarshal.AsSpan(bodySlots)[id.Slot];
            if (id.Generation == slot.Generation && slot.Body is not null)
            {
                body = slot.Body;
                return true;
            }
        }
        body = null;
        return false;
    }

    public bool RemoveBody(BodyId id) => TryGetBody(id, out var body) && RemoveBody(body);
}
