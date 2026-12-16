using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class SensorSweepTests
{
    [Fact]
    public void CrossingTransitionsAgreeWithTheOccupiedEndpoint()
    {
        var world = new World { Gravity = default };
        var sensor = world.AddBox(default, new(2), 0, true);
        var visitor = world.AddCircle(new(-2, 0), .25f, 1);
        sensor.EnableSensorSweeps = sensor.EnableSensorEvents = visitor.EnableSensorEvents = true;
        visitor.Velocity = new(2, 0);
        world.Step(1);
        var entry = Assert.Single(world.SensorCrossings.ToArray());
        Assert.True(entry.Entering);
        Assert.Equal(.375f, entry.Fraction, 5);
        Assert.Equal(1, world.SensorOverlaps.Length);
        world.Step(1);
        var exit = Assert.Single(world.SensorCrossings.ToArray());
        Assert.False(exit.Entering);
        Assert.Equal(.625f, exit.Fraction, 5);
        Assert.Equal(0, world.SensorOverlaps.Length);
        world.EnableContinuous = false;
        visitor.Velocity = new(-4, 0);
        world.Step(1);
        Assert.Equal(0, world.SensorCrossings.Length);
    }

    [Fact]
    public void CapsuleCrossingTriangleMatchesSampledNativeGeometry()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.SensorSweepReference")!);
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var fields = Array.ConvertAll(line.Split(' '), int.Parse);
            var world = new World { Gravity = default };
            var triangle = world.AddPolygon(default, [new(-1,-1), new(1,-1), new(0,2)], 0, true);
            int direction = fields[0];
            float x = -4 * direction, y = fields[1] * .8f;
            var capsule = world.AddCapsule(new(x - .5f, y), new(x + .5f, y), .2f, 1);
            triangle.EnableSensorSweeps = triangle.EnableSensorEvents = capsule.EnableSensorEvents = true;
            capsule.Angle = .6f;
            capsule.Velocity = new(8 * direction, 0);
            world.Step(1);
            var events = world.SensorCrossings;
            Assert.Equal(fields[2] < 0 ? 0 : 2, events.Length);
            for (int i = 0; i < events.Length; i++)
            {
                Assert.Equal(i == 0, events[i].Entering);
                Assert.InRange(MathF.Abs(events[i].Fraction - fields[i + 2] / 16384f), 0, .00007f);
            }
            rows++;
        }
        Assert.Equal(12, rows);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(240)]
    public void MovingVisitorCrossesTwoSensorsInTravelOrder(int rate)
    {
        var world = new World { Gravity = default };
        var far = world.AddBox(new(2, 0), new(.2f, 2), 0, true);
        var near = world.AddBox(new(-2, 0), new(.2f, 2), 0, true);
        var ball = world.AddCircle(new(-5, 0), .4f, 1);
        far.EnableSensorEvents = near.EnableSensorEvents = ball.EnableSensorEvents = true;
        far.EnableSensorSweeps = near.EnableSensorSweeps = true;
        ball.Velocity = new(10 * rate, 0);
        world.Step(1f / rate);
        var events = world.SensorCrossings;
        Assert.Equal(4, events.Length);
        ReadOnlySpan<float> expected = [.25f, .35f, .65f, .75f];
        for (int i = 0; i < events.Length; i++)
        {
            Assert.Same(i < 2 ? near : far, events[i].Sensor);
            Assert.Same(ball, events[i].Visitor);
            Assert.Equal(i % 2 == 0, events[i].Entering);
            Assert.Equal(expected[i], events[i].Fraction, 5);
        }
        Assert.Equal(0, world.SensorOverlaps.Length);
        Assert.Equal(1, ball.MotionFraction);
        world.Step(1f / rate);
        Assert.Equal(0, world.SensorCrossings.Length);
    }

    [Theory]
    [InlineData(false, false, false, 2)]
    [InlineData(true, false, false, 0)]
    [InlineData(false, true, false, 0)]
    [InlineData(false, false, true, 0)]
    public void MovingTriggerRespectsFiltersOptionsAndMisses(bool filtered, bool disabled, bool miss, int count)
    {
        var world = new World { Gravity = default };
        var sensor = world.AddCapsule(new(-3, -.5f), new(-3, .5f), .2f, 1, true);
        var box = world.AddBox(new(0, miss ? 2 : 0), new(.5f), 0);
        sensor.EnableSensorSweeps = !disabled;
        sensor.EnableSensorEvents = box.EnableSensorEvents = true;
        if (filtered) box.Filter = new(2, 0);
        sensor.Velocity = new(6, 0);
        world.Step(1);
        Assert.Equal(count, world.SensorCrossings.Length);
    }

    [Fact]
    public void MovingSensorOvertakesAVisitorAfterItsWallImpact()
    {
        var world = new World { Gravity = default };
        var sensor = world.AddBox(new(-1, 0), new(.2f, 1), 1, true);
        var visitor = world.AddCircle(new(1, 0), .25f, 1);
        world.AddBox(new(4, 0), new(.5f, 2), 0);
        sensor.EnableSensorSweeps = sensor.EnableSensorEvents = visitor.EnableSensorEvents = true;
        sensor.Velocity = visitor.Velocity = new(8, 0);
        world.Step(1);
        var events = world.SensorCrossings;
        Assert.Equal(2, events.Length);
        Assert.True(events[0].Fraction > visitor.MotionFraction);
        Assert.InRange(MathF.Abs(events[0].Fraction - (visitor.Position.X + 1 - .35f) / 8), 0, .000001f);
        Assert.InRange(MathF.Abs(events[1].Fraction - (visitor.Position.X + 1 + .35f) / 8), 0, .000001f);
    }

    [Fact]
    public void WallClipsThePathBeforeTheSecondTrigger()
    {
        var world = new World { Gravity = default };
        var before = world.AddBox(new(1, 0), new(.1f, 1), 0, true);
        var beyond = world.AddBox(new(4, 0), new(.1f, 1), 0, true);
        world.AddBox(new(3, 0), new(.5f, 2), 0);
        var ball = world.AddCircle(default, .1f, 1);
        before.EnableSensorSweeps = beyond.EnableSensorSweeps = true;
        before.EnableSensorEvents = beyond.EnableSensorEvents = ball.EnableSensorEvents = true;
        ball.Velocity = new(10, 0);
        world.Step(1);
        Assert.True(ball.MotionFraction < .3f);
        Assert.Equal(2, world.SensorCrossings.Length);
        Assert.Equal(.085f, world.SensorCrossings[0].Fraction, 5);
        Assert.Equal(.115f, world.SensorCrossings[1].Fraction, 5);
        Assert.Same(before, world.SensorCrossings[1].Sensor);
    }
}
