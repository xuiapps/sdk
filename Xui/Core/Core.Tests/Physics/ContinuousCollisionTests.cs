using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ContinuousCollisionTests
{
    [Fact]
    public void ThinWallImpactPositionsMatchNativeAtFourStepRates()
    {
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.ContinuousReference")!;
        using var reader = new StreamReader(stream);
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            int rate = int.Parse(fields[0]), kind = int.Parse(fields[1]), path = int.Parse(fields[2]);
            bool enabled = fields[3] == "1";
            float expected = float.Parse(fields[4], CultureInfo.InvariantCulture);
            var world = new World { Gravity = default, EnableContinuous = enabled };
            var wall = world.AddBox(new(2, 0), new(.05f, 2), 0);
            Vector2 start = new(0, path switch { 0 => 0, 1 => 1.07f, _ => 1.3f });
            var body = kind == 0 ? world.AddCircle(start, .1f, 1) : world.AddBox(start, new(.28f, .2f), 1);
            body.Velocity = new(600, 0);
            world.Step(1f / rate);
            Assert.True(MathF.Abs(expected - body.Position.X) < .0015f, $"{line}: managed {body.Position.X}");
            Assert.Equal(enabled && path < 2, body.MotionFraction < 1);
            if (enabled && path == 0)
            {
                world.Step(1f / rate);
                Assert.True(world.Touching(wall, body));
                Assert.True(body.Position.X < 2);
            }
            rows++;
        }
        Assert.Equal(48, rows);
    }

    [Fact]
    public void TouchingStartCanLeaveTheWall()
    {
        var world = new World { Gravity = default };
        world.AddBox(new(2, 0), new(.05f, 2), 0);
        var stone = world.AddCircle(new(1.878f, 0), .1f, 1);
        stone.Velocity = new(-600, 0);
        world.Step(.01f);
        Assert.Equal(1, stone.MotionFraction);
        Assert.True(stone.Position.X < 0);
    }

    [Fact]
    public void NextStepDeliversRestitutionAfterAContinuousStop()
    {
        var world = new World { Gravity = default };
        world.AddBox(new(2, 0), new(.05f, 2), 0);
        var stone = world.AddCircle(default, .1f, 1);
        stone.Restitution = .8f;
        stone.Velocity = new(600, 0);
        world.Step(.01f);
        Assert.InRange(stone.MotionFraction, .31f, .32f);
        world.Step(.01f);
        Assert.True(stone.Velocity.X < -400);
        world.Step(.01f);
        Assert.True(stone.Position.X < 0);
    }

    [Fact]
    public void EarliestSolidWinsAcrossFilteredAndSensorCandidates()
    {
        var world = new World { Gravity = default };
        world.AddCircle(new(4, 0), .3f, 0);
        world.AddCircle(new(1, 0), .3f, 0, true);
        world.AddBox(new(1.5f, 0), new(.1f, 2), 0).Filter = new(2, 0);
        var nearer = world.AddCapsule(new(2, -1), new(2, 1), .1f, 0);
        var stone = world.AddCircle(default, .1f, 1);
        stone.AngularVelocity = 10;
        stone.Velocity = new(100, 0);
        world.Step(.1f);
        Assert.InRange(stone.Position.X, 1.80f, 1.81f);
        Assert.InRange(stone.Angle, .180f, .181f);
        world.Step(.01f);
        Assert.True(world.Touching(nearer, stone));
    }
}
