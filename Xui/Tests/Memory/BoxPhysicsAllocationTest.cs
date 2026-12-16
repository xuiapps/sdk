using Xui.Physics.Box2D;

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
    public void RepeatedSensorCrossingsReuseEventStorage()
    {
        var world = new World();
        var sensor = world.AddCircle(default, 1, 0, isSensor: true);
        var visitor = world.AddBox(default, new(1), 0);
        sensor.EnableSensorEvents = visitor.EnableSensorEvents = true;
        void Simulate(int tick)
        {
            visitor.Position = new(tick % 4 < 2 ? 0 : 4, 0);
            world.Step(1f / 120);
        }
        for (int i = 0; i < 32; i++) Simulate(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int begins = 0, ends = 0;
        for (int i = 0; i < 1000; i++)
        {
            Simulate(i);
            begins += world.SensorBeginEvents.Length;
            ends += world.SensorEndEvents.Length;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(250, begins);
        Assert.Equal(250, ends);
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
