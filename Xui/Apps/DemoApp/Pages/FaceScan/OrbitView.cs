using System.Runtime.InteropServices;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>One-finger orbit and two-finger pinch for a depth review.</summary>
public abstract class OrbitView : View
{
    protected virtual bool CanOrbit => true;
    protected virtual bool InertialOrbit => false;
    private Vector motion, velocity;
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
            motion = velocity = default;
            CapturePointer(id, PointerGestures.Drag);
        }
        else if (id == first || id == second)
        {
            if (e.Type == PointerEventType.Move)
            {
                if (second < 0)
                {
                    var delta = position - a;
                    var angles = new Vector(180 * delta.X / NFloat.Max(1, Frame.Width),
                        180 * delta.Y / NFloat.Max(1, Frame.Height));
                    Rotate(angles);
                    if (InertialOrbit)
                    {
                        motion += angles;
                        RequestAnimationFrame();
                    }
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
                if (e.Type != PointerEventType.Up) motion = velocity = default;
                if (id == first) (first, a) = (second, b);
                second = -1;
                if (e.Type != PointerEventType.LostCapture) ReleasePointer(id);
            }
        }
    }

    private void Rotate(Vector delta)
    {
        Yaw = (Yaw + delta.X) % 360;
        Pitch = NFloat.Clamp(Pitch + delta.Y, -90, 90);
    }

    protected override void AnimateCore(TimeSpan previousTime, TimeSpan currentTime)
    {
        base.AnimateCore(previousTime, currentTime);
        if (!InertialOrbit || (motion == default && velocity == default)) return;
        var dt = NFloat.Clamp((NFloat)(currentTime - previousTime).TotalSeconds, .001f, .05f);
        // Accumulate all drag events delivered in one display frame.
        // Holding still before lifting a finger brakes the spin.
        if (first >= 0 || motion != default)
        {
            var blend = 1 - NFloat.Exp(-32 * dt);
            velocity += (motion / dt - velocity) * blend;
            if (velocity.Magnitude > 420) velocity *= 420 / velocity.Magnitude;
            motion = default;
        }
        else
        {
            var decay = NFloat.Exp(-4 * dt);
            Rotate(velocity * ((1 - decay) / 4));
            velocity *= decay;
            OrbitChanged();
        }
        if (velocity.Magnitude < 1) velocity = default;
        else RequestAnimationFrame();
    }

    protected override void OnDeactivate()
    {
        motion = velocity = default;
        int oldFirst = first, oldSecond = second;
        first = second = -1;
        if (oldFirst >= 0) ReleasePointer(oldFirst);
        if (oldSecond >= 0) ReleasePointer(oldSecond);
        base.OnDeactivate();
    }
}
