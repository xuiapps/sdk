using System.Globalization;
using System.Numerics;
using Xunit;
using Xui.Physics.Box2D;

namespace Xui.Core.Tests.Physics;

public class CargoPhysicsTests
{
    private static StreamReader Reference(string name) =>
        new(typeof(CargoPhysicsTests).Assembly.GetManifestResourceStream("Box2D." + name)!);

    private static float[] Row(StreamReader reader) =>
        Array.ConvertAll(reader.ReadLine()!.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));

    private static void Near(float actual, float expected, float tolerance) =>
        Assert.InRange(actual, expected - tolerance, expected + tolerance);

    [Fact]
    public void OffsetRoundedMassMatchesNative()
    {
        Vector2[] points = [new(1,2), new(4,2), new(3,4), new(1.5f,5)];
        Span<Vector2> hull = stackalloc Vector2[8];
        int n = ConvexHull.Compute(points, hull);
        using var r = Reference("MassReference");
        for (int shape = 0; shape < 3; shape++)
            for (int skin = 0; skin < 4; skin++)
            {
                ReadOnlySpan<Vector2> core = shape == 2 ? hull[..n] : points.AsSpan(0, shape+1);
                var actual = ShapeMass.Compute(new(core, .1f*(skin+1)), 1.7f);
                var f = Row(r);
                Near(actual.Mass,f[2],.00002f);
                Near(actual.Center.X,f[3],.00002f);
                Near(actual.Center.Y,f[4],.00002f);
                Near(actual.RotationalInertia,f[5],.00004f);
            }
        Assert.Null(r.ReadLine());
    }

    [Fact]
    public void RoundedCornerSupportsRayAndCircleContact()
    {
        var world = new World();
        var body = world.AddRoundedHull(default, [new(-1,-1),new(1,-1),new(1,1),new(-1,1)], .25f, 0);
        var hit = world.CastRay(new(new(1.15f,3), new(0,-3)), out var id);
        Assert.True(hit.Hit);
        Assert.Equal(body.Id,id);
        Near(hit.Point.Y,1.2f,.02f);
        var ball = world.AddCircle(new(1.2f,1.2f),.1f,1);
        world.Step(1f/60);
        Assert.True(world.Touching(body,ball));
    }

    [Fact]
    public void WeldLinearAndAngularResponsesMatchNative()
    {
        using var r = Reference("WeldReference");
        for (int mode = 0; mode < 3; mode++)
        {
            var world = new World { Gravity = default };
            var post = world.AddCircle(default,.1f,0);
            var load = world.AddBox(default,new(1),1);
            var joint = world.AddWeld(post,load,default,mode != 0 ? 2 : 0,mode == 1 ? 3 : 0,.5f);
            for (int tick = 0; tick < 80; tick++)
            {
                if (tick is 0 or 40)
                {
                    load.Velocity = new(tick == 0 ? 3 : -2,0);
                    load.AngularVelocity = tick == 0 ? -2 : 1;
                }
                world.Step(1f/60);
                var f = Row(r);
                Near(load.Position.X,f[2],.0001f);
                Near(load.Velocity.X,f[3],.0002f);
                Near(load.Angle,f[4],.0002f);
                Near(load.AngularVelocity,f[5],.0005f);
                Near(joint.Force.X,f[6],.005f);
                Near(joint.Torque,f[7],.003f);
            }
            Assert.True(world.RemoveJoint(joint));
            Assert.False(world.RemoveJoint(joint));
        }
        Assert.Null(r.ReadLine());
    }
}
