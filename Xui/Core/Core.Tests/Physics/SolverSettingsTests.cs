using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class SolverSettingsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestitutionThresholdChoosesWhetherImpactBounces(bool warm)
    {
        float Rebound(float threshold)
        {
            var w = new World { Gravity = default, EnableWarmStarting = warm, RestitutionThreshold = threshold };
            w.AddBox(new(0,-.5f),new(10,1),0);
            var ball = w.AddCircle(new(0,.5f),.5f,1);
            ball.Restitution = 1;
            ball.Velocity = new(0,-2);
            w.Step(1f / 60);
            return ball.Velocity.Y;
        }
        Assert.InRange(Rebound(1),1.99f,2.01f);
        Assert.InRange(Rebound(3),-.01f,.01f);
    }

    [Fact]
    public void SpeedLimitAppliesToImmediateImpulsesAndTheIntegratedMotion()
    {
        var world = new World { Gravity = default, MaxLinearSpeed = 5 };
        var body = world.AddCircle(default,1,1);
        body.ApplyLinearImpulseToCenter(new(60,80));
        Assert.Equal(5,body.Velocity.Length(),5);
        body.ApplyForceToCenter(new(600,800));
        world.Step(1);
        Assert.Equal(5,body.Position.Length(),5);
    }
}
