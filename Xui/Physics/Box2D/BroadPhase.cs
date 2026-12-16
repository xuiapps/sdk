// Move-buffer pair discovery adapted from Box2D v3.2.0, src/broad_phase.c.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

/// <summary>World adapter for the dynamic tree. Candidate IDs use body registration order.</summary>
internal sealed class BroadPhase
{
    private struct Proxy
    {
        public int TreeId;
        public Aabb Tight, Fat;
        public bool Dynamic, Buffered;
    }

    private readonly DynamicTree tree = new();
    private readonly List<Proxy> proxies = [];
    private readonly List<int> proxyToBody = [];
    private readonly List<(int A, int B)> pairs = [];
    private readonly List<int> moved = [];
    private readonly List<(int A, int B)> potential = [];
    private readonly HashSet<(int A, int B)> known = [];
    internal int LastQueryCount { get; private set; }
    private int[] hits = [];

    // Extra margin amortizes reinsertion. The exact speculative bounds decide pair membership.
    private static Aabb Fatten(Aabb box) => new(box.Lower - new Vector2(.05f), box.Upper + new Vector2(.05f));
    // Expanding every upper bound once accepts a gap of exactly one speculative distance on either side.
    private static Aabb Speculative(Aabb box) => new(box.Lower, box.Upper + new Vector2(World.SpeculativeDistance));

    internal void Add(Aabb bounds, bool dynamic)
    {
        var tight = Speculative(bounds);
        var fat = Fatten(tight);
        int treeId = tree.CreateProxy(fat);
        while (proxyToBody.Count <= treeId) proxyToBody.Add(-1);
        proxyToBody[treeId] = proxies.Count;
        moved.Add(proxies.Count);
        proxies.Add(new Proxy { TreeId = treeId, Tight = tight, Fat = fat, Dynamic = dynamic, Buffered = true });
        if (hits.Length < proxies.Count) Array.Resize(ref hits, proxies.Capacity);
    }

    // Compact dense indices while preserving registration order and surviving fat pairs.
    internal void Remove(int id)
    {
        int leaf = proxies[id].TreeId;
        tree.DestroyProxy(leaf);
        proxyToBody[leaf] = -1;
        proxies.RemoveAt(id);
        for (int i = id; i < proxies.Count; i++) proxyToBody[proxies[i].TreeId] = i;

        moved.Clear();
        for (int i = 0; i < proxies.Count; i++)
            if (proxies[i].Buffered) moved.Add(i);

        known.Clear();
        int kept = 0;
        for (int i = 0; i < potential.Count; i++)
        {
            var (a, b) = potential[i];
            if (a == id || b == id) continue;
            var pair = (a > id ? a - 1 : a, b > id ? b - 1 : b);
            potential[kept++] = pair;
            known.Add(pair);
        }
        potential.RemoveRange(kept, potential.Count - kept);
        pairs.Clear();
    }

    internal void SetDynamic(int id, bool dynamic)
    {
        ref var proxy = ref CollectionsMarshal.AsSpan(proxies)[id];
        if (proxy.Dynamic == dynamic) return;
        proxy.Dynamic = dynamic;
        if (proxy.Buffered) return;
        proxy.Buffered = true;
        moved.Add(id);
    }

    internal void Update(int id, Aabb bounds)
    {
        ref var proxy = ref CollectionsMarshal.AsSpan(proxies)[id];
        var tight = Speculative(bounds);
        if (proxy.Tight == tight) return;
        var fat = proxy.Fat;
        if (tight.Lower.X < fat.Lower.X || tight.Lower.Y < fat.Lower.Y ||
            tight.Upper.X > fat.Upper.X || tight.Upper.Y > fat.Upper.Y)
        {
            fat = Fatten(tight);
            tree.MoveProxy(proxy.TreeId, fat);
            proxy.Fat = fat;
            if (!proxy.Buffered)
            {
                moved.Add(id);
                proxy.Buffered = true;
            }
        }
        proxy.Tight = tight;
    }

    internal ReadOnlySpan<int> QueryBodies(Aabb bounds) => BodyIndices(tree.Query(bounds, hits));
    internal ReadOnlySpan<int> QuerySweep(Aabb box, System.Numerics.Vector2 translation, float maxFraction) =>
        BodyIndices(tree.QuerySweep(box, translation, maxFraction, hits));

    private ReadOnlySpan<int> BodyIndices(int count)
    {
        var result = hits.AsSpan(0, count);
        for (int i = 0; i < count; i++) result[i] = proxyToBody[result[i]];
        result.Sort();
        return result;
    }

    internal ReadOnlySpan<(int A, int B)> FindPairs()
    {
        pairs.Clear();
        var all = CollectionsMarshal.AsSpan(proxies);
        LastQueryCount = moved.Count;
        foreach (int i in moved)
        {
            ref readonly var a = ref all[i];
            int count = tree.Query(a.Fat, hits);
            for (int h = 0; h < count; h++)
            {
                int j = proxyToBody[hits[h]];
                ref readonly var b = ref all[j];
                if (j == i || (!a.Dynamic && !b.Dynamic)) continue;
                var pair = (Math.Min(i, j), Math.Max(i, j));
                if (known.Add(pair)) potential.Add(pair);
            }
        }
        foreach (int i in moved) all[i].Buffered = false;
        moved.Clear();

        int kept = 0;
        for (int i = 0; i < potential.Count; i++)
        {
            var pair = potential[i];
            ref readonly var a = ref all[pair.A];
            ref readonly var b = ref all[pair.B];
            if (!a.Fat.Overlaps(b.Fat)) { known.Remove(pair); continue; }
            potential[kept++] = pair;
            if ((a.Dynamic || b.Dynamic) && a.Tight.Overlaps(b.Tight)) pairs.Add(pair);
        }
        potential.RemoveRange(kept, potential.Count - kept);
        // Solver graph assignment must be independent of tree traversal and rotations.
        var candidates = CollectionsMarshal.AsSpan(pairs);
        candidates.Sort();
        return candidates;
    }
}
