using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class MovingSweepTests
{
    private static Body Shape(World world, int kind, Vector2 center) => kind switch
    {
        0 => world.AddCircle(center, .25f, 1),
        1 => world.AddBox(center, new(.6f, .4f), 1),
        _ => world.AddCapsule(center - new Vector2(.2f, 0), center + new Vector2(.2f, 0), .16f, 1)
    };

    [Fact]
    public void MovingShapesMeetAtNativeTimeInEitherRegistrationOrder()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.MovingReference")!);
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split(' ').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            Vector2 startA = new(f[2], f[3]), endA = new(f[4], f[5]);
            Vector2 startB = new(f[6], f[7]), endB = new(f[8], f[9]);
            foreach (bool reverse in new[] { false, true })
            foreach (int hz in new[] { 30, 240 })
            {
                var world = new World { Gravity = default };
                Body a, b;
                if (reverse) { b = Shape(world, (int)f[1], startB); a = Shape(world, (int)f[0], startA); }
                else { a = Shape(world, (int)f[0], startA); b = Shape(world, (int)f[1], startB); }
                b.IsBullet = true;
                a.Velocity = hz * (endA - startA);
                b.Velocity = hz * (endB - startB);
                world.Step(1f / hz);
                Assert.Equal(f[10] < 1, b.MotionFraction < 1);
                Assert.Equal(a.MotionFraction, b.MotionFraction);
                Assert.InRange(Math.Abs(b.MotionFraction - f[10]), 0, .001f);
                Assert.InRange(Vector2.Distance(a.Position, Vector2.Lerp(startA, endA, f[10])), 0, .008f);
                Assert.InRange(Vector2.Distance(b.Position, Vector2.Lerp(startB, endB, f[10])), 0, .008f);
            }
            rows++;
        }
        Assert.Equal(45, rows);
    }

    [Fact]
    public void TargetCanHitWallBeforeBulletCatchesIt()
    {
        var world = new World { Gravity = default };
        world.AddBox(new(4,0), new(.1f, 2), 0);
        var target = Shape(world, 0, new(2,0));
        var bullet = Shape(world, 0, default);
        bullet.IsBullet = true;
        target.Velocity = new(300,0);
        bullet.Velocity = new(330,0);
        world.Step(1f/60);
        Assert.InRange(target.Position.X, 3.69f, 3.72f);
        Assert.InRange(target.Position.X - bullet.Position.X, .48f, .51f);
        Assert.True(bullet.MotionFraction > target.MotionFraction);
    }

    [Fact]
    public void SleepingTargetWakesAndReceivesImpulseOnNextStep()
    {
        var world = new World { Gravity = default, EnableSleep = true };
        var target = Shape(world, 0, new(2, 0));
        for (int i = 0; i < 80; i++) world.Step(1f / 60);
        Assert.False(target.IsAwake);
        var bullet = Shape(world, 0, default);
        bullet.IsBullet = true;
        bullet.Velocity = new(180, 0);
        world.Step(1f / 60);
        Assert.True(target.IsAwake);
        Assert.InRange(bullet.Position.X, 1.49f, 1.52f);
        world.Step(1f / 60);
        Assert.True(target.Velocity.X > 0);
        Assert.True(bullet.Velocity.X < 180);
        Assert.InRange(bullet.Velocity.X + target.Velocity.X, 179.99f, 180.01f);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void EarliestTargetWinsAndExcludedPairsPass(bool enabled, bool filterNear)
    {
        var world = new World { Gravity = default, EnableContinuous = enabled };
        var bullet = Shape(world, 0, default);
        bullet.IsBullet = true;
        Shape(world, 0, new(.8f,0)).IsBullet = true;
        world.AddCircle(new(1.2f,0), .2f, 1, true);
        var far = Shape(world, 0, new(4,0));
        var near = Shape(world, 0, new(2,0));
        if (filterNear) near.Filter = new(2,0);
        bullet.Velocity = new(300,0);
        world.Step(1f/60);
        Assert.Equal(enabled && !filterNear, near.MotionFraction < 1);
        Assert.Equal(enabled && filterNear, far.MotionFraction < 1);
        Assert.Equal(enabled, bullet.MotionFraction < 1);
    }
}
