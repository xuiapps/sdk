using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ForkTests
{
    [Fact]
    public void ForkPreservesWarmStartsPendingLoadsAndIndependentFixtureLifetime()
    {
        var world = new World { EnableSleep = true, EnableWideContacts = true };
        var floor = world.AddBox(new(0,-.5f),new(15,1),0);
        var body = world.AddCompound(new(0,1.3f));
        world.AttachShape(body,new([new(-.5f,0)],.4f),1);
        var bumper = world.AttachShape(body,new([new(.6f,0)],.4f),2);
        var hinge = world.AddRevolute(floor,body,new(-.6f,1));
        hinge.SetSpring(2,.3f);
        for (int i=0;i<60;i++) world.Step(1f/120);
        body.ApplyForce(new(0,-3),body.Origin);
        var replay = world.Fork(out var map);
        var other = map.Resolve(body);
        var otherJoint = map.Resolve(hinge);
        for (int i=0;i<180;i++)
        {
            if (i == 45)
            {
                Assert.True(replay.RemoveShape(map.Resolve(bumper)));
                Assert.True(world.TryGetShapeBody(bumper,out _));
                Assert.True(world.RemoveShape(bumper));
            }
            world.Step(1f/120);
            replay.Step(1f/120);
            Assert.Equal(body.Position,other.Position);
            Assert.Equal(body.Angle,other.Angle);
            Assert.Equal(body.AngularVelocity,other.AngularVelocity);
            Assert.Equal(hinge.AnchorB,otherJoint.AnchorB);
            Assert.Equal(body.IsAwake,other.IsAwake);
            Assert.Equal(world.ContactCount,replay.ContactCount);
        }
        Assert.False(world.TryGetBody(other.Id,out _));
        Assert.False(replay.RemoveBody(body));
    }
}
