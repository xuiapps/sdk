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
        public bool Dynamic;
    }

    private readonly DynamicTree tree = new();
    private readonly List<Proxy> proxies = [];
    private readonly List<int> proxyToBody = [];
    private readonly List<(int A, int B)> pairs = [];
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
        proxies.Add(new Proxy { TreeId = treeId, Tight = tight, Fat = fat, Dynamic = dynamic });
        if (hits.Length < proxies.Count) Array.Resize(ref hits, proxies.Capacity);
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
        }
        proxy.Tight = tight;
    }

    internal ReadOnlySpan<(int A, int B)> FindPairs()
    {
        pairs.Clear();
        var all = CollectionsMarshal.AsSpan(proxies);
        for (int i = 0; i < all.Length; i++)
        {
            ref readonly var a = ref all[i];
            if (!a.Dynamic) continue;
            int count = tree.Query(a.Tight, hits);
            for (int h = 0; h < count; h++)
            {
                int j = proxyToBody[hits[h]];
                ref readonly var b = ref all[j];
                if (b.Dynamic && j <= i) continue;
                if (a.Tight.Overlaps(b.Tight)) pairs.Add((Math.Min(i, j), Math.Max(i, j)));
            }
        }
        // Solver graph assignment must be independent of tree traversal and rotations.
        var candidates = CollectionsMarshal.AsSpan(pairs);
        candidates.Sort();
        return candidates;
    }
}
