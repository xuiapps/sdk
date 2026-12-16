using System.Numerics;
using Xui.Physics.Box2DLite;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class BoxWorldTests
{
    [Fact]
    public void WedgeUsesItsSlopedFaceAndSettlesOnItsBase()
    {
        var world = new World();
        var floor = world.AddBox(new(0, -.5f), new(10, 1), 0);
        var wedge = world.AddPolygon(new(0, 0), [new(0, 0), new(2, 0), new(0, 2)], 1);
        var probe = world.AddBox(new(1.7f, 1.7f), new(.15f), 0);
        world.Step(1f / 120);
        Assert.False(world.Touching(wedge, probe));
        probe.Position = new(1, .95f);
        world.Step(1f / 120);
        Assert.True(world.Touching(wedge, probe));
        probe.Position = new(5, 5);
        for (int i = 0; i < 400; i++) world.Step(1f / 120);
        Assert.True(world.Touching(wedge, floor));
        Assert.InRange(wedge.Position.Y, .65f, .68f);
    }

    [Fact]
    public void SpringSettlesAtItsLoadedLength()
    {
        var world = new World();
        var ceiling = world.AddBox(new(0, 5), new(.2f), 0);
        var weight = world.AddBox(new(0, 2), new(.2f), 1);
        world.AddSpring(ceiling, weight, 1, 50, 5);
        for (int i = 0; i < 1200; i++) world.Step(1f / 240);
        Assert.InRange(ceiling.Position.Y - weight.Position.Y, 1.19f, 1.20f);
        Assert.InRange(weight.Velocity.Length(), 0, .002f);
    }

    [Fact]
    public void HingedBodySwingsAndStaysAttached()
    {
        var world = new World();
        var support = world.AddBox(new(0, 3), new(.1f), 0);
        var bob = world.AddBox(new(1, 2), new(.3f), 1);
        world.AddPivot(support, bob, support.Position);
        for (int i = 0; i < 120; i++) world.Step(1f / 120);
        Assert.True(bob.Position.X < 0);
        Assert.InRange(Vector2.Distance(bob.Position, support.Position), 1.40f, 1.43f);
    }

    [Fact]
    public void RotatedThinBoxesCanHaveOverlappingBoundsWithoutTouching()
    {
        var world = new World { Gravity = Vector2.Zero };
        var first = world.AddBox(new(0, 0), new(4, .1f), 1);
        var second = world.AddBox(new(0, .4f), new(4, .1f), 1);
        first.Angle = second.Angle = MathF.PI / 4;
        world.Step(1f / 60);
        Assert.Equal(0, world.ContactCount);
        second.Position = new(0, .1f);
        world.Step(1f / 60);
        Assert.True(world.Touching(first, second));
    }

    [Fact]
    public void ContactFrictionSlowsSlidingBox()
    {
        var world = new World();
        world.AddBox(new(0, -.5f), new(50, 1), 0);
        var box = world.AddBox(new(0, .5f), new(1), 1);
        box.Velocity = new(4, 0);
        for (int i = 0; i < 180; i++) world.Step(1f / 120);
        Assert.InRange(box.Position.X, .5f, 3f);
        Assert.InRange(box.Velocity.Length(), 0, .01f);
        Assert.InRange(box.Position.Y, .49f, .51f);
    }
}
