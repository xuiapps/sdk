using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

internal sealed class ParcelRelay
{
    internal Body Parcel { get; private set; }
    internal const float SwingHalfAngle = MathF.PI / 3;
    internal bool SwingDock { get; private set; }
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
        if (dock == 2 && !SwingDock)
        {
            world.RemoveBody(Parcel);
            Parcel = world.AddBox(new(13,5), new(6.2f,.25f), 1);
            Parcel.IsBullet = true;
            SwingDock = true;
        }
        Route = new(0, SwingDock ? 4 : 3.2f);
        Start = new Vector2(SwingDock ? 16.55f : 16, 5) - Route * (SwingDock ? .5f : dock == 1 ? 1.25f : .75f);
        Parcel.Position = SwingDock ? new(13,5) : new(4,5);
        Parcel.Angle = SwingDock ? -SwingHalfAngle : 0;
        Parcel.AngularVelocity = 0;
        Courier.Position = Start;
        Parcel.Velocity = Courier.Velocity = default;
        Attempted = false;
    }

    internal void Dispatch(bool delayed)
    {
        Courier.Velocity = Route / RangeGame.Tick;
        if (delayed) world.Step(.5f * RangeGame.Tick);
        if (SwingDock) Parcel.AngularVelocity = 2 * SwingHalfAngle / RangeGame.Tick;
        else Parcel.Velocity = new(16 / RangeGame.Tick, 0);
        world.Step(RangeGame.Tick);
        Attempted = true;
    }
}
