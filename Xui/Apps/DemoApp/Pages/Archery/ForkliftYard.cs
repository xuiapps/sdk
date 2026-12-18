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
    private float tugTravel;
    public bool RanRed { get; private set; }
    public bool ClearToPass => Job.StopX == null || tugTravel >= 3;
    internal float TugX => Job.StopX.GetValueOrDefault() + (Job.Reverse ? -1 : 1) * (1.45f + tugTravel);
    internal bool TugMoving => tugTravel > 0 && TugX is > -2 and < 26;
    internal bool InMotion => !Delivered && !Lost && (idle < .8f || TugMoving);
    // Measure clearance from the leading end, including the projecting forks.
    private float Clearance => Job.Reverse ? TruckX - 1.25f - Job.StopX.GetValueOrDefault()
        : Job.StopX.GetValueOrDefault() - Fork.Position.X - .85f;
    internal bool AtStop => !ClearToPass && Clearance is >= 0 and <= 2;
    internal bool LowerToPass => Job.Level == RangeLevel.LastTrain && ForkHeight > .1f;
    public float LiftInput => lift.MotorSpeed;
    public float ForkHeight => lift.Translation;
    public bool Delivered => parked >= .5f;
    public float TruckX => Truck.Position.X;
    public float LoadX => Load.Position.X;
    public int Direction { get; private set; }
    public bool Scanned { get; private set; }
    public bool Lost { get; private set; }

    internal int Shift { get; }
    internal DeliveryJob Job => DeliveryJob.Shifts[Shift];

    internal ForkliftYard(World world, int shift)
    {
        Shift = shift;
        var job = Job;
        float start = job.Spawn, deck = job.HeightAt(start);
        this.world = world;
        for (int i = 1; i < job.Terrain.Length; i++)
        {
            var a = job.Terrain[i-1];
            var b = job.Terrain[i];
            // Extend below the floor so even the first segment has four distinct corners.
            world.AddHull(default, [new(a.X,-1), new(b.X,-1), b, a], 0).Friction = 1;
        }
        Truck = world.AddBox(new(start,deck+1.05f), new(2.5f,.65f), 8);
        for (int i = 0; i < Wheels.Length; i++)
        {
            var wheel = world.AddCircle(new(start-.8f + 1.6f*i,deck+.45f), .45f, .8f);
            wheel.Friction = 1.3f;
            Wheels[i] = wheel;
            axles[i] = world.AddWheel(Truck, wheel, wheel.Position, Vector2.UnitY, 5, .85f, 9, (-.25f,.25f));
        }
        Fork = world.AddBox(new(start+2.1f,deck+.58f), new(1.7f,.17f), .65f);
        Fork.Friction = 1.4f;
        lift = world.AddPrismatic(Truck, Fork, Fork.Position, Vector2.UnitY, 0, 1.15f, 400);
        Load = world.AddBox(new(start+2.12f,deck+1.18f), new(.96f,.96f), job.Mass);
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
        if (!ClearToPass && Clearance < 0)
        {
            RanRed = Lost = true;
            return;
        }
        if (TugMoving || (AtStop && !LowerToPass && Direction == 0 && MathF.Abs(Truck.Velocity.X) < .15f))
            tugTravel += 3 * RangeGame.Tick;

        if (Job.NeedsScan && supported && ForkHeight > .7f && MathF.Abs(LoadX - Job.ScannerX) < .6f)
            Scanned = true;
        bool atBay = ClearToPass && (!Job.NeedsScan || Scanned) && LoadX >= Job.BayLeft && LoadX <= Job.BayRight && Direction == 0 &&
            (Job.HighShelf ? lift.Translation > 1f : lift.Translation < .1f);
        bool atLiftLimit = LiftInput == 0 || (LiftInput > 0 ? lift.Translation > 1.1f : lift.Translation < .05f);
        bool still = Direction == 0 && atLiftLimit && Truck.Velocity.LengthSquared() < .001f &&
            Load.Velocity.LengthSquared() < .001f && MathF.Abs(Load.AngularVelocity) < .02f;
        idle = still ? idle + RangeGame.Tick : 0;
        parked = supported && atBay && Load.Velocity.LengthSquared() < .02f ? parked + RangeGame.Tick : 0;
    }
}
