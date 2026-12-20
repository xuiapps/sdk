using System.Runtime.InteropServices;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>One-finger orbit and two-finger pinch for a depth review.</summary>
public abstract class OrbitView : View
{
    protected virtual bool CanOrbit => true;
    protected virtual void OrbitChanged() => InvalidateRender();

    private int first = -1, second = -1;
    private Point a, b;
    public NFloat Zoom { get; private set; } = 1;
    public NFloat Yaw { get; private set; }
    public NFloat Pitch { get; private set; }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || !CanOrbit) return;
        var id = e.PointerId;
        var position = e.State.Position;
        if (e.Type == PointerEventType.Down)
        {
            if (first < 0) (first, a) = (id, position);
            else if (second < 0 && first != id) (second, b) = (id, position);
            else return;
            CapturePointer(id, PointerGestures.Drag);
        }
        else if (id == first || id == second)
        {
            if (e.Type == PointerEventType.Move)
            {
                if (second < 0)
                {
                    var delta = position - a;
                    Yaw = (Yaw + 180 * delta.X / NFloat.Max(1, Frame.Width)) % 360;
                    Pitch = NFloat.Clamp(Pitch + 180 * delta.Y / NFloat.Max(1, Frame.Height), -90, 90);
                    a = position;
                }
                else
                {
                    var before = (a - b).Magnitude;
                    if (id == first) a = position; else b = position;
                    if (before > 1) Zoom = NFloat.Clamp(Zoom * (a - b).Magnitude / before, 0.25f, 8);
                }
                OrbitChanged();
            }
            else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                if (id == first) (first, a) = (second, b);
                second = -1;
                if (e.Type != PointerEventType.LostCapture) ReleasePointer(id);
            }
        }
    }

    protected override void OnDeactivate()
    {
        int oldFirst = first, oldSecond = second;
        first = second = -1;
        if (oldFirst >= 0) ReleasePointer(oldFirst);
        if (oldSecond >= 0) ReleasePointer(oldSecond);
        base.OnDeactivate();
    }
}
