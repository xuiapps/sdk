using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class PrismaticJointTests
{
    [Fact]
    public void MotorReversesBetweenLimitsOnNativeTimeline()
    {
        var world = new World { Gravity = default };
        var support = world.AddBox(default, Vector2.One, 0);
        var carriage = world.AddBox(default, Vector2.One, 1);
        var rail = world.AddPrismatic(support, carriage, default, Vector2.UnitX, 0, 2, 12);
        rail.MotorSpeed = 3;
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.PrismaticReference")!);
        for (int tick = 1; tick <= 160; tick++)
        {
            if (tick == 81) rail.MotorSpeed = -3;
            world.Step(1f / 60);
            var expected = reader.ReadLine()!.Split(' ').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(tick, expected[0]);
            Assert.InRange(rail.Translation, expected[1] - .0001f, expected[1] + .0001f);
            Assert.InRange(carriage.Velocity.X, expected[2] - .001f, expected[2] + .001f);
            Assert.InRange(rail.MotorForce, expected[3] - .002f, expected[3] + .002f);
            Assert.False(world.Touching(support, carriage));
        }
        Assert.Null(reader.ReadLine());
    }

    [Fact]
    public void OffsetRailWakesSleepingCarriageAndReleasesItOnRemoval()
    {
        var world = new World { Gravity = default, EnableSleep = true };
        var support = world.AddBox(default, Vector2.One, 0);
        var carriage = world.AddBox(new(2, 2), Vector2.One, 1);
        var rail = world.AddPrismatic(support, carriage, new(2, 3), new(1, 1), -5, 5, 80);
        for (int i = 0; i < 60; i++) world.Step(1f / 60);
        Assert.False(carriage.IsAwake);
        rail.MotorSpeed = 2;
        for (int i = 0; i < 60; i++) world.Step(1f / 60, 4);
        Assert.InRange(rail.Translation, 1.8f, 2.1f);
        Assert.InRange(Math.Abs(carriage.Position.X - carriage.Position.Y), 0, .002f);
        Assert.InRange(Math.Abs(carriage.Angle), 0, .002f);
        Assert.True(world.RemoveBody(support));
        carriage.Velocity = new(0, 3);
        world.Step(1f / 60);
        Assert.Equal(new Vector2(0, 3), carriage.Velocity);
    }
}
