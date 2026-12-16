using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class IslandSleepTests
{
    [Fact]
    public void IndependentContactIslandsMatchNativeSleepAndWakeTimeline()
    {
        var world = new World { Gravity = default, EnableSleep = true };
        world.AddBox(new(0,-1),new(40,1),0);
        Body[] bodies = new Body[4];
        for (int i = 0; i < 4; i++) bodies[i] = world.AddCircle(new(i % 2 + 10 * (i / 2), 0), .5f, 1);
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.SleepReference")!;
        using var reader = new StreamReader(stream);
        for (int tick = 1; tick <= 70; tick++)
        {
            if (tick == 61) bodies[0].Velocity = new(1,0);
            world.Step(1f / 60);
            var expected = reader.ReadLine();
            var actual = string.Join(" ", bodies.Select(b => b.IsAwake ? 1 : 0));
            Assert.Equal(expected, $"{tick} {actual}");
            Assert.True(world.Touching(bodies[2], bodies[3]));
        }
        Assert.Null(reader.ReadLine());
    }

    [Fact]
    public void JointsWakeTogetherAndRemovingSupportWakesItsBody()
    {
        var world = new World { EnableSleep = true, Gravity = default };
        var a = world.AddCircle(default,.1f,1);
        var b = world.AddCircle(new(2,0),.1f,1);
        var c = world.AddCircle(new(4,0),.1f,1);
        var support = world.AddCircle(new(6,0),.1f,0);
        world.AddPivot(a,b,new(1,0));
        world.AddSpring(b,c,2,10,1);
        world.AddSpring(c,support,2,10,1);
        for (int i = 0; i < 40; i++) world.Step(1f / 60);
        Assert.False(a.IsAwake || b.IsAwake || c.IsAwake);
        world.RemoveBody(support);
        world.Step(.01f);
        Assert.True(a.IsAwake && b.IsAwake && c.IsAwake);
        for (int i = 0; i < 60; i++) world.Step(1f / 60);
        a.Position += new System.Numerics.Vector2(.1f,0);
        world.Step(.01f);
        Assert.True(a.IsAwake && b.IsAwake && c.IsAwake);
    }

    [Fact]
    public void MovingAStaticSupportWakesTheStackAboveIt()
    {
        var world = new World { EnableSleep = true };
        var ledge = world.AddBox(new(0,-.5f),new(5,1),0);
        var box = world.AddBox(new(0,.5f),new(1),1);
        for (int i = 0; i < 180; i++) world.Step(1f / 60);
        Assert.False(box.IsAwake);
        ledge.Position = new(10,-.5f);
        world.Step(1f / 60);
        Assert.True(box.IsAwake);
        Assert.True(box.Velocity.Y < 0);
    }
}
