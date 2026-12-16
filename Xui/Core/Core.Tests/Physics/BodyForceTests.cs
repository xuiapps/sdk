using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class BodyForceTests
{
    [Fact]
    public void DrivenDampedFlightMatchesNative()
    {
        var world = new World { Gravity = new(0, -5) };
        var body = world.AddBox(default, new(2, 1), 2);
        body.GravityScale = .7f; body.LinearDamping = .3f; body.AngularDamping = .4f;
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.ForceReference")!);
        for (int tick = 0; tick < 120; tick++)
        {
            var point = body.Position + new Vector2(.5f, 0);
            if (tick < 40) { body.ApplyForce(new(4, 3), point); body.ApplyTorque(-.5f); }
            if (tick == 50) { body.ApplyLinearImpulse(new(-2, 1), point); body.ApplyAngularImpulse(1); }
            world.Step(1f / 60);
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));
            Assert.InRange(Vector2.Distance(body.Position, new(f[1], f[2])), 0, .0001f);
            Assert.InRange(Vector2.Distance(body.Velocity, new(f[3], f[4])), 0, .0001f);
            Assert.InRange(MathF.Abs(body.AngularVelocity - f[5]), 0, .0001f);
        }
        Assert.Null(r.ReadLine());
    }

    [Fact]
    public void SleepingBodyHonorsWakeFlagAndConsumesAForceOnce()
    {
        var world = new World { Gravity = default, EnableSleep = true };
        var ball = world.AddCircle(default, 1, 2);
        for (int i = 0; i < 100; i++) world.Step(1f / 60);
        Assert.False(ball.IsAwake);
        ball.ApplyForceToCenter(new(4, 0), wake: false);
        world.Step(.5f);
        Assert.False(ball.IsAwake);
        ball.ApplyForceToCenter(new(4, 0));
        world.Step(.5f);
        world.Step(.5f);
        Assert.Equal(1, ball.Velocity.X);
    }
}
