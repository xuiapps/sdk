using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

public sealed class ForkliftYard
{
    internal Body Truck { get; }
    internal Body Fork { get; }
    internal Body Load { get; }
    internal Body[] Wheels { get; } = new Body[2];
    private readonly WheelJoint[] axles = new WheelJoint[2];
    private readonly PrismaticJoint lift;
    private readonly World world;
    private float parked;
    private float idle;
    internal bool InMotion => !Delivered && !Lost && idle < .8f;
    public float LiftInput => lift.MotorSpeed;
    public float ForkHeight => lift.Translation;
    public bool Delivered => parked >= .5f;
    public float TruckX => Truck.Position.X;
    public float LoadX => Load.Position.X;
    public int Direction { get; private set; }
    public bool Lost { get; private set; }

    internal ForkliftYard(World world)
    {
        this.world = world;
        world.AddHull(default, [new(8, 0), new(14, 0), new(14, 1.2f)], 0).Friction = 1;
        world.AddBox(new(18.5f,.6f), new(9,1.2f), 0).Friction = 1;
        Truck = world.AddBox(new(4,1.05f), new(2.5f,.65f), 8);
        for (int i = 0; i < Wheels.Length; i++)
        {
            var wheel = world.AddCircle(new(3.2f + 1.6f*i,.45f), .45f, .8f);
            wheel.Friction = 1.3f;
            Wheels[i] = wheel;
            axles[i] = world.AddWheel(Truck, wheel, wheel.Position, Vector2.UnitY, 5, .85f, 9, (-.25f,.25f));
        }
        Fork = world.AddBox(new(6.1f,.58f), new(1.7f,.17f), .65f);
        Fork.Friction = 1.4f;
        lift = world.AddPrismatic(Truck, Fork, Fork.Position, Vector2.UnitY, 0, 1.15f, 400);
        Load = world.AddBox(new(6.12f,1.18f), new(.96f,.96f), .75f);
        Load.Friction = 1.4f;
    }

    public void Drive(int direction)
    {
        idle = 0;
        Direction = Math.Clamp(direction,-1,1);
        foreach (var axle in axles) axle.MotorSpeed = -5 * Direction;
    }

    public void SetLift(float input)
    {
        idle = 0;
        lift.MotorSpeed = Math.Clamp(input, -1, 1);
    }

    internal void Step()
    {
        if (!InMotion) return;
        world.Step(RangeGame.Tick, 4);
        var relative = Vector2.Transform(Load.Position - Fork.Position, Matrix3x2.CreateRotation(-Fork.Angle));
        bool supported = MathF.Abs(relative.X) < 1 && relative.Y is > .48f and < .72f;
        Lost = relative.Y < -.45f || MathF.Abs(relative.X) > 2 || TruckX is < 1 or > 21;
        bool atBay = LoadX is >= 17 and <= 21 && Direction == 0 && lift.MotorSpeed <= 0 && lift.Translation < .1f;
        bool atLiftLimit = LiftInput == 0 || (LiftInput > 0 ? lift.Translation > 1.1f : lift.Translation < .05f);
        bool still = Direction == 0 && atLiftLimit && Truck.Velocity.LengthSquared() < .001f &&
            Load.Velocity.LengthSquared() < .001f && MathF.Abs(Load.AngularVelocity) < .02f;
        idle = still ? idle + RangeGame.Tick : 0;
        parked = supported && atBay && Load.Velocity.LengthSquared() < .02f ? parked + RangeGame.Tick : 0;
    }
}
