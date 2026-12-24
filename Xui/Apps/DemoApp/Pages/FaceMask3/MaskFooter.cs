using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>One forward action for each completed stage of the live preview.</summary>
internal sealed class MaskFooter : Button
{
    private float progress;
    private string caption = "", next = "";
    private bool retry;

    internal MaskFooter()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
    }

    internal void Update(float amount, string status, string action, Action click, bool retry = false, bool allowEarlyAction = false)
    {
        this.retry = retry;
        progress = amount;
        caption = status;
        next = action;
        Clicked = amount >= 1 || allowEarlyAction ? click : null;
        InvalidateRender();
    }

    protected override void RenderCore(IContext ctx) => Draw(ctx, Frame, progress, caption, next, retry, Clicked is not null);

    internal static void Draw(IContext ctx, Rect frame, float progress, string status, string next, bool retry = false, bool allowEarlyAction = false)
    {
        bool ready = progress >= 1;
        var x = frame.Center.X;
        var center = new Point(x, frame.Center.Y - 40);
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Center;
        ctx.LineWidth = 2;
        ctx.BeginPath(); ctx.Arc(center, 26, 0, MathF.Tau);
        ctx.SetStroke(PaleBlue); ctx.Stroke();
        ctx.SetStroke(retry ? new Color(0xCD6534FF) : ready ? Teal : Blue);
        if (progress > 0)
        {
            ctx.BeginPath(); ctx.Arc(center, 26, -MathF.PI / 2, MathF.Tau * progress - MathF.PI / 2);
            ctx.Stroke();
        }
        if (retry)
        {
            ctx.BeginPath(); ctx.Arc(center, 12, 0, MathF.PI * 1.65f);
            ctx.MoveTo(new(x + 5, center.Y - 4)); ctx.LineTo(new(x + 6, center.Y - 11));
            ctx.LineTo(new(x - 1, center.Y - 14)); ctx.Stroke();
        }
        else if (ready)
        {
            ctx.BeginPath(); ctx.MoveTo(new(x - 10, center.Y)); ctx.LineTo(new(x - 3, center.Y + 7));
            ctx.LineTo(new(x + 10, center.Y - 8)); ctx.LineWidth = 3; ctx.Stroke();
        }
        else
        {
            ctx.SetFont(new Font(13, "Inter", FontWeight.SemiBold));
            ctx.SetFill(Blue); ctx.FillText($"{(int)(progress * 100)}%", center);
        }
        ctx.SetFont(new Font(18, "Inter", FontWeight.SemiBold));
        ctx.SetFill(Ink); ctx.FillText(status, new(x, center.Y + 45));
        ctx.BeginPath(); ctx.RoundRect(new(x - 100, center.Y + 65, 200, 44), 22);
        ctx.SetFill(ready || allowEarlyAction ? Blue : PaleBlue); ctx.Fill();
        ctx.SetFont(new Font(15, "Inter", FontWeight.SemiBold));
        ctx.SetFill(ready || allowEarlyAction ? Colors.White : Muted); ctx.FillText(next, new(x, center.Y + 87));
    }
}
