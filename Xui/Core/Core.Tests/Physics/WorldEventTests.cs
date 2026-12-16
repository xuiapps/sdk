using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class WorldEventTests
{
    [Fact]
    public void HitThresholdAndMoveCountsMatchNative()
    {
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.HitReference")!);
        for (int speed = 1; speed <= 5; speed++)
        {
            var w = new World { Gravity = default, HitEventThreshold = 2 };
            w.AddBox(new(0, -.5f), new(10, 1), 0);
            var ball = w.AddCircle(new(0, .5f), .5f, 1);
            ball.EnableHitEvents = true;
            ball.Velocity = new(0, -speed);
            w.Step(1f / 60);
            var e = w.ContactHitEvents.Length == 0 ? default : w.ContactHitEvents[0];
            Assert.Equal(r.ReadLine(), FormattableString.Invariant(
                $"{speed} {w.ContactHitEvents.Length} {w.BodyMoveEvents.Length} {e.ApproachSpeed} {e.Point.Y} {e.Normal.Y}"));
        }
        Assert.Null(r.ReadLine());
    }

    [Fact]
    public void ContactHitUsesImpactSpeedAndTheStaticFace()
    {
        var world = new World { Gravity = default };
        var floor = world.AddBox(new(0,-.5f),new(10,1),0);
        var ball = world.AddCircle(new(0,.5f),.5f,1);
        ball.EnableHitEvents = true;
        ball.Velocity = new(0,-4);
        world.Step(1f/60);
        var hit = Assert.Single(world.ContactHitEvents.ToArray());
        Assert.Equal(floor.Id, hit.A);
        Assert.Equal(ball.Id, hit.B);
        Assert.Equal(4, hit.ApproachSpeed);
        Assert.Equal(0, hit.Point.Y, 5);
        Assert.Equal(1, hit.Normal.Y);
        world.Step(1f/60);
        Assert.Equal(0, world.ContactHitEvents.Length);
    }

    [Fact]
    public void MoveAndSleepEventsExpireOnNextStep()
    {
        var world = new World { Gravity = default, EnableSleep = true };
        var body = world.AddBox(default,new(1),1);
        body.Velocity = new(2,0);
        world.Step(.5f);
        var moved = Assert.Single(world.BodyMoveEvents.ToArray());
        Assert.Equal(body.Id, moved.Body);
        Assert.Equal(1,moved.Position.X);
        body.Velocity = default;
        int sleeps = 0;
        for (int i=0;i<100;i++)
        {
            world.Step(1f/60);
            foreach (var e in world.BodyMoveEvents) if (e.FellAsleep) sleeps++;
        }
        Assert.Equal(1,sleeps);
        Assert.Equal(0,world.BodyMoveEvents.Length);
    }

    [Fact]
    public void LastSuppressingJointRestoresCollision()
    {
        var world = new World { Gravity = default };
        var a = world.AddBox(default,new(2),0);
        var b = world.AddCircle(new(0,1.4f),.5f,1);
        var one = world.AddWheel(a,b,b.Position,new(0,1),2,.5f,1);
        var two = world.AddPrismatic(a,b,b.Position,new(1,0),-1,1,1);
        Assert.True(world.RemoveJoint(one));
        Assert.False(world.RemoveJoint(one));
        world.Step(.01f);
        Assert.Equal(0,world.ContactCount);
        Assert.True(world.RemoveJoint(two));
        world.Step(.01f);
        Assert.True(world.ContactCount>0);
    }
}
