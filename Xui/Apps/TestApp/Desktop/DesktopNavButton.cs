using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.DevKit.UI.Widgets;

namespace Xui.Apps.TestApp.Desktop;

/// <summary>A retained selection on top of the shared button's capture/cancellation behavior.</summary>
public class DesktopNavButton : Button
{
    private bool selected;
    internal MobileDemoIcon? Icon { get; init; }
    public bool IsSelected
    {
        get => selected;
        set { if (selected == value) return; selected = value; InvalidateRender(); }
    }
    public DesktopNavButton()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        MinimumHeight = 36;
        MaximumHeight = 36;
        Variant = ButtonVariant.Text;
        LabelTextAlign = TextAlign.Left;
    }
    public override bool Focusable => true;
    protected override void OnFocus() => InvalidateRender();
    protected override void OnBlur() => InvalidateRender();
    public override void OnKeyDown(ref KeyEventRef e)
    {
        if (e.Key is VirtualKey.Return or VirtualKey.Space)
        {
            if (!e.IsRepeat) Clicked?.Invoke();
            e.Handled = true;
        }
    }
    protected override Rect LabelBounds => Icon is null ? Frame : new(Frame.X + 28, Frame.Y, Frame.Width - 28, Frame.Height);
    protected override void RenderCore(IContext context)
    {
        if (selected)
        {
            DesktopStyle.Surface(context, Frame, new Color(0x8A05FF14), 8);
            DesktopStyle.Surface(context, (Frame.X + 3, Frame.Y + 10, 3, Frame.Height - 20), DesktopStyle.Accent, 1);
        }
        base.RenderCore(context);
        if (Icon is { } icon)
        {
            context.Save();
            context.Translate((Frame.X + 12, Frame.Y + 9)); context.Scale((0.58f, 0.58f));
            MobileDemoIcons.Draw(context, (0, 0), icon);
            context.Restore();
        }
        if (IsFocused)
        {
            context.BeginPath(); context.RoundRect(Frame, 8);
            context.SetStroke(DesktopStyle.Accent); context.LineWidth = 2; context.Stroke();
        }
    }
}
