using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class BodyIdTests
{
    [Fact]
    public void RecyclingDoesNotAliasSurvivorsForeignBodiesOrStaleHandles()
    {
        var world = new World();
        var foreign = new World().AddCircle(default, 1, 0).Id;
        var original = world.AddCircle(default, 1, 0);
        var survivor = world.AddBox(new(3, 0), new(1), 1);
        Assert.False(world.TryGetBody(default, out _));
        Assert.False(world.RemoveBody(foreign));
        Assert.True(world.RemoveBody(original));
        for (int i = 0; i < 2048; i++)
        {
            var next = world.AddCircle(default, 1, 0);
            Assert.Equal(original.Id.Slot, next.Id.Slot);
            Assert.NotEqual(original.Id, next.Id);
            Assert.False(world.RemoveBody(original.Id));
            Assert.True(world.TryGetBody(survivor.Id, out var found));
            Assert.Same(survivor, found);
            Assert.True(world.RemoveBody(next.Id));
            Assert.False(world.TryGetBody(next.Id, out _));
        }
    }
}
