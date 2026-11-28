using Xui.Core.Canvas;
using Xui.Core.UI.Input;

namespace Xui.Apps.TestApp.Desktop;

/// <summary>A compact title-bar link with shared pointer cancellation and keyboard activation.</summary>
internal sealed class DesktopBreadcrumbLink : DesktopNavButton
{
    private bool hover;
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
        DesktopStyle.Text(context, Text, (Frame.X + 8, Frame.Y + (Frame.Height - 13) / 2), 11,
            DesktopStyle.Accent, FontWeight.SemiBold);
    }
}
