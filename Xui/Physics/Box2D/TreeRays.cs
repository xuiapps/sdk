// Adapted from Box2D v3.2.0, src/dynamic_tree.c (ray traversal and midpoint rebuild).
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

/// <summary>Returns a shape hit inside a candidate proxy. The ray is clipped to the best hit so far.</summary>
public delegate CastResult ProxyRayCast(int proxyId, Ray ray);

public sealed partial class DynamicTree
{
    private int[] leaves = [], rebuildStack = [];

    private int Next(int index)
    {
        int parent = nodes[index].Parent;
        while (parent >= 0 && index == nodes[parent].Right)
        {
            index = parent;
            parent = nodes[index].Parent;
        }
        return parent < 0 ? -1 : nodes[parent].Right;
    }

    /// <summary>Finds the first shape hit, or the first box entry when no shape callback is supplied.
    /// Equal fractions select the lower proxy ID. An inside start has zero fraction and normal.</summary>
    public CastResult CastRay(Ray ray, out int proxyId, out int nodeVisits,
        ulong mask = ulong.MaxValue, ProxyRayCast? castShape = null)
    {
        if (!float.IsFinite(ray.Origin.X) || !float.IsFinite(ray.Origin.Y) ||
            !float.IsFinite(ray.Translation.X) || !float.IsFinite(ray.Translation.Y) ||
            !float.IsFinite(ray.MaxFraction) || ray.MaxFraction < 0)
            throw new ArgumentOutOfRangeException(nameof(ray));
        proxyId = -1;
        nodeVisits = 0;
        CastResult best = default;
        var boundsRay = ray;
        float inputLimit = ray.MaxFraction;
        int index = root;
        while (index >= 0)
        {
            nodeVisits++;
            int i = index;
            ref var node = ref nodes[i];
            var hit = (node.Categories & mask) == 0 ? default : Entry(node.Box, boundsRay);
            if (hit.Hit && !node.IsProxy) { index = node.Left; continue; }
            index = Next(i);
            if (!hit.Hit) continue;
            if (castShape != null) hit = castShape(i, ray);
            if (!hit.Hit || !(hit.Fraction >= 0 && hit.Fraction <= ray.MaxFraction)) continue;
            if (best.Hit && hit.Fraction == best.Fraction && i >= proxyId) continue;
            best = hit;
            proxyId = i;
            ray = ray with { MaxFraction = hit.Fraction };
            // Box entry uses double arithmetic. Keep ties whose true entry rounds down
            // to the current float fraction, while respecting the original segment.
            boundsRay = ray with { MaxFraction = Math.Min(inputLimit, MathF.BitIncrement(hit.Fraction)) };
        }
        return best;
    }

    /// <summary>Collect proxies intersected by a translating box. Returns the total, including hits beyond the buffer.</summary>
    public int QuerySweep(Aabb box, Vector2 translation, float maxFraction, Span<int> destination,
        ulong mask = ulong.MaxValue)
    {
        box.Validate();
        if (!float.IsFinite(translation.LengthSquared()) || !(maxFraction >= 0 && float.IsFinite(maxFraction)))
            throw new ArgumentOutOfRangeException(nameof(translation));
        var ray = new Ray(box.Center, translation, maxFraction);
        var half = .5f * (box.Upper - box.Lower);
        int count = 0;
        for (int i = root; i >= 0;)
        {
            ref var node = ref nodes[i];
            bool intersects = (node.Categories & mask) != 0 &&
                Entry(new(node.Box.Lower - half, node.Box.Upper + half), ray).Hit;
            if (intersects && !node.IsProxy) { i = node.Left; continue; }
            if (intersects)
            {
                if (count < destination.Length) destination[count] = i;
                count++;
            }
            i = Next(i);
        }
        return count;
    }

    private static CastResult Entry(Aabb box, Ray ray)
    {
        double enter = 0, exit = ray.MaxFraction;
        Vector2 normal = default;
        if (!Clip(ray.Origin.X, ray.Translation.X, box.Lower.X, box.Upper.X, Vector2.UnitX) ||
            !Clip(ray.Origin.Y, ray.Translation.Y, box.Lower.Y, box.Upper.Y, Vector2.UnitY)) return default;
        float fraction = (float)enter;
        return new(true, normal, ray.Origin + fraction * ray.Translation, fraction);

        bool Clip(float origin, float delta, float low, float high, Vector2 axis)
        {
            if (delta == 0) return origin >= low && origin <= high;
            double near = ((delta > 0 ? low : high) - (double)origin) / delta;
            double far = ((delta > 0 ? high : low) - (double)origin) / delta;
            if (near > enter) { enter = near; normal = delta > 0 ? -axis : axis; }
            exit = Math.Min(exit, far);
            return enter <= exit;
        }
    }

    /// <summary>Repartitions all live proxies by spatial midpoint. Leaf IDs and masks are preserved.</summary>
    public int Rebuild() => Rebuild(full: true);

    /// <summary>A partial rebuild retains untouched subtrees as units. Returns units used by the partitioner.</summary>
    public int Rebuild(bool full)
    {
        if (root < 0) return 0;
        if (nodes[root].IsProxy || (!full && !nodes[root].Dirty)) return 1;
        if (leaves.Length < used)
        {
            Array.Resize(ref leaves, nodes.Length);
            Array.Resize(ref rebuildStack, nodes.Length);
        }
        int count = 0, pending = 0;
        rebuildStack[pending++] = root;
        while (pending != 0)
        {
            int id = rebuildStack[--pending];
            ref var node = ref nodes[id];
            if (node.IsProxy || (!full && !node.Dirty))
            {
                leaves[count++] = id;
                continue;
            }
            rebuildStack[pending++] = node.Right;
            rebuildStack[pending++] = node.Left;
            Release(id);
        }
        root = Build(0, count, 0);
        nodes[root].Parent = -1;
        return count;
    }

    private int Build(int start, int count, int depth)
    {
        if (count == 1) return leaves[start];
        int split = count / 2;
        if (count > 2 && depth < 48)
        {
            var low = nodes[leaves[start]].Box.Center;
            var high = low;
            for (int i = start + 1; i < start + count; i++)
            {
                var center = nodes[leaves[i]].Box.Center;
                low = Vector2.Min(low, center);
                high = Vector2.Max(high, center);
            }
            bool useX = high.X - low.X > high.Y - low.Y;
            float mid = useX ? .5f * low.X + .5f * high.X : .5f * low.Y + .5f * high.Y;
            int left = start, right = start + count;
            while (left < right)
            {
                var center = nodes[leaves[left]].Box.Center;
                if ((useX ? center.X : center.Y) < mid) left++;
                else { right--; (leaves[right], leaves[left]) = (leaves[left], leaves[right]); }
            }
            if (left > start && left < start + count) split = left - start;
        }
        int a = Build(start, split, depth + 1);
        int b = Build(start + split, count - split, depth + 1);
        int branch = Rent();
        nodes[branch] = new Node { Left = a, Right = b };
        nodes[a].Parent = nodes[b].Parent = branch;
        Refit(branch);
        nodes[branch].Dirty = false;
        return branch;
    }
}
