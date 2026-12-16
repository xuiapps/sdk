using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

internal sealed class CartRun
{
    internal static readonly float[] Flags = [10, 14, 19];
    internal Body Signal { get; }
    internal Body Trolley { get; }
    internal DistanceJoint Hoist { get; }
    internal Body Cargo { get; }
    internal Body Latch { get; }
    internal Body Barrier { get; }
    internal static readonly Vector2 BarrierAnchor = new(10, 1.65f);
    private readonly RevoluteJoint hinge;
    private readonly ShapeId bumper;
    private readonly Body checkpoint;
    private readonly ShapeId scanner;
    internal Body? ReleasedBumper { get; private set; }
    internal Body Chassis { get; }
    internal readonly Body[] Tires = new Body[2];
    private readonly WheelJoint[] axles = new WheelJoint[2];
    internal bool Started { get; private set; }

    internal CartRun(World world)
    {
        Signal = world.AddCircle(new(5, 3.2f), .7f, 0, isSensor: true);
        Signal.EnableSensorEvents = true;
        var post = world.AddCircle(BarrierAnchor, .1f, 0);
        post.Filter = new(1, 0);
        Barrier = world.AddBox(BarrierAnchor + new Vector2(1.25f, 0), new(2.5f, .12f), .8f);
        hinge = world.AddRevolute(post, Barrier, BarrierAnchor, 24, (0, 1.45f));
        Trolley = world.AddKinematicCircle(new(17, 5), .1f);
        Cargo = world.AddRoundedHull(new(17, 1.15f),
            [new(-.34f,-.34f), new(.34f,-.34f), new(.34f,.34f), new(-.34f,.34f)], .11f, 1);
        Latch = world.AddBox(Cargo.Position + new Vector2(.46f, 0), new(.16f, .32f), .08f);
        world.AddWeld(Cargo, Latch, Cargo.Position + new Vector2(.42f, 0));
        Hoist = world.AddDistance(Trolley, Cargo, Trolley.Position, Cargo.Position + new Vector2(0, .45f),
            3.4f, limits: (1, 3.4f), maxMotorForce: 22);
        Chassis = world.AddCompound(new(6.7f, 1.25f));
        world.AttachShape(Chassis,new([new(-1.65f,-.275f),new(1.65f,-.275f),new(1.65f,.275f),new(-1.65f,.275f)]),3/(3.3f*.55f));
        bumper = world.AttachShape(Chassis,new([new(1.65f,0)],.17f),1);
        scanner = world.AttachShape(Chassis,new([new(1.65f,.25f)],.3f),0,true);
        checkpoint = world.AddBox(new(13.5f,1.5f),new(.12f,4),0,true);
        checkpoint.EnableSensorEvents = true;
        for (int i = 0; i < Tires.Length; i++)
        {
            var tire = world.AddCircle(new(5.65f + 2.1f * i, .57f), .55f, .7f);
            Tires[i] = tire;
            tire.Friction = 1;
            axles[i] = world.AddWheel(Chassis, tire, tire.Position, Vector2.UnitY, 3, .45f, 4, (-.35f, .35f));
        }
    }

    internal void CheckBumper(World world)
    {
        if (ReleasedBumper != null) return;
        foreach (var hit in world.SensorBeginEvents)
        {
            if (hit.SensorShape != scanner || hit.Visitor != checkpoint) continue;
            var center = Chassis.Origin + Vector2.Transform(new Vector2(1.65f,0), Matrix3x2.CreateRotation(Chassis.Angle));
            world.RemoveShape(bumper);
            ReleasedBumper = world.AddCircle(center,.17f,.09f);
            ReleasedBumper.Velocity = Chassis.Velocity + new Vector2(2,2);
            return;
        }
    }

    internal void AdvanceTrolley(float step)
    {
        if (!Started || Hoist.Length > 1.05f)
        {
            Trolley.Velocity = default;
            return;
        }
        var target = Trolley.Position;
        target.X = MathF.Min(19, target.X + step);
        Trolley.SetTargetTransform(target, 0, step);
    }

    internal void Start()
    {
        Started = true;
        hinge.MotorSpeed = 3;
        Hoist.MotorSpeed = -2;
        foreach (var axle in axles) axle.MotorSpeed = -9;
    }
}
