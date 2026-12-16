using System.Numerics;
using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class WideContactTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void IndependentManifoldsMatchScalarOverTime(bool boxes, bool eight)
    {
        var scalar = new World();
        var wide = new World { EnableWideContacts = true, EnableEightLaneContacts = eight };
        var first = Scene(scalar, boxes);
        var second = Scene(wide, boxes);
        int batches = 0, wideBatches = 0;
        for (int tick = 0; tick < 240; tick++)
        {
            scalar.Step(1f / 120, 4);
            wide.Step(1f / 120, 4);
            batches += wide.LastWideBatchCount;
            wideBatches += wide.LastEightLaneBatchCount;
            for (int i = 0; i < first.Length; i++)
            {
                Assert.InRange(Vector2.Distance(first[i].Position, second[i].Position), 0, 1e-5f);
                Assert.InRange(Vector2.Distance(first[i].Velocity, second[i].Velocity), 0, 1e-5f);
                Assert.InRange(MathF.Abs(first[i].Angle - second[i].Angle), 0, 1e-5f);
                Assert.InRange(MathF.Abs(first[i].AngularVelocity - second[i].AngularVelocity), 0, 1e-5f);
            }
        }
        Assert.Equal(eight && System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated, wideBatches > 0);
        if (Vector.IsHardwareAccelerated) Assert.True(batches > 0);
    }

    private static Body[] Scene(World world, bool boxes)
    {
        world.AddBox(new(0, -.5f), new(100, 1), 0);
        var bodies = new Body[17];
        for (int i = 0; i < bodies.Length; i++)
        {
            var p = new Vector2(i * 2, .5f + .01f * (i % 3));
            bodies[i] = boxes ? world.AddBox(p, new(1), 1) : world.AddCircle(p, .5f, 1);
            bodies[i].Velocity = new((i % 3 - 1) * .2f, -.4f);
        }
        return bodies;
    }
}
