using System.Numerics;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

internal sealed class CartRun
{
    internal static readonly float[] Flags = [10, 14, 19];
    internal Body Signal { get; }
    internal Body Chassis { get; }
    internal readonly Body[] Tires = new Body[2];
    private readonly WheelJoint[] axles = new WheelJoint[2];
    internal bool Started { get; private set; }

    internal CartRun(World world)
    {
        Signal = world.AddCircle(new(5, 3.2f), .7f, 0, isSensor: true);
        Signal.EnableSensorEvents = true;
        Chassis = world.AddBox(new(6.7f, 1.25f), new(3.3f, .55f), 3);
        for (int i = 0; i < Tires.Length; i++)
        {
            var tire = world.AddCircle(new(5.65f + 2.1f * i, .57f), .55f, .7f);
            Tires[i] = tire;
            tire.Friction = 1;
            axles[i] = world.AddWheel(Chassis, tire, tire.Position, Vector2.UnitY, 3, .45f, 4, (-.35f, .35f));
        }
    }

    internal void Start()
    {
        Started = true;
        foreach (var axle in axles) axle.MotorSpeed = -9;
    }
}
