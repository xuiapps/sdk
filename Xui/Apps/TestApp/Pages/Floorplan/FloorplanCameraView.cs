using Xui.Core.Abstract.Events;
using Xui.Core.Animation;
using Xui.Core.Canvas;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.DevKit.UI.Mobile.Navigation;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.TestApp.Pages.Floorplan;

/// <summary>Shared floorplan camera, gestures, inertia, and navigation-aware invalidation.</summary>
public abstract partial class FloorplanCameraView : View
{
    private IExampleSettings? settings;
    /// <summary>The shared preference is read directly; no copied rendering setting.</summary>
    public bool UseSymbols => settings?.UseFloorplanSymbols ?? true;
    private Size viewport;
    private Vector pan;
    private NFloat scale;
    private NFloat zoomMultiplier = 1;
    private int first = -1, second = -1;
    private Point firstPosition, secondPosition;
    private Point lastPointerPosition;
    private bool hasPointerPosition;
    private NFloat markerOpacity = 1, markerFrom = 1, markerTarget = 1;
    private NFloat fadeElapsed;
    private bool pendingRender;
    protected bool IsNavigating => this.TryFindParent<NavigationView>(out var navigation) && navigation.IsTransitioning;

    protected FloorplanCameraView() { Id = "Floorplan.Map"; }
    public NFloat ZoomPercent => viewport.Width > 0 ? scale * 1000 / viewport.Width * 100 : 0;
    private NFloat DetailZoom => ZoomPercent / zoomMultiplier;
    public int DetailLevel => DetailZoom <= 125 ? 0 : DetailZoom < 220 ? 1 : DetailZoom < 400 ? 2 : 3;
    public NFloat MarkerOpacity => markerOpacity;
    public Rect VisibleWorld => new(-pan.X / scale, 120 - pan.Y / scale, viewport.Width / scale, viewport.Height / scale);
    private NFloat MinScale => (NFloat).8 * NFloat.Min(viewport.Width / 1000, viewport.Height / 760);
    private NFloat MaxScale => NFloat.Max(MinScale, 5 * zoomMultiplier * viewport.Width / 1000);

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var old = viewport;
        var multiplier = GetService(typeof(IDeviceInfo)) is IDeviceInfo { FormFactor: DeviceFormFactor.Mobile } ? (NFloat)2 : 1;
        if (old.Width == rect.Width && old.Height == rect.Height && zoomMultiplier == multiplier)
            return;
        zoomMultiplier = multiplier;
        viewport = (rect.Width, rect.Height);
        if (old.Width <= 0 || old.Height <= 0 || scale <= 0)
            Fit();
        else
        {
            var center = (new Vector(old.Width / 2, old.Height / 2) - pan) / scale;
            scale = NFloat.Clamp(scale * viewport.Width / old.Width, MinScale, MaxScale);
            pan = new Vector(viewport.Width / 2, viewport.Height / 2) - center * scale;
            Changed();
        }
    }

    public void Fit()
    {
        if (viewport.Width <= 0 || viewport.Height <= 0)
            return;
        StopMotion();
        scale = MinScale;
        pan = ((viewport.Width - 1000 * scale) / 2, (viewport.Height - 760 * scale) / 2);
        Changed();
        KeepFrames();
    }

    /// <summary>Zoom about a point in the same parent coordinates as Frame.</summary>
    public void ZoomAt(Point point, NFloat factor)
    {
        if (scale <= 0 || factor <= 0 || !NFloat.IsFinite(factor))
            return;
        var anchor = point - new Point(Frame.X, Frame.Y);
        var next = NFloat.Clamp(scale * factor, MinScale, MaxScale);
        pan = anchor - (anchor - pan) * (next / scale);
        scale = next;
        Changed();
    }

    private void Changed()
    {
        pan = (ClampAxis(pan.X, 1000 * scale, viewport.Width), ClampAxis(pan.Y, 760 * scale, viewport.Height));
        var target = DetailZoom <= 160 ? (NFloat)1 : 0;
        if (target != markerTarget)
        {
            markerFrom = markerOpacity;
            markerTarget = target;
            fadeElapsed = 0;
            RequestAnimationFrame();
        }
        InvalidateMap();
    }

    private void InvalidateMap()
    {
        if (IsNavigating)
        {
            pendingRender = true;
            RequestAnimationFrame();
        }
        else
            InvalidateRender();
    }

    private static NFloat ClampAxis(NFloat offset, NFloat extent, NFloat available) => extent <= available
        ? (available - extent) / 2
        : NFloat.Clamp(offset, available - extent - available * (NFloat).1, available * (NFloat).1);

    public override void OnScrollWheel(ref ScrollWheelEventRef e)
    {
        if (first != -1) { e.Handled = true; return; }
        if (e.IsPrecise)
        {
            // Native momentum is already decelerated. Apply both axes directly,
            // without starting the touch or mouse-wheel camera's extra coast.
            StopMotion();
            pan += e.Delta;
            Changed();
            KeepFrames();
            e.Handled = true;
            return;
        }

        // Wheel events retain root coordinates; pointer dispatch already maps into this view.
        var anchor = e.HasPosition ? GlobalToLocal(e.Position) : hasPointerPosition ? lastPointerPosition : Frame.Center;
        WheelZoom(anchor, NFloat.Clamp(e.Delta.Y * (NFloat).002, -20, 20));
        e.Handled = true;
    }

    public override void OnZoom(ref ZoomEventRef e)
    {
        e.Handled = true;
        if (first != -1) return;
        StopMotion();
        var anchor = e.HasPosition ? GlobalToLocal(e.Position) : hasPointerPosition ? lastPointerPosition : Frame.Center;
        if ((e.Phase & ScrollPhase.Cancelled) == 0)
            ZoomAt(anchor, e.ScaleFactor);
        KeepFrames();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble)
            return;
        if (e.Type is PointerEventType.Move or PointerEventType.Enter or PointerEventType.Down)
        { lastPointerPosition = e.State.Position; hasPointerPosition = true; }
        if (e.Type == PointerEventType.Down)
        {
            if (e.PointerId == first)
                firstPosition = e.State.Position;
            else if (e.PointerId == second)
                secondPosition = e.State.Position;
            else if (first == -1)
            { first = e.PointerId; firstPosition = e.State.Position; }
            else if (second == -1)
            { second = e.PointerId; secondPosition = e.State.Position; }
            else
                return;
            BeginInteraction();
            CapturePointer(e.PointerId, PointerGestures.Drag);
        }
        else if (e.PointerId == first || e.PointerId == second)
        {
            if (e.Type == PointerEventType.Move)
            {
                if (second != -1)
                {
                    var oldCenter = Midpoint(firstPosition, secondPosition);
                    var distance = Distance(firstPosition, secondPosition);
                    if (e.PointerId == first)
                        firstPosition = e.State.Position;
                    else
                        secondPosition = e.State.Position;
                    var newCenter = Midpoint(firstPosition, secondPosition);
                    var next = distance > 1 ? NFloat.Clamp(scale * Distance(firstPosition, secondPosition) / distance, MinScale, MaxScale) : scale;
                    var origin = new Point(Frame.X, Frame.Y);
                    pan = newCenter - origin - (oldCenter - origin - pan) * (next / scale);
                    var logDelta = NFloat.Log(next / scale);
                    scale = next;
                    SampleMotion(newCenter - oldCenter, logDelta);
                    zoomAnchor = newCenter;
                }
                else
                {
                    var delta = e.State.Position - firstPosition;
                    pan += delta; firstPosition = e.State.Position;
                    zoomVelocity = sampleZoom = 0;
                    SampleMotion(delta, 0);
                }
                Changed();
            }
            else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                // Remove ownership before ReleasePointer, which may synchronously deliver LostCapture.
                if (e.PointerId == first)
                { first = second; firstPosition = secondPosition; second = -1; }
                else
                    second = -1;
                EndInteraction(e.Type == PointerEventType.Up);
                if (e.Type != PointerEventType.LostCapture)
                    ReleasePointer(e.PointerId);
            }
        }
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        settings = GetService(typeof(IExampleSettings)) as IExampleSettings;
        if (settings is not null) settings.Changed += SettingsChanged;
        clock = GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;
        KeepFrames();
    }

    private void SettingsChanged() => InvalidateMap();

    protected override void OnDeactivate()
    {
        if (settings is not null) settings.Changed -= SettingsChanged;
        settings = null;
        StopMotion();
        int a = first, b = second;
        first = second = -1;
        if (a != -1)
            ReleasePointer(a);
        if (b != -1)
            ReleasePointer(b);
        base.OnDeactivate();
    }

    protected override void AnimateCore(TimeSpan previousTime, TimeSpan currentTime)
    {
        // Navigation moves the existing surface. Pause the map and its FPS tail
        // until the transition finishes, including a cancelled interactive back swipe.
        if (IsNavigating)
        {
            restartMotionClock = true;
            RequestAnimationFrame();
            return;
        }
        if (pendingRender)
        {
            pendingRender = false;
            InvalidateRender();
        }
        AnimateMotion(previousTime, currentTime);
        if (markerOpacity == markerTarget)
            return;
        fadeElapsed += (NFloat)NFloat.Max(0, (NFloat)(currentTime - previousTime).TotalSeconds);
        var t = NFloat.Min(1, fadeElapsed / (NFloat).22);
        markerOpacity = t == 1 ? markerTarget : markerFrom + (markerTarget - markerFrom) * Easing.EaseInOutCubic(t);
        InvalidateRender();
        if (t < 1)
            RequestAnimationFrame();
    }

    protected bool HasCamera => scale > 0;
    protected AffineTransform CameraTransform => AffineTransform.Translate((Frame.X + pan.X, Frame.Y + pan.Y))
        * AffineTransform.Scale((scale, scale)) * AffineTransform.Translate((0, -120));
    protected NFloat CameraScale => scale;
    protected NFloat DetailBackingScale
    {
        get
        {
            var limit = viewport.Width / 1000 * zoomMultiplier
                * (DetailLevel switch { 0 => (NFloat)1.25, 1 => (NFloat)2.2, 2 => (NFloat)4, _ => (NFloat)5 });
            return limit <= 1 ? (NFloat)1 : limit <= 2 ? (NFloat)2 : (NFloat)4;
        }
    }

    private static Point Midpoint(Point a, Point b) => ((a.X + b.X) / 2, (a.Y + b.Y) / 2);
    private static NFloat Distance(Point a, Point b) { var d = a - b; return NFloat.Sqrt(d.X * d.X + d.Y * d.Y); }
}
