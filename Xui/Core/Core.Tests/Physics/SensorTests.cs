using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class SensorTests
{
    [Fact]
    public void MovingVisitorMatchesNativeAtEveryFinalTransform()
    {
        var world = new World { Gravity = Vector2.Zero };
        var sensor = world.AddBox(default, new(2), 0, isSensor: true);
        var visitor = world.AddCircle(new(-3, 0), .5f, 1);
        sensor.EnableSensorEvents = visitor.EnableSensorEvents = true;
        visitor.Velocity = new(2, 0);
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.SensorReference")!;
        using var reader = new StreamReader(stream);
        for (int i = 0; i < 24; i++)
        {
            if (i is 9 or 12) visitor.Filter = new(1, i == 9 ? 0 : ulong.MaxValue);
            world.Step(.125f);
            Assert.Equal(reader.ReadLine(), $"{i} {world.SensorBeginEvents.Length} {world.SensorEndEvents.Length} {world.SensorOverlaps.Length}");
            foreach (var pair in world.SensorOverlaps) Assert.Equal(new(sensor, visitor), pair);
            Assert.Equal(0, world.ContactCount);
        }
        Assert.Equal(new Vector2(3, 0), visitor.Position);
        world = new World();
        sensor = world.AddPolygon(default, [new(-1,-1), new(1,-1), new(0,2)], 0, isSensor: true);
        visitor = world.AddCapsule(new(-.6f,0), new(.6f,0), .2f, 0);
        sensor.EnableSensorEvents = visitor.EnableSensorEvents = true;
        for (int angle = 0; angle < 3; angle++)
            for (int y = -5; y <= 8; y++)
                for (int x = -6; x <= 6; x++)
                {
                    visitor.Position = new(x * .31f, y * .31f);
                    visitor.Angle = .7f * angle;
                    world.Step(.01f);
                    Assert.Equal(reader.ReadLine(), $"{angle} {x} {y} {world.SensorOverlaps.Length}");
                }
        Assert.Null(reader.ReadLine());
    }

    [Fact]
    public void TwoStaticSensorsReportBothDirectionsAndRejectDiagonalNearMiss()
    {
        var world = new World();
        var box = world.AddBox(default, new(2), 0, isSensor: true);
        var capsule = world.AddCapsule(new(1.4f, 1.4f), new(2, 2), .5f, 0, isSensor: true);
        box.EnableSensorEvents = capsule.EnableSensorEvents = true;
        world.Step(.01f);
        Assert.Empty(world.SensorOverlaps.ToArray());
        capsule.Position -= new Vector2(.1f);
        world.Step(.01f);
        Assert.Equal(new SensorOverlap[] {new(box, capsule), new(capsule, box)}, world.SensorBeginEvents.ToArray());
        box.EnableSensorEvents = false;
        world.Step(.01f);
        Assert.Equal(2, world.SensorEndEvents.Length);
        world.Step(.01f);
        Assert.Empty(world.SensorEndEvents.ToArray());
    }
}
