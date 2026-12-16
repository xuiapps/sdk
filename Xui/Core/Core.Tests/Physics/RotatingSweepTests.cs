using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class RotatingSweepTests
{
    [Fact]
    public void IntegratedPoseMatchesNativeSubdividedTimeOfImpact()
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.RotatingReference")!);
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            bool capsule = fields[0] == "1";
            int direction = int.Parse(fields[1]), path = int.Parse(fields[2]);
            float expected = float.Parse(fields[3], CultureInfo.InvariantCulture);
            foreach (int hz in new[] { 30, 240 })
            {
                var world = new World { Gravity = default };
                world.AddBox(new(path == 2 ? 2.4f : 1.96f, 0), new(.05f, 1.6f), 0);
                var beam = capsule ? world.AddCapsule(new(-2,0), new(2,0), .06f, 1) :
                    world.AddBox(default, new(4,.08f), 1);
                float start = direction * -MathF.PI / 4;
                float angle = direction * (path == 3 ? 2 * MathF.PI : MathF.PI / 2);
                float dx = path == 1 ? .35f : 0;
                beam.Angle = start;
                beam.AngularVelocity = angle * hz;
                beam.Velocity = new(dx * hz, 0);
                world.Step(1f / hz);
                Assert.Equal(expected < 1, beam.MotionFraction < 1);
                Assert.True(Math.Abs(expected - beam.MotionFraction) <= .003f, $"{line}: managed {beam.MotionFraction}");
                Assert.Equal(start + angle * beam.MotionFraction, beam.Angle, 5);
                Assert.Equal(dx * beam.MotionFraction, beam.Position.X, 5);
            }
            rows++;
        }
        Assert.Equal(16, rows);
    }

    [Fact]
    public void RotatingAboutAnEmbeddedPegRemainsOneContinuousContact()
    {
        ReadOnlySpan<Vector2> peg = [Vector2.Zero];
        ReadOnlySpan<Vector2> arm = [new(-2, 0), new(2, 0)];
        float time = ConvexQuery.RotatingFraction(new(peg, .07f), new(arm, .06f),
            default, 4 * MathF.Tau, 1);
        Assert.Equal(1, time);
    }

    [Theory]
    [InlineData(30, false)]
    [InlineData(240, false)]
    [InlineData(30, true)]
    [InlineData(240, true)]
    public void FirstReturnToStartingStopMatchesNativeDistance(int hz, bool movingStop)
    {
        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.ReentryReference")!);
        int rows = 0;
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            bool capsule = fields[0] == "1";
            int direction = int.Parse(fields[1]), quarters = int.Parse(fields[2]);
            float expected = float.Parse(fields[3], CultureInfo.InvariantCulture);
            var world = new World { Gravity = default };
            var peg = world.AddCircle(new(1.7f, -direction * (capsule ? .125f : .105f)), .07f, movingStop ? 1 : 0);
            var beam = capsule ? world.AddCapsule(new(-2, 0), new(2, 0), .06f, 1)
                : world.AddBox(default, new(4, .08f), 1);
            beam.IsBullet = movingStop;
            if (movingStop) beam.Velocity = peg.Velocity = new(.25f * hz, 0);
            beam.AngularVelocity = direction * quarters * MathF.PI / 2 * hz;
            world.Step(1f / hz);
            Assert.Equal(expected == 1, beam.MotionFraction == 1);
            Assert.True(Math.Abs(expected - beam.MotionFraction) < .003f, $"{line}: managed {beam.MotionFraction}");
            if (movingStop) Assert.Equal(beam.MotionFraction, peg.MotionFraction);
            rows++;
        }
        Assert.Equal(16, rows);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(240)]
    public void NextStepDeflectsBeamAwayFromWall(int nextRate)
    {
        var world = new World { Gravity = default };
        world.AddBox(new(1.96f, 0), new(.05f, 1.6f), 0);
        var beam = world.AddBox(default, new(4, .08f), 1);
        beam.Angle = -MathF.PI / 4;
        beam.AngularVelocity = 30 * MathF.PI;
        world.Step(1f / 60);
        Assert.InRange(beam.MotionFraction, .31f, .33f);
        float freeAngle = beam.Angle + beam.AngularVelocity / nextRate;
        world.Step(1f / nextRate);
        Assert.True(world.ContactCount > 0);
        Assert.True(beam.Position.X < -.01f);
        Assert.True(beam.Angle < freeAngle - .01f);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TurnHonorsContinuousSwitchFiltersAndSensors(bool enabled, bool filtered)
    {
        var world = new World { Gravity = default, EnableContinuous = enabled };
        world.AddCircle(new(1.7f, -.3f), .1f, 0, true);
        var wall = world.AddBox(new(1.96f, 0), new(.05f, 1.6f), 0);
        if (filtered) wall.Filter = new(2, 0);
        var beam = world.AddBox(default, new(4, .08f), 1);
        beam.Angle = -MathF.PI / 4;
        beam.AngularVelocity = MathF.PI * 30;
        world.Step(1f / 60);
        Assert.Equal(enabled && !filtered, beam.MotionFraction < 1);
    }
}
