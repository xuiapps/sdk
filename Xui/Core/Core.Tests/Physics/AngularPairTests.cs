using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class AngularPairTests
{
    [Fact]
    public void RotatingPairMatchesNativeInBothOrdersAndBulletRoles()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.AngularPairReference")!);
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split(' ').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            foreach (bool reverse in new[] { false, true })
            foreach (bool armIsBullet in new[] { false, true })
            foreach (int hz in new[] { 30, 240 })
            {
                var world = new World { Gravity = default };
                Vector2 start = new(f[2], .7f);
                Body arm, courier;
                if (reverse) { courier = world.AddBox(start, new(.24f,.7f), 1); arm = world.AddBox(default, new(4,.08f), 1); }
                else { arm = world.AddBox(default, new(4,.08f), 1); courier = world.AddBox(start, new(.24f,.7f), 1); }
                (armIsBullet ? arm : courier).IsBullet = true;
                arm.Angle = -f[0] * MathF.PI / 4;
                arm.AngularVelocity = f[3] * hz;
                arm.Velocity = new(.18f * hz, .1f * hz);
                courier.Angle = .1f;
                courier.AngularVelocity = f[1] * 1.1f * hz;
                courier.Velocity = new(0, -1.4f * hz);
                world.Step(1f / hz);
                Assert.Equal(f[4] < 1, arm.MotionFraction < 1);
                Assert.InRange(Math.Abs(arm.MotionFraction - f[4]), 0, .003f);
                Assert.Equal(arm.MotionFraction, courier.MotionFraction);
                Assert.InRange(Math.Abs(arm.Angle - (-f[0]*MathF.PI/4 + f[3]*f[4])), 0, .02f);
                Assert.InRange(Vector2.Distance(courier.Position, start + f[4]*new Vector2(0,-1.4f)), 0, .005f);
            }
            rows++;
        }
        Assert.Equal(30, rows);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CapsuleArcReachesOutsideBothEndpointBounds(bool armIsBullet)
    {
        var world = new World { Gravity = default };
        var arm = world.AddCapsule(new(-2,0), new(2,0), .04f, 1);
        arm.AngularVelocity = 60 * MathF.PI;
        var courier = world.AddCircle(new(.1f, 1.8f), .1f, 1);
        courier.Velocity = new(-12, 0);
        (armIsBullet ? arm : courier).IsBullet = true;
        world.Step(1f / 60);
        Assert.InRange(arm.MotionFraction, .45f, .49f);
        Assert.Equal(arm.MotionFraction, courier.MotionFraction);
    }

    [Fact]
    public void LaterImpactUsesAngleAtPriorStaticStop()
    {
        var world = new World { Gravity = default };
        world.AddBox(new(4,0), new(.1f, 4), 0);
        var target = world.AddBox(new(2,0), new(.5f,.3f), 1);
        var bullet = world.AddCircle(default, .25f, 1);
        bullet.IsBullet = true;
        target.Velocity = new(300,0);
        target.AngularVelocity = 60;
        bullet.Velocity = new(330,0);
        world.Step(1f/60);
        Assert.InRange(target.MotionFraction, .3f, .4f);
        Assert.InRange(bullet.MotionFraction, .53f, .65f);
        Assert.Equal(target.MotionFraction, target.Angle, 5);
        Assert.InRange(target.Position.X - bullet.Position.X, .48f, .57f);
    }
}
