// Adapted from Box2D v3.2.0, src/dynamic_tree.c.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;

namespace Xui.Physics.Box2D;

public readonly record struct Aabb(Vector2 Lower, Vector2 Upper)
{
    internal float Perimeter => 2 * ((Upper.X - Lower.X) + (Upper.Y - Lower.Y));
    internal Vector2 Center => .5f * Lower + .5f * Upper;
    internal Aabb Union(Aabb other) => new(Vector2.Min(Lower, other.Lower), Vector2.Max(Upper, other.Upper));
    internal bool Overlaps(Aabb other) => Lower.X <= other.Upper.X && Upper.X >= other.Lower.X &&
        Lower.Y <= other.Upper.Y && Upper.Y >= other.Lower.Y;

    internal void Validate()
    {
        if (!float.IsFinite(Perimeter) || Lower.X > Upper.X || Lower.Y > Upper.Y)
            throw new ArgumentOutOfRangeException(nameof(Aabb));
    }
}

/// <summary>Single-threaded spatial index. Proxy IDs remain stable until destruction and may then be reused.</summary>
public sealed class DynamicTree
{
    private struct Node
    {
        public Aabb Box;
        public int Parent, Left, Right;
        public ulong Categories;
        public bool IsProxy;
    }

    private Node[] nodes = new Node[16];
    private int used, free = -1, root = -1;

    private int Rent()
    {
        if (free >= 0)
        {
            int id = free;
            free = nodes[id].Parent;
            return id;
        }
        if (used == nodes.Length) Array.Resize(ref nodes, checked(used * 2));
        return used++;
    }

    private void Release(int id)
    {
        nodes[id] = new Node { Parent = free };
        free = id;
    }

    private void CheckProxy(int id)
    {
        if ((uint)id >= (uint)used || !nodes[id].IsProxy) throw new ArgumentOutOfRangeException(nameof(id));
    }

    public int CreateProxy(Aabb box, ulong categories = ulong.MaxValue)
    {
        box.Validate();
        int id = Rent();
        nodes[id] = new Node { Box = box, Parent = -1, IsProxy = true, Categories = categories };
        Insert(id, rotate: true);
        return id;
    }

    public void DestroyProxy(int id)
    {
        CheckProxy(id);
        Remove(id);
        Release(id);
    }

    public void MoveProxy(int id, Aabb box)
    {
        CheckProxy(id);
        box.Validate();
        Remove(id);
        nodes[id].Box = box;
        Insert(id, rotate: false);
    }

    private void ReplaceChild(int parent, int oldChild, int child)
    {
        if (parent < 0) root = child;
        else if (nodes[parent].Left == oldChild) nodes[parent].Left = child;
        else nodes[parent].Right = child;
        nodes[child].Parent = parent;
    }

    private void Refit(int id)
    {
        ref var n = ref nodes[id];
        n.Box = nodes[n.Left].Box.Union(nodes[n.Right].Box);
        n.Categories = nodes[n.Left].Categories | nodes[n.Right].Categories;
    }

    private void Remove(int id)
    {
        int parent = nodes[id].Parent;
        if (parent < 0) { root = -1; return; }
        int sibling = nodes[parent].Left == id ? nodes[parent].Right : nodes[parent].Left;
        int grandparent = nodes[parent].Parent;
        ReplaceChild(grandparent, parent, sibling);
        Release(parent);
        nodes[id].Parent = -1;
        for (int i = grandparent; i >= 0; i = nodes[i].Parent) Refit(i);
    }

    private void Insert(int id, bool rotate)
    {
        if (root < 0) { root = id; return; }
        int sibling = FindSibling(nodes[id].Box);
        int branch = Rent();
        int parent = nodes[sibling].Parent;
        nodes[branch] = new Node { Left = sibling, Right = id };
        ReplaceChild(parent, sibling, branch);
        nodes[sibling].Parent = nodes[id].Parent = branch;
        for (int i = branch; i >= 0; i = nodes[i].Parent)
        {
            if (rotate) Rotate(i);
            Refit(i);
        }
    }

    // Exchange a child with a grandchild if the new interior box has smaller perimeter.
    private void Rotate(int id)
    {
        int left = nodes[id].Left, right = nodes[id].Right;
        int down = -1, up = -1;
        float best = 0;
        Consider(left, right);
        Consider(right, left);
        if (down < 0) return;
        int parent = nodes[up].Parent;
        ReplaceChild(id, down, up);
        ReplaceChild(parent, up, down);
        Refit(parent);

        void Consider(int child, int branch)
        {
            if (nodes[branch].IsProxy) return;
            int a = nodes[branch].Left, b = nodes[branch].Right;
            float delta = nodes[child].Box.Union(nodes[b].Box).Perimeter - nodes[branch].Box.Perimeter;
            if (delta < best) { best = delta; down = child; up = a; }
            delta = nodes[child].Box.Union(nodes[a].Box).Perimeter - nodes[branch].Box.Perimeter;
            if (delta < best) { best = delta; down = child; up = b; }
        }
    }

    // Lower bound on the increase in perimeter, including inflation of ancestors.
    private int FindSibling(Aabb box)
    {
        int index = root, best = root;
        float bestCost = nodes[root].Box.Union(box).Perimeter, inherited = 0;
        while (!nodes[index].IsProxy)
        {
            ref var n = ref nodes[index];
            float direct = n.Box.Union(box).Perimeter;
            if (inherited + direct < bestCost) { best = index; bestCost = inherited + direct; }
            inherited += direct - n.Box.Perimeter;
            float left = LowerCost(n.Left), right = LowerCost(n.Right);
            if (bestCost <= left && bestCost <= right) break;
            if (left == right)
            {
                left = Vector2.DistanceSquared(nodes[n.Left].Box.Center, box.Center);
                right = Vector2.DistanceSquared(nodes[n.Right].Box.Center, box.Center);
            }
            index = left < right ? n.Left : n.Right;
        }
        return best;

        float LowerCost(int child)
        {
            ref var n = ref nodes[child];
            float cost = inherited + n.Box.Union(box).Perimeter;
            if (!n.IsProxy) return cost + MathF.Min(box.Perimeter - n.Box.Perimeter, 0);
            if (cost < bestCost) { bestCost = cost; best = child; }
            return float.PositiveInfinity;
        }
    }

    /// <summary>Writes overlapping proxy IDs and returns the total match count, including matches beyond the span.</summary>
    public int Query(Aabb box, Span<int> results, ulong mask = ulong.MaxValue)
    {
        box.Validate();
        int count = 0, index = root;
        while (index >= 0)
        {
            ref var n = ref nodes[index];
            if ((n.Categories & mask) != 0 && n.Box.Overlaps(box))
            {
                if (!n.IsProxy) { index = n.Left; continue; }
                if (count < results.Length) results[count] = index;
                count++;
            }
            // Advance to the next subtree using parent links; no traversal stack.
            int parent = n.Parent;
            while (parent >= 0 && index == nodes[parent].Right)
            {
                index = parent;
                parent = nodes[index].Parent;
            }
            index = parent < 0 ? -1 : nodes[parent].Right;
        }
        return count;
    }
}
