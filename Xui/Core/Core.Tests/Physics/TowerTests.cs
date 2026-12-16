using System.Globalization;
using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class TowerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LowStrikeTransfersMotionUpTheTower(bool plinthFirst)
    {
        const float tick = 1f / 240;
        var world = new World();
        world.AddBox(new(12, -.5f), new(30, 1), 0);
        void AddPlinth() => world.AddCapsule(new(9, .25f), new(15, .25f), .25f, 0);
        if (plinthFirst) AddPlinth();
        Body[] blocks = new Body[3];
        for (int i = 0; i < blocks.Length; i++)
            blocks[i] = world.AddBox(new(12, 1.1f + 1.2f * i), new(1.2f), .55f);
        if (!plinthFirst) AddPlinth();
        for (int i = 0; i < 120; i++) world.Step(tick);
        var stone = world.AddCircle(new(2, 2.4f), .32f, 1.6f);
        stone.Restitution = .45f;
        stone.Velocity = new(16, .2f);

        using var stream = typeof(TowerTests).Assembly.GetManifestResourceStream("Box2D.TowerReference")!;
        using var reader = new StreamReader(stream);
        using var trace = File.CreateText(Path.Combine(AppContext.BaseDirectory, plinthFirst ? "TowerComparison.txt" : "TowerComparison.PlinthLast.txt"));
        Span<ContactImpulse> impulses = stackalloc ContactImpulse[2];
        int step = 0;
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(' ');
            int checkpoint = int.Parse(fields[0], CultureInfo.InvariantCulture);
            while (step < checkpoint) { world.Step(tick); step++; }
            trace.Write(line);
            for (int i = 0; i < blocks.Length; i++)
            {
                var block = blocks[i];
                trace.Write(FormattableString.Invariant($" {block.Position.X:G9} {block.Position.Y:G9} {block.Angle:G9}"));
                var expected = new Vector2(Read(1), Read(2));
                float expectedAngle = Read(3);
                float Read(int field) => float.Parse(fields[3 * i + field], CultureInfo.InvariantCulture);
                // Allow for accumulated floating-point drift after the crate leaves the plinth.
                float positionTolerance = step <= 240 ? .0001f : .005f;
                float angleTolerance = step <= 240 ? .0002f : .02f;
                Assert.InRange(Vector2.Distance(block.Position, expected), 0, positionTolerance);
                float angleDifference = MathF.IEEERemainder(block.Angle - expectedAngle, MathF.Tau);
                Assert.InRange(MathF.Abs(angleDifference), 0, angleTolerance);
                if (step == 137 && i == 0) Assert.True(block.Position.X > 12.02f);
                if (step == 144) Assert.True(block.Angle > .005f && expectedAngle > .005f);
                Assert.True(float.IsFinite(block.Position.X + block.Position.Y + block.Angle));
            }
            if (step is >= 137 and <= 139)
            {
                int count = world.GetContactImpulses(stone, blocks[0], impulses);
                float actualImpulse = count == 0 ? 0 : impulses[0].NormalImpulse;
                float nativeImpulse = float.Parse(fields[11], CultureInfo.InvariantCulture);
                trace.Write(FormattableString.Invariant($" {count} {actualImpulse:G9}"));
                Assert.InRange(count, step == 137 ? 1 : 0, 1);
                if (count > 0) Assert.Equal(int.Parse(fields[10], CultureInfo.InvariantCulture), impulses[0].FeatureId);
                Assert.InRange(MathF.Abs(actualImpulse - nativeImpulse), 0, .001f);
                count = world.GetContactImpulses(blocks[0], blocks[1], impulses);
                Assert.Equal(int.Parse(fields[12], CultureInfo.InvariantCulture), count);
                for (int j = 0; j < count; j++)
                {
                    Assert.Equal(int.Parse(fields[13 + 2 * j], CultureInfo.InvariantCulture), impulses[j].FeatureId);
                    float nativeSupport = float.Parse(fields[14 + 2 * j], CultureInfo.InvariantCulture);
                    float difference = impulses[j].NormalImpulse - nativeSupport;
                    Assert.InRange(MathF.Abs(difference), 0, .001f);
                    trace.Write(FormattableString.Invariant($" {impulses[j].FeatureId} {impulses[j].NormalImpulse:G9} {difference:G9}"));
                }
            }
            trace.WriteLine();
        }
        Assert.Equal(1200, step);
    }
}
