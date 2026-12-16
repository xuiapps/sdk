using System.Globalization;
using System.Numerics;
using Xunit;
using Xui.Physics.Box2D;

namespace Xui.Core.Tests.Physics;

public class WheelJointTests
{
    [Fact]
    public void SuspensionAndDriveFollowNativeTimeline()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.WheelReference")!);
        Compare(reader, false);
        Compare(reader, true);
        Assert.Null(reader.ReadLine());
    }

    private static void Compare(StreamReader reader, bool limited)
    {
        var world = new World { Gravity = default };
        var support = world.AddBox(default, Vector2.One, 0);
        var wheel = world.AddBox(default, Vector2.One, 1);
        var axle = world.AddWheel(support, wheel, default, Vector2.UnitX, 2, .25f, .8f, limited ? (-.08f, .08f) : null);
        axle.MotorSpeed = 3;
        wheel.Velocity = new(4, 0);
        for (int tick = 1; tick <= 160; tick++)
        {
            if (tick == 81)
            {
                axle.MotorSpeed = -3;
                wheel.Velocity = new(-4, 0);
            }
            world.Step(1f / 60);
            var expected = reader.ReadLine()!.Split(' ').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(tick, expected[0]);
            Assert.InRange(axle.Translation, expected[1] - .0001f, expected[1] + .0001f);
            Assert.InRange(wheel.Velocity.X, expected[2] - .001f, expected[2] + .001f);
            Assert.InRange(wheel.AngularVelocity, expected[3] - .001f, expected[3] + .001f);
            Assert.InRange(axle.MotorTorque, expected[4] - .001f, expected[4] + .001f);
            Assert.False(world.Touching(support, wheel));
        }
    }

    [Fact]
    public void MotorWakesBothBodiesAndRemovingChassisReleasesWheel()
    {
        var world = new World { Gravity = default, EnableSleep = true };
        var chassis = world.AddBox(default, new(3, 1), 2);
        var tire = world.AddCircle(new(1, -.4f), .5f, 1);
        var axle = world.AddWheel(chassis, tire, tire.Position, Vector2.UnitY, 2, .5f, 4);
        for (int i = 0; i < 120; i++) world.Step(1f / 60);
        Assert.False(chassis.IsAwake);
        Assert.False(tire.IsAwake);
        axle.MotorSpeed = 3;
        world.Step(1f / 60);
        Assert.True(chassis.IsAwake && tire.IsAwake);
        Assert.True(tire.AngularVelocity > 0 && chassis.AngularVelocity < 0);
        Assert.True(world.RemoveBody(chassis));
        tire.Velocity = new(3, 0);
        world.Step(1f / 60);
        Assert.Equal(3, tire.Velocity.X);
    }
}
