using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class TreeRayTests
{
    [Fact]
    public void MaskedCastsMatchNativeBeforeAndAfterRebuilding()
    {
        DynamicTree tree = new();
        Dictionary<int,int> labels = [];
        for (int i = 0; i < 128; i++)
        {
            int label = i * 53 % 128;
            Vector2 point = new(2 * (label % 16), 2 * (label / 16));
            labels[tree.CreateProxy(new(point - new Vector2(.5f), point + new Vector2(.5f)), 1UL << (label % 3))] = label;
        }
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.TreeRayReference")!;
        using var reader = new StreamReader(stream);
        int[] visits = new int[2];
        for (int pass = 0; pass <= 1; pass++)
        {
            if (pass == 1) Assert.Equal(128, tree.Rebuild());
            for (int i = 0; i < 128; i++)
            {
                var fields = reader.ReadLine()!.Split(' ');
                float F(int j) => float.Parse(fields[j], CultureInfo.InvariantCulture);
                var ray = new Ray(new(F(1), F(2)), new(F(3), F(4)), F(6));
                var hit = tree.CastRay(ray, out int id, out int count, (ulong)F(5));
                Assert.Equal((int)F(7), hit.Hit ? labels[id] : -1);
                Assert.InRange(Math.Abs(hit.Fraction - F(8)), 0, 1e-6f);
                visits[pass] += count;
            }
        }
        Assert.Null(reader.ReadLine());
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "BankShot.NodeVisits.txt"), $"{visits[0]} -> {visits[1]}");
    }

    [Fact]
    public void FractionTiesAreStableAcrossRebuilds()
    {
        DynamicTree tree = new();
        var box = new Aabb(Vector2.Zero, Vector2.One);
        int first = tree.CreateProxy(box);
        for (int i = 0; i < 10; i++) tree.CreateProxy(box);
        for (int pass = 0; pass < 2; pass++)
        {
            tree.CastRay(new(new(-1, .5f), new(25, 0)), out int nearest, out _);
            Assert.Equal(first, nearest);
            tree.Rebuild();
        }
    }

    [Fact]
    public void RebuildPreservesReusedLeavesAndHandlesInsideParallelAndClippedRays()
    {
        DynamicTree tree = new();
        Assert.Equal(0, tree.Rebuild());
        var bounds = new Aabb(Vector2.Zero, Vector2.One);
        int old = tree.CreateProxy(bounds);
        tree.DestroyProxy(old);
        int near = tree.CreateProxy(bounds);
        int far = tree.CreateProxy(new(new(2, 0), new(3, 1)));
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(2, tree.Rebuild());
            var ray = new Ray(new(-1, .5f), new(4, 0));
            var hit = tree.CastRay(ray, out int id, out _);
            Assert.Equal(near, id);
            Assert.Equal(-Vector2.UnitX, hit.Normal);
            Assert.Equal(.25f, hit.Fraction);
            Assert.False(tree.CastRay(ray with { MaxFraction = .2f }, out _, out _).Hit);
            Assert.False(tree.CastRay(ray with { Origin = new(-1, 2) }, out _, out _).Hit);
            var inside = tree.CastRay(new(new(.5f), default), out _, out _);
            Assert.True(inside.Hit);
            Assert.Equal(0f, inside.Fraction);
            var refined = tree.CastRay(ray, out id, out _, castShape: (leaf, clipped) =>
                leaf == far ? new Circle(new(2.5f,.5f), .25f).CastRay(clipped) : default);
            Assert.Equal(far, id);
            Assert.Equal(.8125f, refined.Fraction);
        }
        tree.DestroyProxy(near);
        tree.MoveProxy(far, bounds);
        Assert.Equal(1, tree.Rebuild());
        Assert.True(tree.CastRay(new(default, Vector2.One), out int surviving, out _).Hit);
        Assert.Equal(far, surviving);
    }
}
