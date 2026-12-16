using Xui.Physics.Box2DLite;

namespace Xui.Tests.Memory;

public class BoxPhysicsAllocationTest
{
    [Fact]
    public void WorkshopReusesPolygonAndJointStorage()
    {
        var scene = new Xui.Apps.DemoApp.Pages.Archery.RangeGame(Xui.Apps.DemoApp.Pages.Archery.RangeLevel.Workshop);
        for (int i = 0; i < 1200; i++) scene.Step();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) scene.Step();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void SettledStackReusesAllStepStorage()
    {
        var world = new World();
        world.AddBox(new(0, -.5f), new(12, 1), 0);
        for (int i = 0; i < 6; i++)
            world.AddBox(new(0, i + .5f), new(1), 1);
        for (int i = 0; i < 600; i++) world.Step(1f / 120);
        Assert.True(world.ContactCount >= 6);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) world.Step(1f / 120);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.True(world.ContactCount >= 6);
    }
}
