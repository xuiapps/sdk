using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

internal sealed class FreightDock
{
    internal Body Carrier { get; }
    internal Body Parcel { get; }
    internal bool Running { get; private set; }
    internal int Stage { get; private set; }
    private readonly PogoJoint lift;
    private readonly MoverJoint travel;
    private readonly World world;

    internal FreightDock(World world)
    {
        this.world = world;
        var post = world.AddCircle(new(4,0),.1f,0);
        post.Filter = new(1,0);
        Carrier = world.AddBox(new(4,1),new(2.4f,.35f),2);
        Parcel = world.AddBox(new(4,1.8f),new(1.2f),.5f);
        lift = world.AddPogo(post,Carrier,post.Position,Carrier.Position,Vector2.UnitY,Vector2.UnitY,1,1.8f,.9f,3500,3500);
        travel = world.AddMover(post,Carrier,default,new(35,0));
        var stabilizer = world.AddMotor(post,Carrier,Carrier.Position,Carrier.Position);
        stabilizer.SetSpringDrive(0,5,.9f,0,180);
        var clamp = world.AddMotor(Carrier,Parcel,Parcel.Position,Parcel.Position);
        clamp.SetSpringDrive(5,4,.9f,80,30);
    }

    internal void Dispatch()
    {
        if (Running || Stage == 3) return;
        Running = true;
        if (Stage == 0) lift.RestLength = 5;
        if (Stage == 1) travel.SetDrive(new(6,0),new(35,0));
        if (Stage == 2) lift.RestLength = 1;
    }

    internal void Tick(float seconds)
    {
        if (!Running) return;
        if (Stage == 1)
        {
            float remaining = 18-Carrier.Position.X;
            travel.SetDrive(new(Math.Clamp(3*remaining,-6,6),0),new(35,0));
        }
        world.Step(seconds);
        bool arrived = Stage switch
        {
            0 => MathF.Abs(Carrier.Position.Y-5) < .16f && MathF.Abs(Carrier.Velocity.Y) < .15f,
            1 => MathF.Abs(Carrier.Position.X-18) < .045f && MathF.Abs(Carrier.Velocity.X) < .2f,
            _ => MathF.Abs(Carrier.Position.Y-1) < .16f && MathF.Abs(Carrier.Velocity.Y) < .15f
        };
        if (!arrived) return;
        travel.SetDrive(default,new(35,0));
        Stage++;
        Running = false;
    }
}
