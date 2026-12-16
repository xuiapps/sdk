// Ported from Box2D v3.2.0, src/shape.h (b2ShouldShapesCollide).
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
namespace Xui.Physics.Box2D;

public readonly record struct CollisionFilter(ulong CategoryBits, ulong MaskBits, int GroupIndex = 0)
{
    public static CollisionFilter Default => new(1, ulong.MaxValue);

    public bool Allows(CollisionFilter other)
    {
        if (GroupIndex != 0 && GroupIndex == other.GroupIndex) return GroupIndex > 0;
        return (MaskBits & other.CategoryBits) != 0 && (other.MaskBits & CategoryBits) != 0;
    }
}

public sealed partial class Body
{
    /// <summary>Filter of this body's single shape. Changes are observed on the next step.</summary>
    public CollisionFilter Filter
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            FilterChanged = true;
        }
    } = CollisionFilter.Default;

    internal bool FilterChanged { get; set; }
}
