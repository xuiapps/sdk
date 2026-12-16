using Xui.Physics.Box2D;
using Xunit;

namespace Xui.Core.Tests.Physics;

public class ContactWorkerTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ColorBarriersProduceTheSerialTrajectory(int threads)
    {
        using var pool = new ContactWorkers(threads);
        var serial = new World { EnableWideContacts = true };
        var parallel = new World { EnableWideContacts = true, Workers = pool };
        var a = Scene(serial); var b = Scene(parallel);
        int parallelStages = 0;
        for (int tick = 0; tick < 60; tick++)
        {
            serial.Step(1f / 120, 4);
            parallel.Step(1f / 120, 4);
            parallelStages += parallel.LastParallelStageCount;
            Assert.Equal(2,parallel.LastParallelBodyStageCount);
            for (int i = 0; i < a.Length; i++)
            {
                Assert.Equal(a[i].Position, b[i].Position);
                Assert.Equal(a[i].Velocity, b[i].Velocity);
                Assert.Equal(a[i].Angle, b[i].Angle);
                Assert.Equal(a[i].AngularVelocity, b[i].AngularVelocity);
            }
        }
        Assert.True(parallelStages > 0);
    }

    private static Body[] Scene(World world)
    {
        world.AddBox(new(0,-.5f), new(2000,1), 0);
        var bodies = new Body[513];
        for (int i = 0; i < bodies.Length; i++)
        {
            bodies[i] = i % 5 == 0 ? world.AddCircle(new(i, .5f), .5f, 1)
                : world.AddBox(new(i, .5f), new(.95f, 1), 1);
            bodies[i].Velocity = new((i % 3 - 1) * .1f, 0);
        }
        return bodies;
    }
}
