using Xui.Core.Abstract.Events;
using Xui.Core.Math2D;
using Xui.Core.UI.Input;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Core.UI.Tests;

public class PointerPressureTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(.75)]
    public void MousePressureReachesCapturedViewWithoutMovementAndSurvivesPositionMapping(double pressure)
    {
        var view = new Probe();
        var router = new EventRouter(view);
        var down = new MouseDownEventRef { Position = (5, 5), Button = MouseButton.Left };
        router.Dispatch(ref down);
        Assert.False(view.State.HasPressure); // A synthesized mouse button value is not a force measurement.
        router.CapturePointer(view, 0, PointerGestures.Drag);

        var move = new MouseMoveEventRef { Position = (5, 5), HasPressure = true, Pressure = (NFloat)pressure };
        router.Dispatch(ref move);
        Assert.True(view.State.HasPressure);
        Assert.Equal((NFloat)pressure, view.State.Pressure);
        Assert.Equal(PointerType.Mouse, view.State.PointerType);

        move.Position = (200, 200); // Capture must continue outside the hit area.
        router.Dispatch(ref move);
        Assert.True(view.State.HasPressure);
        Assert.Equal((NFloat)pressure, view.State.WithPosition((20, 20)).Pressure);
        Assert.True(view.State.WithPosition((20, 20)).HasPressure);
        Assert.Equal(move.Position, view.State.Position);

        var up = new MouseUpEventRef { Position = move.Position, Button = MouseButton.Left, HasPressure = true };
        router.Dispatch(ref up);
        Assert.True(view.State.HasPressure);
        Assert.Equal((NFloat)0, view.State.Pressure);
    }

    private sealed class Probe : View
    {
        public PointerState State;
        public override bool HitTest(Point point) => new Rect(0, 0, 10, 10).Contains(point);
        public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
        {
            if (phase == EventPhase.Bubble) State = e.State;
        }
    }
}
