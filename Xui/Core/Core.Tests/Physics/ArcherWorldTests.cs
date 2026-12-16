using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ArcherWorldTests
{
    [Fact]
    public void FallingBoxTracksNativeFreeFallAndRest()
    {
        var world = new World();
        var floor = world.AddBox(new(0, -.5f), new(10, 1), 0);
        var box = world.AddBox(new(0, 2), new(1), 1);
        using var stream = typeof(ArcherWorldTests).Assembly.GetManifestResourceStream("Box2D.DropReference")!;
        using var reader = new StreamReader(stream);
        int step = 0;
        while (reader.ReadLine() is { } line)
        {
            string[] fields = line.Split(' ');
            int checkpoint = int.Parse(fields[0], CultureInfo.InvariantCulture);
            while (step < checkpoint) { world.Step(1f / 240); step++; }
            float height = float.Parse(fields[1], CultureInfo.InvariantCulture);
            float speed = float.Parse(fields[2], CultureInfo.InvariantCulture);
            Assert.InRange(MathF.Abs(box.Position.Y - height), 0, .005f);
            Assert.InRange(MathF.Abs(box.Velocity.Y - speed), 0, .01f);
        }
        Assert.True(world.Touching(floor, box));
    }

    [Fact]
    public void SweepingPastAProximateBodyDoesNotScoreAHit()
    {
        var world = new World { Gravity = Vector2.Zero };
        var arrow = world.AddBox(default, new(1,.1f), .22f);
        var target = world.AddBox(new(0,.66f), new(1.2f), .38f);
        arrow.Velocity = new(8,0);
        world.Step(1f / 240);
        Assert.True(world.ContactCount > 0);
        Assert.False(world.Touching(arrow,target));
    }
}
