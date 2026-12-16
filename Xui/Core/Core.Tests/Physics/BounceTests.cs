using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class BounceTests
{
    [Fact]
    public void CircleBouncesAndSettlesLikeNative()
    {
        var world = new World();
        var floor = world.AddCapsule(new(-5,-.5f), new(5,-.5f), .5f, 0);
        var ball = world.AddCircle(new(0,2), .5f, 1);
        ball.Restitution = .65f;
        using var stream = typeof(BounceTests).Assembly.GetManifestResourceStream("Box2D.BounceReference")!;
        using var reader = new StreamReader(stream);
        int step = 0;
        using var trace = File.CreateText(Path.Combine(AppContext.BaseDirectory, "BounceComparison.txt"));
        while (reader.ReadLine() is { } line)
        {
            string[] fields = line.Split(' ');
            int checkpoint = int.Parse(fields[0], CultureInfo.InvariantCulture);
            while (step < checkpoint) { world.Step(1f / 240); step++; }
            float height = float.Parse(fields[1], CultureInfo.InvariantCulture);
            float speed = float.Parse(fields[2], CultureInfo.InvariantCulture);
            trace.WriteLine(FormattableString.Invariant($"{line} {ball.Position.Y:G9} {ball.Velocity.Y:G9}"));
            Assert.InRange(MathF.Abs(height - ball.Position.Y), 0, .0001f);
            Assert.InRange(MathF.Abs(speed - ball.Velocity.Y), 0, .001f);
        }
        Assert.Equal(720, step);
        Assert.True(world.Touching(floor, ball));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void RoundShapesCanRestOnPolygonsInEitherOrder(bool circle, bool dynamicFirst)
    {
        var world = new World();
        Body AddDynamic() => circle ? world.AddCircle(new(0,2), .3f, 1) :
            world.AddCapsule(new(-.6f,2), new(.6f,2), .3f, 1);
        if (!dynamicFirst) world.AddBox(new(0,-.5f),new(10,1),0);
        var body = AddDynamic();
        if (dynamicFirst) world.AddBox(new(0,-.5f),new(10,1),0);
        for (int i = 0; i < 500; i++) world.Step(1f/240);
        Assert.InRange(body.Position.Y, .295f, .305f);
        Assert.InRange(body.Velocity.Length(), 0, .01f);
    }

    [Fact]
    public void GlancingCapsuleEndsDoNotHitAcrossAnEmptyCorner()
    {
        var world = new World { Gravity = Vector2.Zero };
        var first = world.AddCapsule(new(-2,0), Vector2.Zero,.5f,0);
        var second = world.AddCapsule(new(.8f,.8f), new(2,.8f),.5f,1);
        world.Step(1f/240);
        Assert.Equal(0, world.ContactCount);
        second.Position -= new Vector2(.2f,.2f);
        world.Step(1f/240);
        Assert.True(world.Touching(first,second));
    }
}
