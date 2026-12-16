using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class KinematicTests
{
    [Fact]
    public void MovingPlatformAndRiderFollowNativeLiftTrace()
    {
        var world = new World { Gravity = new(0, -5) };
        var platform = world.AddKinematicBox(default, new(6, .5f));
        var load = world.AddCircle(new(0, .75f), .5f, MathF.PI * .25f);
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.KinematicReference")!);
        for (int tick = 0; tick < 150; tick++)
        {
            if (tick is 20 or 80) platform.Velocity = new(0, tick == 20 ? 1 : -.5f);
            world.Step(1f / 120);
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));
            Assert.InRange(MathF.Abs(platform.Position.Y - f[1]), 0, .00001f);
            Assert.InRange(MathF.Abs(load.Position.Y - f[2]), 0, .003f);
            Assert.InRange(MathF.Abs(load.Velocity.Y - f[3]), 0, .025f);
        }
        Assert.Null(r.ReadLine());
    }

    [Fact]
    public void BulletClipsAgainstCrossingPlatformWithoutStoppingItsDrive()
    {
        var world = new World { Gravity = default };
        var platform = world.AddKinematicBox(new(0,-2), new(.3f,1));
        var ball = world.AddCircle(new(-2,0), .25f, 1);
        ball.IsBullet = true;
        ball.Velocity = new(4,0);
        platform.SetTargetTransform(new(0,2), 0, 1);
        platform.ApplyLinearImpulseToCenter(new(900,0));
        world.Step(1);
        Assert.InRange(ball.MotionFraction, .39f, .5f);
        Assert.Equal(new Vector2(0,2), platform.Position);
        Assert.Equal(1, platform.MotionFraction);
    }

    [Fact]
    public void MovingSupportWakesItsSleepingPassenger()
    {
        var world = new World { EnableSleep = true };
        var platform = world.AddKinematicBox(default, new(5,1));
        var rider = world.AddCircle(new(0,1), .5f, 1);
        for (int i = 0; i < 160; i++) world.Step(1f/120);
        Assert.False(rider.IsAwake);
        platform.Velocity = Vector2.UnitY;
        world.Step(1f/120);
        Assert.True(rider.IsAwake);
        Assert.True(rider.Velocity.Y > .9f);
    }
}
