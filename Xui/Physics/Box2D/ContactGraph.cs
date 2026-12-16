// Ported from Box2D v3.2.0, src/constraint_graph.c (b2AddContactToGraph).
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

public sealed partial class Body
{
    internal uint ContactColorMask;
}

public sealed partial class World
{
    private const int ColorCount = 24;
    private const int Overflow = ColorCount - 1;
    private const uint DynamicColors = (1u << (ColorCount - 4)) - 1;
    private const uint StaticColors = (1u << Overflow) - 2;
    private Dictionary<(Body, Body), int> oldColors = [], newColors = [];
    private List<Contact> sortedContacts = [];

    private void OrderContactsByColor()
    {
        foreach (var body in bodies) body.ContactColorMask = 0;
        ReserveExistingJoints();
        var source = CollectionsMarshal.AsSpan(contacts);
        newColors.Clear();
        // Keep surviving manifolds in their colors before assigning new pairs.
        // Disappearing pairs implicitly release their bits when masks are rebuilt.
        foreach (ref readonly var point in source)
            if (point.A.FilterChanged || point.B.FilterChanged) oldColors.Remove((point.ShapeA, point.ShapeB));
            else if (oldColors.TryGetValue((point.ShapeA, point.ShapeB), out int color))
                ReserveColor(point.A, point.B, color);

        AssignJointColors();
        Span<int> offsets = stackalloc int[ColorCount];
        offsets.Clear();
        foreach (ref readonly var point in source)
        {
            var pair = (point.ShapeA, point.ShapeB);
            if (!newColors.TryGetValue(pair, out int color))
            {
                if (!oldColors.TryGetValue(pair, out color))
                {
                    color = AssignColor(point.A, point.B);
                    ReserveColor(point.A, point.B, color);
                }
                newColors.Add(pair, color);
            }
            offsets[color]++;
        }

        // The native scalar overflow stage runs before the regular graph colors.
        int next = offsets[Overflow];
        offsets[Overflow] = 0;
        for (int color = 0; color < Overflow; color++)
        {
            int count = offsets[color];
            offsets[color] = next;
            next += count;
        }
        CollectionsMarshal.SetCount(sortedContacts, source.Length);
        var destination = CollectionsMarshal.AsSpan(sortedContacts);
        foreach (ref readonly var point in source)
        {
            int color = newColors[(point.ShapeA, point.ShapeB)];
            ref var stored = ref destination[offsets[color]++];
            stored = point;
            stored.Color = color;
        }
        (contacts, sortedContacts) = (sortedContacts, contacts);
        (oldColors, newColors) = (newColors, oldColors);
    }

    private static int AssignColor(Body a, Body b)
    {
        uint available = ~(a.ContactColorMask | b.ContactColorMask);
        if (a.InvMass != 0 && b.InvMass != 0)
        {
            available &= DynamicColors;
            return available == 0 ? Overflow : BitOperations.TrailingZeroCount(available);
        }
        available &= StaticColors;
        return available == 0 ? Overflow : BitOperations.Log2(available);
    }

    private static void ReserveColor(Body a, Body b, int color)
    {
        if (color == Overflow) return;
        uint bit = 1u << color;
        if (a.InvMass != 0) a.ContactColorMask |= bit;
        if (b.InvMass != 0) b.ContactColorMask |= bit;
    }
}
