using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class JointGraphTests
{
    [Fact]
    public void ParallelHingesAndContactsReproduceSerialTrajectories()
    {
        using var pool = new ContactWorkers(2);
        var serial = new World();
        var parallel = new World { Workers = pool };
        var first = Populate(serial);
        var second = Populate(parallel);
        for (int t = 0; t < 90; t++)
        {
            serial.Step(1f / 60);
            parallel.Step(1f / 60);
            Assert.True(parallel.LastParallelJointStageCount > 0);
            for (int i = 0; i < first.Length; i++)
            {
                Assert.Equal(first[i].Position, second[i].Position);
                Assert.Equal(first[i].Angle, second[i].Angle);
                Assert.Equal(first[i].Velocity, second[i].Velocity);
            }
        }
    }

    [Fact]
    public void RebuildsOnlyWhenGraphCanSplitAndReactivatesPairsAfterTypeChange()
    {
        var world = new World { EnableSleep = true, Gravity = default };
        var first = world.AddCircle(default, .5f, 1);
        var second = world.AddCircle(new(1,0), .5f, 2);
        var hinge = world.AddRevolute(first, second, new(.5f,0));
        for (int i = 0; i < 50; i++) world.Step(1f/60);
        Assert.Equal(1,world.IslandRebuildCount);
        Assert.Equal(0,world.AwakeBodyCount);
        var id = second.Id;
        world.SetBodyType(first,BodyType.Static);
        world.SetBodyType(second,BodyType.Kinematic);
        world.Step(1f/60);
        Assert.False(world.Touching(first,second));
        world.SetBodyType(second,BodyType.Dynamic);
        world.Step(1f/60);
        Assert.True(world.Touching(first,second));
        Assert.Equal(id,second.Id);
        Assert.Equal(2,second.Mass);
        Assert.True(world.RemoveJoint(hinge));
        second.Position = new(3,0);
        world.Step(1f/60);
        Assert.False(world.Touching(first,second));
    }

    private static Body[] Populate(World world)
    {
        var floor = world.AddBox(new(0,-.5f),new(900,1),0);
        var bars = new Body[192];
        for (int i = 0; i < bars.Length; i++)
        {
            var body = bars[i] = world.AddBox(new(2*i,.5f),new(1,.95f),1);
            var hinge = world.AddRevolute(floor,body,body.Position + new Vector2(-.45f,0));
            hinge.SetSpring(2,.7f, .4f);
        }
        return bars;
    }
}
