using Xui.Physics.Box2D;

namespace Xui.Tests.Memory;

public class BoxPhysicsAllocationTest
{
    private sealed class Counter : IPhysicsDebugDraw
    {
        public int Shapes, Contacts, BoundsCount;
        public void Shape(BodyId id, BodyType type, bool sensor, ReadOnlySpan<System.Numerics.Vector2> vertices, float radius) => Shapes++;
        public void Contact(System.Numerics.Vector2 p, System.Numerics.Vector2 n, float impulse) => Contacts++;
        public void Joint(System.Numerics.Vector2 a, System.Numerics.Vector2 b) { }
        public void Bounds(BodyId id, Aabb bounds) => BoundsCount++;
    }

    [Fact]
    public void CompoundFeetAndFourSubstepsReuseContactStorage()
    {
        var world = new World();
        world.AddBox(new(0,-.5f),new(20,1),0);
        var cart = world.AddCompound(new(0,1));
        world.AttachShape(cart,new([new(-1,0)],.4f),1);
        world.AttachShape(cart,new([new(1,0)],.4f),1);
        for (int i = 0; i < 250; i++) world.StepFrame(1f/60,4);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++) world.StepFrame(1f/60,4);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, bytes);
        Assert.Equal(2, world.ContactCount);
    }

    [Fact]
    public void WideStepAndGeometryTraversalReuseSteppingThreadStorage()
    {
        using var workers = new ContactWorkers(2);
        var world = new World { Workers = workers, EnableWideContacts = true, EnableEightLaneContacts = true };
        var draw = new Counter();
        world.AddBox(new(0,-.5f),new(900,1),0);
        for (int i = 0; i < 256; i++) world.AddBox(new(2*i-256,.5f),new(1),1);
        for (int i = 0; i < 150; i++)
        {
            world.Step(1f/120);
            world.Draw(draw);
        }
        draw.Shapes = draw.Contacts = draw.BoundsCount = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            world.Step(1f/120);
            world.Draw(draw);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(257*60, draw.Shapes);
        Assert.Equal(draw.Shapes, draw.BoundsCount);
        Assert.True(draw.Contacts >= 256*60);
    }

    [Fact]
    public void PassingThroughSensorReusesCrossingStorage()
    {
        var world = new World { Gravity = default };
        var sensor = world.AddBox(default, new(.1f, 2), 0, true);
        var ball = world.AddCircle(new(-2, 0), .1f, 1);
        sensor.EnableSensorSweeps = sensor.EnableSensorEvents = ball.EnableSensorEvents = true;
        long before = 0;
        int transitions = 0;
        for (int i = 0; i < 1100; i++)
        {
            if (i == 100) before = GC.GetAllocatedBytesForCurrentThread();
            ball.Velocity = new(i % 2 == 0 ? 4 : -4, 0);
            world.Step(1);
            transitions += world.SensorCrossings.Length;
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(2200, transitions);
    }

    [Fact]
    public void RepeatedDeparturesAndReturnsReuseSweepStorage()
    {
        var world = new World { Gravity = default };
        world.AddCircle(new(1.7f, -.105f), .07f, 0);
        var beam = world.AddBox(default, new(4, .08f), 1);
        int hits = 0;
        long before = 0;
        for (int i = 0; i < 1100; i++)
        {
            if (i == 100) before = GC.GetAllocatedBytesForCurrentThread();
            beam.Position = default;
            beam.Angle = 0;
            beam.Velocity = default;
            beam.AngularVelocity = MathF.Tau * 60;
            world.Step(1f / 60);
            if (beam.MotionFraction is > .4f and < .5f) hits++;
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1100, hits);
    }

    [Fact]
    public void TwoTurningBodiesReuseSweepStorage()
    {
        var world = new World { Gravity = default };
        var arm = world.AddBox(default, new(4,.08f), 1);
        var courier = world.AddBox(new(1.9f,.7f), new(.24f,.7f), 1);
        courier.IsBullet = true;
        void Sweep()
        {
            arm.Position = default;
            arm.Angle = -MathF.PI / 4;
            arm.AngularVelocity = 30 * MathF.PI;
            arm.Velocity = new(10.8f, 6);
            courier.Position = new(1.9f,.7f);
            courier.Angle = .1f;
            courier.Velocity = new(0, -84);
            courier.AngularVelocity = -66;
            world.Step(1f / 60);
        }
        for (int i = 0; i < 80; i++) Sweep();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) Sweep();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(arm.MotionFraction, .1f, .8f);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void MovingPairSweepsReuseCandidateStorage()
    {
        var world = new World { Gravity = default };
        var parcel = world.AddBox(default, new(.6f, .4f), 1);
        parcel.IsBullet = true;
        var target = world.AddCircle(default, .25f, 1);
        void Cross()
        {
            parcel.Position = new(-2, 0);
            target.Position = new(0, 3);
            parcel.Velocity = new(240, 0);
            target.Velocity = new(0, -360);
            world.Step(1f / 60);
        }
        for (int i = 0; i < 80; i++) Cross();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) Cross();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(parcel.MotionFraction, .3f, .49f);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void RepeatedRotatingImpactsReuseSweepStorage()
    {
        var world = new World { Gravity = default };
        world.AddBox(new(1.96f, 0), new(.05f, 1.6f), 0);
        var beam = world.AddBox(default, new(4, .08f), 1);
        void Turn()
        {
            beam.Angle = -MathF.PI / 4;
            beam.AngularVelocity = 30 * MathF.PI;
            world.Step(1f / 60);
        }
        for (int i = 0; i < 80; i++) Turn();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) Turn();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(beam.MotionFraction, .31f, .33f);
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void DrivenWheelWithTravelStopsReusesStorage()
    {
        var world = new World();
        var support = world.AddBox(default, new(1), 0);
        var wheel = world.AddCircle(default, .5f, 1);
        var axle = world.AddWheel(support, wheel, default, new(0, 1), 2, .5f, 4, (-.1f, .1f));
        void Step(int tick)
        {
            if (tick % 120 == 0) wheel.Velocity = new(0, 4);
            axle.MotorSpeed = tick % 240 < 120 ? 5 : -5;
            world.Step(1f / 60);
        }
        for (int i = 0; i < 480; i++) Step(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1200; i++) Step(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ReversingRailMotorReusesSolverStorage()
    {
        var world = new World { Gravity = default };
        var support = world.AddBox(default, new(1), 0);
        var gate = world.AddBox(default, new(1), 1);
        var motor = world.AddPrismatic(support, gate, default, new(0, 1), 0, 2, 20);
        void Step(int tick)
        {
            motor.MotorSpeed = tick % 240 < 120 ? 3 : -3;
            world.Step(1f / 60);
        }
        for (int i = 0; i < 480; i++) Step(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1200; i++) Step(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void SettledIslandsSkipTheSolverWithoutAllocating()
    {
        var world = new World();
        world.AddBox(new(0,-.5f), new(30,1), 0);
        for (int pile = 0; pile < 2; pile++)
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 4 - row; col++)
                    world.AddBox(new(8 * pile + col + .5f * row, .5f + row), new(.99f,1), 1);

        (TimeSpan Time, long Bytes) Measure()
        {
            for (int i = 0; i < 1000; i++) world.Step(1f / 240);
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) world.Step(1f / 240);
            return (System.Diagnostics.Stopwatch.GetElapsedTime(start), GC.GetAllocatedBytesForCurrentThread() - before);
        }
        var awake = Measure();
        Assert.Equal(18, world.AwakeBodyCount);
        world.EnableSleep = true;
        var asleep = Measure();
        Assert.Equal(0, world.AwakeBodyCount);
        Assert.Equal(0, asleep.Bytes);
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "IslandStepTime.txt"),
            $"2000 steps: 18 awake {awake.Time.TotalMilliseconds:F3} ms; 0 awake {asleep.Time.TotalMilliseconds:F3} ms");
    }

    [Fact]
    public void RepeatedFastStaticHitsReuseSweepStorage()
    {
        var world = new World { Gravity = default };
        world.AddBox(new(2, 0), new(.05f, 2), 0);
        var stone = world.AddCircle(default, .1f, 1);
        void Shoot()
        {
            stone.Position = default;
            stone.Velocity = new(600, 0);
            world.Step(1f / 60);
        }
        for (int i = 0; i < 32; i++) Shoot();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) Shoot();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(stone.Position.X, 1.879f, 1.881f);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void ConvexCastsReuseSimplexStorage()
    {
        System.Numerics.Vector2[] face = [new(0,0), new(1,0), new(1,2), new(0,2)];
        System.Numerics.Vector2[] edge = [new(-2,1), new(-2,1.3f)];
        var a = new ConvexProxy(face);
        var b = new ConvexProxy(edge, .2f);
        ConvexQuery.Cast(a, b, new(4,0));
        long before = GC.GetAllocatedBytesForCurrentThread();
        int hits = 0;
        for (int i = 0; i < 1000; i++)
            if (ConvexQuery.Cast(a, b, new(4,0)).Hit) hits++;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1000, hits);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void WorkshopReusesPolygonAndJointStorage()
    {
        var scene = new Xui.Apps.DemoApp.Pages.Archery.RangeGame(Xui.Apps.DemoApp.Pages.Archery.RangeLevel.Workshop);
        for (int i = 0; i < 1200; i++) scene.Step();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) scene.Step();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void RepeatedSensorCrossingsReuseEventStorage()
    {
        var world = new World();
        var sensor = world.AddCircle(default, 1, 0, isSensor: true);
        var visitor = world.AddBox(default, new(1), 0);
        sensor.EnableSensorEvents = visitor.EnableSensorEvents = true;
        void Simulate(int tick)
        {
            visitor.Position = new(tick % 4 < 2 ? 0 : 4, 0);
            world.Step(1f / 120);
        }
        for (int i = 0; i < 32; i++) Simulate(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int begins = 0, ends = 0;
        for (int i = 0; i < 1000; i++)
        {
            Simulate(i);
            begins += world.SensorBeginEvents.Length;
            ends += world.SensorEndEvents.Length;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(250, begins);
        Assert.Equal(250, ends);
    }

    [Fact]
    public void ClearingActiveBodiesReusesTeardownStorage()
    {
        var world = new World();
        world.AddBox(new(32, -.5f), new(66, 1), 0);
        var bodies = new Body[64];
        for (int i = 0; i < bodies.Length; i++)
            bodies[i] = world.AddCircle(new(i, .5f), .5f, 1);
        world.Step(1f / 240);
        world.RemoveBody(bodies[0]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i < bodies.Length; i++) world.RemoveBody(bodies[i]);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(1, world.BodyCount);
        Assert.Equal(0, world.ContactCount);
    }

    [Fact]
    public void RayQueriesAndFullRebuildsReuseStorage()
    {
        DynamicTree tree = new();
        for (int i = 0; i < 128; i++) tree.CreateProxy(new(new(i, 0), new(i + .5f, 1)));
        var ray = new Ray(new(-2, .5f), new(140, 0));
        tree.Rebuild();
        tree.CastRay(ray, out _, out _);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int hits = 0;
        for (int i = 0; i < 128; i++)
        {
            tree.Rebuild();
            if (tree.CastRay(ray, out _, out _).Hit) hits++;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(128, hits);
    }

    [Fact]
    public void SettledStackReusesAllStepStorage()
    {
        var world = new World();
        world.AddBox(new(0, -.5f), new(12, 1), 0);
        for (int i = 0; i < 6; i++)
            world.AddBox(new(0, i + .5f), new(1), 1);
        for (int i = 0; i < 600; i++) world.Step(1f / 120);
        Assert.True(world.ContactCount >= 6);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) world.Step(1f / 120);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.True(world.ContactCount >= 6);
    }
}
