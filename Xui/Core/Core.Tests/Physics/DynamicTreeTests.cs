using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class DynamicTreeTests
{
    [Fact]
    public void ReplaysNativeProxyOperationsAgainstLinearScan()
    {
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.TreeReference")!;
        using var reader = new StreamReader(stream);
        var tree = new DynamicTree();
        var byLabel = new Dictionary<int, (int Proxy, Aabb Box, ulong Category)>();
        Span<int> results = stackalloc int[48];
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split(' ');
            int Int(int i) => int.Parse(f[i], CultureInfo.InvariantCulture);
            ulong Bits(int i) => ulong.Parse(f[i], CultureInfo.InvariantCulture);
            Aabb Box(int i)
            {
                Vector2 lower = new(Int(i), Int(i + 1));
                return new(lower, lower + new Vector2(Int(i + 2), Int(i + 3)));
            }

            int label = Int(1);
            switch (f[0])
            {
                case "c":
                    byLabel.Add(label, (tree.CreateProxy(Box(2), Bits(6)), Box(2), Bits(6)));
                    break;
                case "m":
                    var old = byLabel[label];
                    tree.MoveProxy(old.Proxy, Box(2));
                    byLabel[label] = (old.Proxy, Box(2), old.Category);
                    break;
                case "d":
                    tree.DestroyProxy(byLabel[label].Proxy);
                    byLabel.Remove(label);
                    break;
                case "q":
                    Aabb query = Box(1);
                    ulong mask = Bits(5), native = Bits(6), scan = 0;
                    int count = tree.Query(query, results, mask);
                    Assert.Equal(BitOperations.PopCount(native), count);
                    Assert.Equal(count, tree.Query(query, Span<int>.Empty, mask));
                    foreach (var (key, entry) in byLabel)
                    {
                        bool overlaps = entry.Box.Lower.X <= query.Upper.X && entry.Box.Upper.X >= query.Lower.X &&
                            entry.Box.Lower.Y <= query.Upper.Y && entry.Box.Upper.Y >= query.Lower.Y;
                        if (overlaps && (mask & entry.Category) != 0) scan |= 1UL << key;
                        Assert.Equal((native & (1UL << key)) != 0, results[..count].Contains(entry.Proxy));
                    }
                    Assert.Equal(native, scan);
                    if (byLabel.Count == 48 && query.Lower == new Vector2(8, 2) && query.Upper.X == 14)
                        CaptureQuery(byLabel.Values.Select(e => (e.Proxy, e.Box)), query, results[..count].ToArray());
                    break;
                default: throw new FormatException(line);
            }
        }
    }

    private static void CaptureQuery(IEnumerable<(int Proxy, Aabb Box)> leaves, Aabb query, int[] hits)
    {
        XNamespace svg = "http://www.w3.org/2000/svg";
        var frame = new XElement(svg + "svg", new XAttribute("viewBox", "-1 -1 26 10"),
            new XAttribute("width", 650), new XAttribute("height", 250));
        XElement Rect(Aabb box, string fill, string stroke) => new(svg + "rect",
            new XAttribute("x", box.Lower.X), new XAttribute("y", box.Lower.Y),
            new XAttribute("width", box.Upper.X - box.Lower.X), new XAttribute("height", box.Upper.Y - box.Lower.Y),
            new XAttribute("fill", fill), new XAttribute("stroke", stroke), new XAttribute("stroke-width", ".1"));
        foreach (var leaf in leaves)
            frame.Add(Rect(leaf.Box, hits.Contains(leaf.Proxy) ? "#408876" : "#e5e0d4", "white"));
        frame.Add(Rect(query, "none", "#b6542d"));
        frame.Save(Path.Combine(AppContext.BaseDirectory, "Box2D.QuarryQuery.svg"));
    }

    [Fact]
    public void InvalidMovePreservesTheExistingProxy()
    {
        var tree = new DynamicTree();
        Aabb box = new(Vector2.Zero, Vector2.One);
        int proxy = tree.CreateProxy(box);
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.MoveProxy(proxy, new(Vector2.One, Vector2.Zero)));
        Assert.Equal(1, tree.Query(box, Span<int>.Empty));
        tree.DestroyProxy(proxy);
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.DestroyProxy(proxy));
    }

    [Fact]
    public void MoveAndQueryReuseStorageAfterWarmup()
    {
        var tree = new DynamicTree();
        for (int i = 0; i < 128; i++) tree.CreateProxy(new(new(i, 0), new(i + 1, 1)));
        Aabb box = new(Vector2.Zero, Vector2.One);
        int moving = tree.CreateProxy(box);
        Span<int> result = stackalloc int[4];
        tree.MoveProxy(moving, box);
        tree.Query(box, result);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            int x = i % 128;
            Aabb position = new(new(x, 0), new(x + 1, 1));
            tree.MoveProxy(moving, position);
            tree.Query(position, result);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
