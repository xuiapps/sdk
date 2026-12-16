using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ConvexQueryTests
{
    [Fact]
    public void CenterLinePassesTheGateWhileTheStoneTouchesTheLip()
    {
        ReadOnlySpan<Vector2> panel = [new(5.6f,3.4f), new(6.4f,3.4f), new(6.4f,9.5f), new(5.6f,9.5f)];
        ReadOnlySpan<Vector2> start = [new(2,2.4f)];
        var gate = new ConvexProxy(panel);
        var point = new ConvexProxy(start);
        var stone = new ConvexProxy(start, .32f);
        Vector2 skim = new(16, 3.55f);
        Assert.False(ConvexQuery.Cast(gate, point, skim).Hit);
        var clipped = ConvexQuery.Cast(gate, stone, skim);
        Assert.True(clipped.Hit);
        Assert.InRange(clipped.Fraction, .21f, .26f);
        Assert.False(ConvexQuery.Cast(gate, stone, new(16, .4f)).Hit);
    }

    [Fact]
    public void DistanceAndCastMatchNativeRoundedShapes()
    {
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.ConvexReference")!;
        using var reader = new StreamReader(stream);
        Vector2[] box = [new(-1,-1),new(1,-1),new(1,1),new(-1,1)];
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            float F(int i) => float.Parse(fields[i], CultureInfo.InvariantCulture);
            int k = (int)F(0), x = (int)F(1), y = (int)F(2);
            Vector2 start = new(x * .78f, y * .49f);
            Vector2[] core = [start, start + new Vector2(.45f,.3f), start + new Vector2(-.24f,.65f)];
            var a = new ConvexProxy(box, .07f);
            var b = new ConvexProxy(core.AsSpan(0, k + 1), .22f);
            var d = ConvexQuery.Distance(a, b);
            var hit = ConvexQuery.Cast(a, b, new(3.2f,.19f), x % 2 != 0 ? 1 : .53f, y % 2 == 0);
            void Near(float value, int i) => Assert.True(Math.Abs(value - F(i)) <= .00005f,
                $"row {rows}, field {i}: expected {F(i)}, actual {value}");
            Near(d.Distance,3); Near(d.PointA.X,4); Near(d.PointA.Y,5); Near(d.PointB.X,6); Near(d.PointB.Y,7);
            Assert.Equal(F(8) == 1, hit.Hit);
            Near(hit.Fraction,9); Near(hit.Point.X,10); Near(hit.Point.Y,11); Near(hit.Normal.X,12); Near(hit.Normal.Y,13);
            rows++;
        }
        Assert.Equal(297, rows);
    }
}
