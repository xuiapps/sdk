using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class CompoundTests
{
    [Fact]
    public void SpinningChassisKeepsItsOriginAndChangesItsMassLikeNative()
    {
        var world = new World { Gravity = default };
        var body = world.AddCompound(new(3,4));
        world.AttachShape(body,new([new(-1,-.5f),new(1,-.5f),new(1,.5f),new(-1,.5f)]),2);
        body.AngularVelocity = 1;
        var bumper = world.AttachShape(body,new([new(1.5f,.25f)],.25f),2);
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.CompoundReference")!);
        Check();
        body.ApplyLinearImpulse(new(2,3),new(4,5));
        Check();
        for (int i = 0; i < 30; i++) world.Step(1f/120);
        Check();
        var origin = body.Origin;
        Assert.True(world.RemoveShape(bumper));
        Assert.InRange(Vector2.Distance(origin,body.Origin),0,.000001f);
        Assert.False(world.TryGetShapeBody(bumper,out _));
        Check();

        void Check()
        {
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s,CultureInfo.InvariantCulture));
            float[] values = [body.Mass,body.RotationalInertia,body.Position.X,body.Position.Y,body.Velocity.X,body.Velocity.Y,body.AngularVelocity];
            for (int i=0;i<values.Length;i++) Assert.InRange(MathF.Abs(values[i]-f[i]),0,.00015f);
        }
    }

    [Fact]
    public void SensorSurvivesBumperRemovalAndQueriesReturnTheOwningBody()
    {
        var world = new World { Gravity = default };
        var cart = world.AddCompound(default);
        var bumper = world.AttachShape(cart,new([new(1,0)],.2f),1);
        var sensor = world.AttachShape(cart,new([new(3,0)],.5f),0,true);
        var visitor = world.AddCircle(new(3,0),.1f,0);
        visitor.EnableSensorEvents = true;
        Assert.True(world.CastRay(new(new(1,2),new(0,-4)),out var id).Hit);
        Assert.Equal(cart.Id,id);
        world.Step(.01f);
        var entry = Assert.Single(world.SensorBeginEvents.ToArray());
        Assert.Equal(sensor,entry.SensorShape);
        Assert.Same(cart,entry.Sensor);
        Assert.True(world.RemoveShape(bumper));
        Assert.False(world.CastRay(new(new(1,2),new(0,-4)),out _).Hit);
        world.Step(.01f);
        Assert.Single(world.SensorOverlaps.ToArray());
        Assert.Empty(world.SensorEndEvents.ToArray());
        Assert.True(world.RemoveBody(cart));
        world.Step(.01f);
        Assert.Equal(entry,Assert.Single(world.SensorEndEvents.ToArray()));
        Assert.False(world.TryGetShapeBody(sensor,out _));
    }

    [Fact]
    public void TwoFootContactsShareOneRigidBodyAndKeepSeparateWarmStarts()
    {
        var world = new World { EnableWideContacts = true };
        var floor = world.AddBox(new(0,-.5f),new(30,1),0);
        var cart = world.AddCompound(new(0,2));
        world.AttachShape(cart,new([new(-1,0)],.3f),1);
        world.AttachShape(cart,new([new(1,0)],.3f),1);
        for (int i=0;i<360;i++) world.Step(1f/120);
        Assert.True(world.Touching(cart,floor));
        Assert.InRange(cart.Position.Y,.28f,.32f);
        Assert.InRange(MathF.Abs(cart.Angle),0,.01f);
        Assert.Equal(2,world.ContactCount);
        Assert.Equal(2,world.BodyCount);
    }
}
