using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.TestApp.Desktop;

/// <summary>A compact title-bar link with shared pointer cancellation and keyboard activation.</summary>
internal sealed class DesktopBreadcrumbLink : DesktopNavButton
{
    private bool hover;
    private NFloat textLeft;
    internal NFloat TextAscent { get; private set; }
    internal const int TextPadding = 4;
    public DesktopBreadcrumbLink()
    {
        MinimumHeight = 0;
        MaximumHeight = DesktopDemoShell.TitleHeight;
        VerticalAlignment = VerticalAlignment.Stretch;
    }
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        context.SetFont(new Font(11, "Inter", FontWeight.SemiBold));
        var metrics = context.MeasureText(Text).Line;
        textLeft = metrics.ActualBoundingBoxLeft;
        TextAscent = metrics.ActualBoundingBoxAscent;
        return (metrics.ActualBoundingBoxRight - textLeft + TextPadding * 2,
            metrics.ActualHeight + TextPadding * 2);
    }
    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (e.Type is PointerEventType.Enter or PointerEventType.Leave)
        {
            hover = e.Type == PointerEventType.Enter;
            InvalidateRender();
        }
        base.OnPointerEvent(ref e, phase);
    }
    protected override void RenderCore(IContext context)
    {
        if (hover || IsFocused) DesktopStyle.Surface(context, Frame, new Color(0x8A05FF14), 4);
        context.SetFont(new Font(11, "Inter", FontWeight.SemiBold));
        context.TextBaseline = TextBaseline.Alphabetic;
        context.TextAlign = TextAlign.Left;
        context.SetFill(DesktopStyle.Accent);
        context.FillText(Text, (Frame.X + TextPadding - textLeft, Frame.Y + TextPadding + TextAscent));
    }
}
