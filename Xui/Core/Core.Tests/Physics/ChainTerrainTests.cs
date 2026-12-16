using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ChainTerrainTests
{
    [Fact]
    public void CircleContactsMatchNativeAtFacesAndGhostVertices()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.ChainReference")!);
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var f = Array.ConvertAll(line.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));
            var terrain = new ChainSegment(new(2, f[0]), new(1, 0), new(-1, 0), new(-2, f[0]));
            var m = terrain.Collide(new(new(f[1] * .25f, f[2] * .125f), .33f));
            Assert.Equal((int)f[3], m.Count);
            Assert.InRange(Vector2.Distance(new(f[4], f[5]), m.Normal), 0, 1e-6f);
            Assert.InRange(Vector2.Distance(new(f[6], f[7]), m.First.Point), 0, 1e-6f);
            Assert.InRange(MathF.Abs(f[8] - m.First.Separation), 0, 1e-6f);
            rows++;
        }
        Assert.Equal(198, rows);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FastApproachHonorsTheSolidSide(bool front)
    {
        var world = new World { Gravity = default };
        world.AddCircleTerrain([new(4,0), new(2,0), new(0,0), new(-2,0), new(-4,0)]);
        var ball = world.AddCircle(new(.5f, front ? 2 : -2), .2f, 1);
        ball.Velocity = new(0, front ? -4 : 4);
        world.Step(1);
        Assert.Equal(front, ball.MotionFraction < 1);
        Assert.InRange(ball.Position.Y, front ? .19f : 1.99f, front ? .21f : 2.01f);
    }

    [Fact]
    public void WheelRollsAcrossInternalVerticesWithoutLosingSupport()
    {
        var world = new World();
        world.AddCircleTerrain([new(8,0), new(6,0), new(2,0), new(0,0), new(-2,0), new(-6,0), new(-8,0)]);
        var wheel = world.AddCircle(new(-4,.5f), .5f, 1);
        wheel.Velocity = new(4,0);
        wheel.AngularVelocity = -8;
        for (int i = 0; i < 480; i++)
        {
            world.Step(1f / 240);
            Assert.InRange(wheel.Position.Y, .495f, .505f);
        }
        Assert.InRange(wheel.Position.X, 3.99f, 4.01f);
    }
}
