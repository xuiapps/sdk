using System.Globalization;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class DistanceJointTests
{
    [Fact]
    public void LoadedWinchMatchesNativeWhenReelingPayingOutAndHolding()
    {
        var world = new World { Gravity = new(0, -5) };
        var post = world.AddCircle(new(0, 4), .1f, 0);
        var load = world.AddBox(new(0, 2), new(1), 1);
        var joint = world.AddDistance(post, load, post.Position, load.Position, 2, limits: (1, 2.5f), maxMotorForce: 12);
        joint.MotorSpeed = -2;
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.WinchReference")!);
        for (int tick = 0; tick < 300; tick++)
        {
            if (tick == 100) joint.MotorSpeed = 2;
            if (tick == 220) joint.MotorSpeed = -1;
            world.Step(1f / 60);
            var f = Array.ConvertAll(r.ReadLine()!.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));
            Assert.InRange(MathF.Abs(joint.Length - f[1]), 0, .0001f);
            Assert.InRange(MathF.Abs(load.Velocity.Y - f[2]), 0, .001f);
            Assert.InRange(MathF.Abs(joint.MotorForce - f[3]), 0, .002f);
        }
        Assert.Null(r.ReadLine());
    }

    [Fact]
    public void OffsetRigidRodSupportsAnEccentricLoad()
    {
        var world = new World();
        var post = world.AddCircle(new(0, 4), .1f, 0);
        var load = world.AddBox(new(1, 2), new(2, 1), 1);
        var rod = world.AddDistance(post, load, post.Position, new(0, 2), 2);
        for (int i = 0; i < 240; i++) world.Step(1f / 240, 4);
        Assert.InRange(rod.Length, 1.99f, 2.01f);
        Assert.True(MathF.Abs(load.Angle) > .3f);
    }
}
