using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

internal sealed class ParcelRelay
{
    internal Body Parcel { get; }
    internal Body Courier { get; }
    internal Vector2 Start { get; private set; }
    internal Vector2 Route { get; private set; }
    internal bool Attempted { get; private set; }
    internal bool Delivered => Attempted && Parcel.MotionFraction < 1;
    private readonly World world;

    internal ParcelRelay(World world)
    {
        this.world = world;
        Parcel = world.AddBox(new(4,5), new(.8f,.65f), 1);
        Parcel.IsBullet = true;
        Courier = world.AddBox(new(16,3), new(1.2f,.8f), 2);
        Prepare(0);
    }

    internal void Prepare(int dock)
    {
        Route = new(0, dock == 2 ? -3.2f : 3.2f);
        Start = new Vector2(16,5) - Route * (dock == 1 ? 1.25f : .75f);
        Parcel.Position = new(4,5);
        Courier.Position = Start;
        Parcel.Velocity = Courier.Velocity = default;
        Attempted = false;
    }

    internal void Dispatch(bool delayed)
    {
        Courier.Velocity = Route / RangeGame.Tick;
        if (delayed) world.Step(.5f * RangeGame.Tick);
        Parcel.Velocity = new(16 / RangeGame.Tick, 0);
        world.Step(RangeGame.Tick);
        Attempted = true;
    }
}
