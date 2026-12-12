using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class FaceScanGuide(FaceScanSequence sequence) : View
{
    protected override Size MeasureCore(Size available, IMeasureContext context) => new(100, sequence.Complete ? 164 : 88);

    protected override void RenderCore(IContext ctx)
    {
        var center = new Point(Frame.Center.X, Frame.Top + 44);
        const int radius = 27;
        Point Position(float yaw)
        {
            // Spread the three targets over the upper semicircle so the ring and ticks remain distinct.
            var angle = Math.Clamp(yaw, -55, 55) * MathF.PI / 60;
            return new(center.X + radius * MathF.Sin(angle), center.Y - radius * MathF.Cos(angle));
        }
        void Circle(Point p, int r) { ctx.BeginPath(); ctx.Arc(p, r, 0, MathF.Tau); }
        ctx.SetStroke(new Color(0xB6BFCCFF)); ctx.LineWidth = 1.5f;
        Circle(center, radius); ctx.Stroke();
        void Spot(int shot, int yaw)
        {
            var p = Position(yaw);
            bool done = sequence.Photos.Count > shot;
            ctx.SetFill(done ? new Color(0x17814DFF) : Muted);
            Circle(p, 8); ctx.Fill();
            if (!done) return;
            ctx.SetStroke(new Color(0xFFFFFFFF)); ctx.LineWidth = 2;
            ctx.BeginPath(); ctx.MoveTo(new(p.X - 4, p.Y)); ctx.LineTo(new(p.X - 1, p.Y + 3));
            ctx.LineTo(new(p.X + 4, p.Y - 3)); ctx.Stroke();
        }
        Spot(0, 0); Spot(1, -30); Spot(2, 30);
        if (!sequence.Complete && sequence.YawDegrees is float yaw)
        {
            ctx.SetStroke(Blue); ctx.LineWidth = 2.5f;
            Circle(Position(yaw), 13); ctx.Stroke();
        }
        if (!sequence.Complete) return;
        var width = NFloat.Min(48, (Frame.Width - 12) / 3);
        if (width <= 0) return;
        var x = center.X - (3 * width + 12) / 2;
        foreach (var photo in sequence.Photos)
        {
            ctx.DrawImage(photo, new Rect(x, Frame.Top + 90, width, width * 4 / 3));
            x += width + 6;
        }
    }
}
