using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.ToolKit.UI.Widgets;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Desktop;

/// <summary>A retained selection on top of the shared button's capture/cancellation behavior.</summary>
public class DesktopNavButton : Button
{
    private bool selected;
    private bool hovered;
    private int pressPointer = -1;
    private bool pressInside;
    private bool compact;
    private NFloat labelOpacity = 1;
    internal NFloat LabelOpacity
    {
        get => labelOpacity;
        set { if (labelOpacity == value) return; labelOpacity = value; InvalidateRender(); }
    }
    public bool IsCompact
    {
        get => compact;
        internal set
        {
            if (compact == value) return;
            compact = value;
            MinimumHeight = MaximumHeight = value ? 40 : 28;
            Invalidate();
        }
    }
    internal Action? DismissNavigation { get; set; }
    internal MobileDemoIcon? Icon { get; init; }
    internal bool IsMuted { get; init; }
    public bool IsSelected
    {
        get => selected;
        set { if (selected == value) return; selected = value; InvalidateRender(); }
    }
    public DesktopNavButton()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        MinimumHeight = 28;
        MaximumHeight = 28;
        Variant = ButtonVariant.Text;
        LabelTextAlign = TextAlign.Left;
    }
    public override bool Focusable => true;
    protected override void OnFocus() => InvalidateRender();
    protected override void OnBlur() => InvalidateRender();
    public override void OnKeyDown(ref KeyEventRef e)
    {
        if (e.Key == VirtualKey.Escape && DismissNavigation is not null)
        {
            DismissNavigation();
            e.Handled = true;
            return;
        }
        if (e.Key is VirtualKey.Return or VirtualKey.Space)
        {
            if (!e.IsRepeat) Clicked?.Invoke();
            e.Handled = true;
        }
    }
    protected virtual NFloat StateCornerRadius => 8;

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        if (compact) return (40, 40);
        context.SetFont(new Font(12, "Inter", FontWeight.SemiBold));
        return new Size(context.MeasureText(Text).Size.Width + (Icon is null ? 20 : 48), 28);
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        var wasHovered = hovered;
        var wasPressed = pressPointer != -1 && pressInside;
        if (e.Type == PointerEventType.Enter && e.State.PointerType == PointerType.Mouse) hovered = true;
        else if (e.Type == PointerEventType.Leave) hovered = false;
        else if (e.Type == PointerEventType.Down && phase == EventPhase.Tunnel && pressPointer == -1)
        {
            pressPointer = e.PointerId;
            pressInside = true;
        }
        else if (e.PointerId == pressPointer)
        {
            if (e.Type == PointerEventType.Move) pressInside = HitTest(e.State.Position);
            else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                pressPointer = -1;
                pressInside = false;
                if (e.Type != PointerEventType.Up) hovered = false;
            }
        }
        if (wasHovered != hovered || wasPressed != (pressPointer != -1 && pressInside)) InvalidateRender();
        base.OnPointerEvent(ref e, phase);
    }

    protected override void OnDeactivate()
    {
        hovered = pressInside = false;
        pressPointer = -1;
        base.OnDeactivate();
    }

    protected override void RenderCore(IContext context)
    {
        context.Save();
        context.BeginPath(); context.Rect(Frame); context.Clip();
        // One desktop state surface replaces the mobile pill/ripple and selection rail.
        var pressed = pressPointer != -1 && pressInside;
        if (selected || hovered || pressed)
        {
            var fill = selected
                ? new Color(pressed ? 0x8A05FF30u : hovered ? 0x8A05FF22u : 0x8A05FF14u)
                : new Color(pressed ? 0x28233318u : 0x2823330Bu);
            DesktopStyle.Surface(context, Frame, fill, StateCornerRadius);
        }
        context.SetFont(new Font(12, "Inter", selected ? FontWeight.SemiBold : FontWeight.Medium));
        context.TextAlign = TextAlign.Left;
        context.TextBaseline = TextBaseline.Middle;
        context.SetFill(IsMuted ? DesktopStyle.Muted : DesktopStyle.Ink);
        if (labelOpacity > 0)
        {
            context.Save(); context.GlobalAlpha = labelOpacity;
            context.FillText(Text, (Frame.X + (Icon is null ? 10 : 38), Frame.Center.Y));
            context.Restore();
        }
        if (Icon is { } icon)
        {
            context.Save();
            context.Translate((Frame.X + 10, Frame.Center.Y - 10)); context.Scale((0.625f, 0.625f));
            MobileDemoIcons.Draw(context, (0, 0), icon, strokeWidth: 1.8f, color: IsMuted ? DesktopStyle.Muted : null);
            context.Restore();
        }
        if (IsFocused)
        {
            context.BeginPath(); context.RoundRect((Frame.X + 1, Frame.Y + 1, Frame.Width - 2, Frame.Height - 2), StateCornerRadius);
            context.SetStroke(DesktopStyle.Accent); context.LineWidth = 1; context.Stroke();
        }
        context.Restore();
    }
}
