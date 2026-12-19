using System.Globalization;
using Xui.Core.Actual;
using Xui.Core.Animation;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Pages.Gestures.Widgets;

/// <summary>A horizontal temperature ruler that settles in half-degree increments.</summary>
public class TemperatureDial : View
{
    public NFloat Temperature { get; private set; } = 21;
    protected virtual int Minimum => 16;
    protected virtual int Maximum => 30;
    protected virtual bool Elastic => false;
    protected NFloat RulerPosition => Temperature + stretch;
    private NFloat stretch, rebound;
    protected virtual void OnAdjustmentStarted() { }
    protected virtual void OnAdjustmentSettled(bool commit) { }
    private bool commitOnSettle;
    protected virtual void OnTemperatureChanged() { }

    protected void ResetTemperature(NFloat value)
    {
        settling = false;
        coast = null;
        releaseVelocity = null;
        velocity = stretch = rebound = 0;
        SetTemperature(value, false);
    }

    private int pointer = -1;
    private NFloat startX, startValue, from, target;
    private bool settling;
    private TimeSpan? animationStart;
    private TimeSpan? sampleTime;
    private NFloat sampleValue, velocity;
    private NFloat? releaseVelocity;
    private ExponentialDecayCurve? coast;
    private string reading = "21.0°";
    private IHapticFeedback? haptics;
    private bool feedbackOnSettle;
    public TemperatureDial() => Id = "TemperatureDial";
    private void SetTemperature(NFloat value, bool tickCrossings = true)
    {
        var previous = Temperature;
        Temperature = NFloat.Clamp(value, Minimum, Maximum);
        if (Temperature != previous) OnTemperatureChanged();
        feedbackOnSettle |= Temperature != previous;
        if (tickCrossings)
        {
            // Include the line we arrive at, but not the line we leave. Using
            // floor upwards and ceiling downwards keeps feedback on the ruler marks.
            var ticks = Temperature > previous
                ? (int)(NFloat.Floor(Temperature * 2) - NFloat.Floor(previous * 2))
                : (int)(NFloat.Ceiling(previous * 2) - NFloat.Ceiling(Temperature * 2));
            for (; ticks > 0; ticks--)
                haptics?.Play(HapticEffect.Tick);
        }
        reading = ((double)Temperature).ToString("0.0", CultureInfo.InvariantCulture) + "°";
        InvalidateRender();
    }
    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (Elastic && phase == EventPhase.Tunnel && e.Type == PointerEventType.Down)
            e.PushPotentialGesture(this, PointerGestures.DragHorizontalTentative);
        if (phase != EventPhase.Bubble) return;
        if (e.Type == PointerEventType.Down && pointer == -1)
        {
            commitOnSettle = false;
            OnAdjustmentStarted();
            stretch = rebound = 0;
            pointer = e.PointerId; startX = e.State.Position.X; startValue = Temperature; settling = false;
            coast = null; releaseVelocity = null; velocity = 0; sampleValue = Temperature; sampleTime = null;
            haptics = GetService(typeof(IHapticFeedback)) as IHapticFeedback;
            feedbackOnSettle = Temperature * 2 != NFloat.Round(Temperature * 2);
            haptics?.Prepare(HapticEffect.Tick);
            CapturePointer(pointer, PointerGestures.DragHorizontalTentative);
            RequestAnimationFrame();
        }
        else if (pointer == e.PointerId)
        {
            if (e.Type == PointerEventType.Move)
            {
                var dx = e.State.Position.X - startX;
                if (Elastic && NFloat.Abs(dx) < 6 && Temperature == startValue) return;
                if (NFloat.Abs(dx) > (Elastic ? 6 : 20)) CapturePointer(pointer, PointerGestures.Drag);
                var value = startValue - dx / 32;
                SetTemperature(value);
                if (Elastic) stretch = (value-Temperature) / (3 + NFloat.Abs(value-Temperature));
            }
            else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                commitOnSettle = e.Type == PointerEventType.Up && Temperature != startValue;
                var id = pointer; pointer = -1;
                if (stretch == 0 && e.Type == PointerEventType.Up && NFloat.Abs(velocity) > 0.5f)
                {
                    releaseVelocity = velocity; RequestAnimationFrame();
                }
                else BeginSnap();
                if (e.Type != PointerEventType.LostCapture) ReleasePointer(id);
            }
        }
    }
    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        if (pointer != -1)
        {
            // Sample motion with the frame clock: deterministic in tests and independent
            // of how many native move events arrive within a display frame.
            var dt = (NFloat)(current - (sampleTime ?? previous)).TotalSeconds;
            if (dt > 0)
            {
                var sample = NFloat.Clamp((Temperature - sampleValue) / dt, -24, 24);
                var weight = 1 - NFloat.Exp(-dt / 0.04f);
                velocity += (sample - velocity) * weight;
                sampleValue = Temperature;
            }
            sampleTime = current;
            RequestAnimationFrame();
            return;
        }
        // Spring only the ruler. The actual setpoint always stays within bounds.
        if (stretch != 0 || rebound != 0)
        {
            var dt = NFloat.Clamp((NFloat)(current-previous).TotalSeconds, 0, .04f);
            var decay = NFloat.Exp(-12 * dt);
            var cos = NFloat.Cos(20 * dt);
            var sin = NFloat.Sin(20 * dt);
            (stretch, rebound) = (decay * (stretch*cos + rebound*sin), decay * (rebound*cos - stretch*sin));
            if (NFloat.Abs(stretch) + NFloat.Abs(rebound) < .003f) stretch = rebound = 0;
            InvalidateRender();
            RequestAnimationFrame();
        }
        if (releaseVelocity is { } released)
        {
            coast = new ExponentialDecayCurve(current, Temperature, released, ExponentialDecayCurve.Fast, 0.15);
            releaseVelocity = null;
        }
        if (coast is { } curve)
        {
            var value = curve[current];
            SetTemperature(value);
            if (current >= curve.EndTime || value <= Minimum || value >= Maximum)
            {
                if (Elastic && (value <= Minimum || value >= Maximum))
                    rebound = value <= Minimum ? -1 : 1;
                coast = null; BeginSnap();
            }
            else { RequestAnimationFrame(); return; }
        }
        if (!settling) return;
        animationStart ??= current;
        var t = NFloat.Clamp((NFloat)(current - animationStart.Value).TotalSeconds / 0.25f, 0, 1);
        // Snapping produces one arrival tick at completion, not another crossing
        // tick as floating-point interpolation reaches the target line.
        SetTemperature(t == 1 ? target : from + (target - from) * Easing.EaseInOutCubic(t), tickCrossings: false);
        if (t == 1)
        {
            settling = false;
            if (feedbackOnSettle) haptics?.Play(HapticEffect.Tick);
            feedbackOnSettle = false;
            OnAdjustmentSettled(commitOnSettle && Temperature != startValue);
        }
        else RequestAnimationFrame();
    }
    private void BeginSnap()
    {
        from = Temperature; target = NFloat.Round(Temperature * 2) / 2;
        settling = true; animationStart = null; RequestAnimationFrame();
    }
    protected override void OnDeactivate()
    {
        var id = pointer; pointer = -1; settling = false;
        coast = null; releaseVelocity = null; velocity = 0;
        stretch = rebound = 0;
        haptics = null;
        feedbackOnSettle = false;
        if (id != -1) ReleasePointer(id);
        base.OnDeactivate();
    }
    protected override void RenderCore(IContext ctx)
    {
        InputDrawing.Panel(ctx, Frame, new Color(0xF4F0E9FF)); InputDrawing.Clip(ctx, Frame);
        var center = Frame.Center.X;
        InputDrawing.Text(ctx, "LIVING ROOM", (center, Frame.Y + 35), 10, Muted, true, TextAlign.Center);
        InputDrawing.Text(ctx, reading, (center, Frame.Y + 104), 64, Ink, true, TextAlign.Center);
        InputDrawing.Text(ctx, Temperature < 20 ? "Fresh & cool" : Temperature > 24 ? "Warm & cozy" : "Comfort, found.",
            (center, Frame.Y + 157), 14, Teal, align: TextAlign.Center);
        var rulerY = Frame.Y + Frame.Height * 0.68f;
        for (var half = 32; half <= 60; half++)
        {
            var value = (NFloat)half / 2;
            var x = center + (value - Temperature) * 32;
            if (x < Frame.X || x > Frame.Right) continue;
            InputDrawing.Line(ctx, (x, rulerY), (x, rulerY + (half % 2 == 0 ? 26 : 14)), new Color(0xAAA69FFF), 2);
            if (half % 4 == 0)
                InputDrawing.Text(ctx, (half / 2).ToString(CultureInfo.InvariantCulture), (x, rulerY + 45), 12, Muted, align: TextAlign.Center);
        }
        InputDrawing.Line(ctx, (center, rulerY - 9), (center, rulerY + 30), Teal, 3);
        InputDrawing.Text(ctx, "←  SLIDE TO ADJUST  →", (center, Frame.Bottom - 24), 10, Muted, align: TextAlign.Center);
    }
}
