using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class BodyRemovalTests
{
    [Fact]
    public void RecreatingTouchingBodiesMatchesNativeEndEvents()
    {
        var world = new World { Gravity = Vector2.Zero };
        var floor = world.AddCircle(default, 1, 0);
        floor.EnableSensorEvents = true;
        var sensor = world.AddCircle(new(2, 0), 1, 0, true);
        sensor.EnableSensorEvents = true;
        sensor.Filter = new(1, 2);
        using var stream = GetType().Assembly.GetManifestResourceStream("Box2D.RemovalReference")!;
        using var reader = new StreamReader(stream);
        void Sample()
        {
            world.Step(1f / 240);
            Assert.Equal(reader.ReadLine(), $"{world.BeginContacts.Length} {world.EndContacts.Length} {world.SensorBeginEvents.Length} {world.SensorEndEvents.Length}");
        }
        for (int i = 0; i < 3; i++)
        {
            var visitor = world.AddCircle(new(2, 0), 1, 1);
            visitor.Filter = new(2, ulong.MaxValue);
            visitor.EnableSensorEvents = true;
            Sample();
            Sample();
            if (i == 2) Assert.True(world.RemoveBody(sensor));
            Assert.True(world.RemoveBody(visitor));
            Assert.False(world.Touching(floor, visitor));
            Assert.False(world.RemoveBody(visitor));
            Sample();
            Assert.Equal(new(floor, visitor), world.EndContacts[0]);
            Assert.Equal(new(sensor, visitor), world.SensorEndEvents[0]);
            Sample();
        }
        Assert.Null(reader.ReadLine());
        Assert.Equal(1, world.BodyCount);
    }

    [Fact]
    public void RemovingMiddleProxyPreservesBufferedAndStationaryPairs()
    {
        var world = new World { Gravity = Vector2.Zero };
        var floor = world.AddBox(default, new(20, 1), 0);
        var middle = world.AddBox(new(-5, 1), Vector2.One, 1);
        var kept = world.AddBox(new(4, 1), Vector2.One, 1);
        world.Step(.01f);
        var fresh = world.AddBox(new(7, 1), Vector2.One, 1);
        world.RemoveBody(middle);
        var replacement = world.AddBox(new(-5, 1), Vector2.One, 1);
        Assert.False(world.RemoveBody(new World().AddCircle(default, 1, 0)));
        Assert.False(world.RemoveBody(middle));
        world.Step(.01f);
        Assert.True(world.Touching(floor, kept));
        Assert.Contains(new BodyPair(floor, replacement), world.BeginContacts.ToArray());
        Assert.Contains(new BodyPair(floor, fresh), world.BeginContacts.ToArray());
        Assert.DoesNotContain(new BodyPair(floor, kept), world.BeginContacts.ToArray());
        Assert.Equal(new(floor, middle), Assert.Single(world.EndContacts.ToArray()));
    }

    [Fact]
    public void RemovingAnchorReleasesBothJoints()
    {
        var world = new World { Gravity = Vector2.Zero };
        var anchor = world.AddCircle(default, .1f, 0);
        var mass = world.AddCircle(new(2, 0), .1f, 1);
        world.AddPivot(anchor, mass, Vector2.One);
        world.AddSpring(anchor, mass, 2, 50, 1);
        world.Step(.01f);
        world.RemoveBody(anchor);
        mass.Velocity = new(1, 0);
        world.Step(.25f);
        Assert.Equal(new Vector2(2.25f, 0), mass.Position);
        Assert.Throws<ArgumentException>(() => world.AddPivot(anchor, mass, default));
    }
}
