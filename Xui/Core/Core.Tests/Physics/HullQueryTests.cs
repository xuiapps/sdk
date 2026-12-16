using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class HullQueryTests
{
    private StreamReader Read(string name) => new(GetType().Assembly.GetManifestResourceStream("Box2D." + name)!);
    private static float[] Fields(string line) =>
        Array.ConvertAll(line.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));

    [Fact]
    public void HullsMatchNativeVertexOrderIncludingDegenerateInputs()
    {
        using var r = Read("HullReference");
        Span<Vector2> points = stackalloc Vector2[8];
        Span<Vector2> hull = stackalloc Vector2[8];
        int rows = 0;
        while (r.ReadLine() is { } line)
        {
            var f = Fields(line);
            int n = (int)f[0], k = 1;
            for (int i = 0; i < n; i++) points[i] = new(f[k++], f[k++]);
            int count = ConvexHull.Compute(points[..n], hull);
            Assert.Equal((int)f[k++], count);
            Assert.Equal(f[k++] == 1, ConvexHull.IsValid(hull[..count]));
            for (int i = 0; i < count; i++) Assert.Equal(new(f[k++], f[k++]), hull[i]);
            rows++;
        }
        Assert.Equal(128, rows);
    }

    [Fact]
    public void WorldRaysMatchNativeShapeIntersections()
    {
        using var r = Read("ShapeRayReference");
        var worlds = new[] { new World(), new World(), new World() };
        worlds[0].AddBox(default, new(2, 1), 0);
        worlds[1].AddCapsule(new(-.8f, -.2f), new(.8f, .2f), .35f, 0);
        worlds[2].AddCircleTerrain([new(2,0), new(1,0), new(-1,0), new(-2,0)]);
        int rows = 0;
        while (r.ReadLine() is { } line)
        {
            var f = Fields(line);
            var hit = worlds[(int)f[0]].CastRay(new(new(f[1]*.5f, f[2]*.5f), new(2.5f,-1.25f)), out _);
            Assert.Equal(f[3] == 1, hit.Hit);
            Assert.InRange(MathF.Abs(hit.Fraction - f[4]), 0, .000001f);
            Assert.InRange(Vector2.Distance(hit.Point, new(f[5], f[6])), 0, .000001f);
            Assert.InRange(Vector2.Distance(hit.Normal, new(f[7], f[8])), 0, .000001f);
            rows++;
        }
        Assert.Equal(189, rows);
    }

    [Fact]
    public void ShapeCastUsesWholeProxyForChainSideAndAcceptsOnlyMatchingCategories()
    {
        var world = new World();
        var edge = world.AddCircleTerrain([new(2,0), new(1,0), new(-1,0), new(-2,0)])[0];
        edge.Filter = new(8, ulong.MaxValue);
        ReadOnlySpan<Vector2> points = [new(0, -.01f), new(.1f, 1), new(-.1f, 1)];
        var shape = new ConvexProxy(points);
        Assert.True(world.CastShape(shape, new(0, -2), out var id, filter: new QueryFilter(1, 8)).Hit);
        Assert.Equal(edge.Id, id);
        Assert.False(world.CastShape(shape, new(0, -2), out _, filter: new QueryFilter(1, 4)).Hit);
    }

    [Fact]
    public void QueriesObserveTeleportsFiltersRemovalAndTruncatedDestinations()
    {
        var world = new World();
        var box = world.AddBox(new(6,0), new(1), 0);
        var sensor = world.AddCircle(default, .5f, 0, true);
        sensor.Filter = new(2, ulong.MaxValue);
        ReadOnlySpan<Vector2> origin = [Vector2.Zero];
        var shape = new ConvexProxy(origin,.1f);
        Span<BodyId> first = stackalloc BodyId[1];
        box.Position = default;
        Assert.Equal(2, world.Overlap(shape, first));
        Assert.Equal(box.Id, first[0]);
        Assert.Equal(1, world.Overlap(shape, first, includeSensors: false));
        Assert.Equal(1, world.Overlap(shape, first, new QueryFilter(1,2)));
        Assert.Equal(sensor.Id, first[0]);
        world.RemoveBody(sensor);
        Assert.Equal(0, world.Overlap(shape, first, new QueryFilter(1,2)));
    }
}
