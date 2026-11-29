using System;
using System.Collections.Generic;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Middleware.Emulator.Devices;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Middleware.Emulator.UI.Phone;

/// <summary>Hosts an emulated display inside its phone chrome and bridges its rendering and touch input.</summary>
internal sealed class PhoneFrameView(DeviceProfile device) : View
{
    private readonly PhoneFrameSpecification specification = PhoneFrameSpecification.IPhone;
    private readonly PhoneChromeRenderer chromeRenderer = new();
    private readonly TouchOverlay touchOverlay = new();
    private readonly HashSet<int> activeTouchPointers = [];
    private readonly object displayKey = new();
    private readonly object overlayKey = new();
    private EmulatedWindow? emulatedWindow;
    private PhoneFrameGeometry geometry;
    private Point lastPointerPosition;
    private bool hasPointerPosition;

    public Rect OuterFrame => geometry.OuterFrame;
    public Rect ScreenFrame => geometry.ScreenFrame;
    public NFloat Scale => geometry.Scale;

    internal void Attach(EmulatedWindow emulatedWindow) => this.emulatedWindow = emulatedWindow;

    public override bool HitTest(Point point) => ScreenFrame.Contains(point);

    protected override Size MeasureCore(Size availableBorderEdgeSize, IMeasureContext context)
    {
        var inset = specification.TotalInset;
        return new Size(
            device.LogicalResolution.Width + inset * 2,
            device.LogicalResolution.Height + inset * 2);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context) =>
        geometry = PhoneFrameGeometry.Create(rect, device, specification);

    protected override void RenderCore(IContext context)
    {
        using var phone = context.Group(new GroupOptions { Key = this, ViewBacking = true, Bounds = Frame });
        if (!phone.NeedsRedraw) return;
        chromeRenderer.RenderFrame(context, device, specification, in geometry);
        RenderApp(context);
        using var overlay = context.Group(new GroupOptions { Key = overlayKey, ViewBacking = true, Bounds = ScreenFrame });
        if (!overlay.NeedsRedraw) return;
        RenderTouchOverlay(context);
        chromeRenderer.RenderDisplayCutout(context, device, in geometry);
    }

    private void RenderApp(IContext context)
    {
        if (emulatedWindow is null)
            return;

        var displayArea = new Rect(0, 0, device.LogicalResolution.Width, device.LogicalResolution.Height);
        // A native bounds clip also contains retained surfaces created by the app.
        // An immediate canvas clip alone cannot clip those child layers.
        using var display = context.Group(new GroupOptions
        {
            Key = displayKey,
            ViewBacking = true,
            Bounds = displayArea,
            Transform = new AffineTransform(Scale, 0, 0, Scale, ScreenFrame.X, ScreenFrame.Y),
            ClipToBounds = true,
            CornerRadius = device.ScreenCornerRadius,
        });
        if (!display.NeedsRedraw) return;
        var render = new RenderEventRef(displayArea, default, context);
        emulatedWindow.Render(ref render);
    }

    private void RenderTouchOverlay(IContext context)
    {
        context.Save();
        try
        {
            context.BeginPath();
            context.RoundRect(ScreenFrame, device.ScreenCornerRadius * Scale);
            context.Clip();
            touchOverlay.Render(context, Scale);
        }
        finally
        {
            context.Restore();
        }
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || Scale <= 0)
            return;

        // Remember a fallback for input sources that do not supply a gesture position.
        if (e.State.PointerType == PointerType.Mouse)
        {
            lastPointerPosition = geometry.MapHostToDevice(e.State.Position);
            hasPointerPosition = true;
        }

        if (emulatedWindow is null)
            return;

        if (e.Type == PointerEventType.Down &&
            (e.State.PointerType != PointerType.Mouse || e.State.Button == PointerButton.Left))
        {
            activeTouchPointers.Add(e.PointerId);
            if (e.State.PointerType == PointerType.Mouse)
                touchOverlay.Begin(e.PointerId, e.State.Position);
            CapturePointer(e.PointerId);
            DispatchTouch(ref e, TouchPhase.Start);
            InvalidateRender();
            return;
        }

        if (!activeTouchPointers.Contains(e.PointerId))
            return;

        if (e.Type == PointerEventType.Move)
        {
            if (e.State.PointerType == PointerType.Mouse)
                touchOverlay.Move(e.PointerId, e.State.Position);
            DispatchTouch(ref e, TouchPhase.Move);
            InvalidateRender();
            return;
        }

        if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            if (e.State.PointerType == PointerType.Mouse)
                touchOverlay.End(e.PointerId);
            DispatchTouch(ref e, e.Type == PointerEventType.Up ? TouchPhase.End : TouchPhase.Cancel);
            activeTouchPointers.Remove(e.PointerId);
            if (e.Type != PointerEventType.LostCapture) ReleasePointer(e.PointerId);
            InvalidateRender();
        }
    }

    protected override void OnDeactivate()
    {
        // Detaching a gallery page must cancel an unfinished contact, never commit it.
        Span<Touch> touches = stackalloc Touch[1];
        foreach (var pointer in new List<int>(activeTouchPointers))
        {
            touches[0] = new Touch { Index = pointer, Phase = TouchPhase.Cancel };
            var touch = new TouchEventRef(touches);
            emulatedWindow?.DispatchTouch(ref touch);
            activeTouchPointers.Remove(pointer);
            touchOverlay.End(pointer);
            ReleasePointer(pointer);
        }
        hasPointerPosition = false;
        base.OnDeactivate();
    }

    /// <summary>
    /// Forwards host wheel and touchpad input through the emulator chrome into
    /// the mobile view tree. This is intentionally an emulator-only convenience:
    /// physical mobile platforms continue to use touch input.
    /// </summary>
    public override void OnScrollWheel(ref ScrollWheelEventRef e)
    {
        if (e.Handled || emulatedWindow is null || Scale <= 0 || (!e.HasPosition && !hasPointerPosition))
            return;

        var local = e;
        var position = e.HasPosition ? geometry.MapHostToDevice(GlobalToLocal(e.Position)) : lastPointerPosition;
        if (local.IsPrecise) local.Delta /= Scale;
        emulatedWindow.DispatchScrollWheel(ref local, position);
        e.Handled = local.Handled;
    }

    public override void OnZoom(ref ZoomEventRef e)
    {
        if (e.Handled || emulatedWindow is null || Scale <= 0 || (!e.HasPosition && !hasPointerPosition))
            return;

        var local = e;
        local.Position = e.HasPosition ? geometry.MapHostToDevice(GlobalToLocal(e.Position)) : lastPointerPosition;
        local.HasPosition = true;
        emulatedWindow.DispatchZoom(ref local);
        e.Handled = local.Handled;
    }

    private void DispatchTouch(ref PointerEventRef e, TouchPhase phase)
    {
        var position = geometry.MapHostToDevice(e.State.Position);
        var radius = NFloat.Max(e.State.ContactSize.Width, e.State.ContactSize.Height) / (2 * Scale);
        Span<Touch> touches = stackalloc Touch[1];
        touches[0] = new Touch
        {
            Index = e.PointerId,
            Position = position,
            Radius = radius,
            Phase = phase,
        };
        var touch = new TouchEventRef(touches);
        emulatedWindow!.DispatchTouch(ref touch);
    }
}
