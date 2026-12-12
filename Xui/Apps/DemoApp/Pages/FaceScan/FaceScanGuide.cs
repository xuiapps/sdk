using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class FaceScanGuide(FaceScanSequence sequence) : View
{
    protected override Size MeasureCore(Size available, IMeasureContext context) => new(100, sequence.Complete ? 164 : sequence.Calibrated ? 166 : 64);

    protected override void RenderCore(IContext ctx)
    {
        if (!sequence.Complete)
        {
            ctx.SetFill(PaleBlue);
            ctx.FillRect(Frame);
        }
        if (!sequence.Calibrated)
        {
            DrawDistance(ctx, Frame.Top + 32);
            return;
        }
        var separation = sequence.Complete ? 0 : NFloat.Min(48, Frame.Width / 5);
        var center = new Point(Frame.Center.X - separation, Frame.Top + 44);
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
        void Spot(int yaw)
        {
            var p = Position(yaw);
            bool done = sequence.HasShot(yaw);
            ctx.SetFill(done ? new Color(0x17814DFF) : Muted);
            Circle(p, 8); ctx.Fill();
            if (!done) return;
            ctx.SetStroke(new Color(0xFFFFFFFF)); ctx.LineWidth = 2;
            ctx.BeginPath(); ctx.MoveTo(new(p.X - 4, p.Y)); ctx.LineTo(new(p.X - 1, p.Y + 3));
            ctx.LineTo(new(p.X + 4, p.Y - 3)); ctx.Stroke();
        }
        Spot(0); Spot(-30); Spot(30);
        if (!sequence.Complete && sequence.YawDegrees is float yaw)
        {
            ctx.SetStroke(sequence.AngleOk ? new Color(0x17814DFF) : Blue); ctx.LineWidth = 2.5f;
            Circle(Position(yaw), 13); ctx.Stroke();
        }
        if (!sequence.Complete)
        {
            DrawProgress(ctx, new(Frame.Center.X + separation, center.Y));
            ctx.SetFont(new Font(13, "Inter", fontWeight: FontWeight.SemiBold));
            ctx.TextBaseline = TextBaseline.Middle;
            ctx.TextAlign = TextAlign.Center;
            ctx.SetFill(Ink);
            if (!sequence.IsBlinking)
                ctx.FillText(sequence.AngleOk ? "Angle OK" : "Align with a pose", new(Frame.Center.X, Frame.Top + 87));
            DrawDistance(ctx, Frame.Top + 133);
            return;
        }
        var width = NFloat.Min(48, (Frame.Width - 12) / 3);
        if (width <= 0) return;
        var x = center.X - (3 * width + 12) / 2;
        foreach (var photo in sequence.Photos)
        {
            ctx.DrawImage(photo, new Rect(x, Frame.Top + 90, width, width * 4 / 3));
            x += width + 6;
        }
    }

    private void DrawProgress(IContext ctx, Point center)
    {
        string? text = sequence.Countdown?.ToString();
        if (sequence.IsBlinking)
        {
            if (!sequence.BlinkLit) return;
            text = "●";
        }
        else if (text is null && sequence.Photos.Count > 0) text = "OK";
        if (text is null) return;
        ctx.SetStroke(new Color(0xB6BFCCFF));
        ctx.LineWidth = 3;
        ctx.BeginPath(); ctx.Arc(center, 26, 0, MathF.Tau); ctx.Stroke();
        ctx.SetStroke(Teal);
        ctx.LineWidth = 3;
        ctx.BeginPath();
        var sweep = sequence.Countdown.HasValue ? sequence.Progress : 1;
        ctx.Arc(center, 26, -MathF.PI / 2, (float)(sweep * MathF.Tau) - MathF.PI / 2);
        ctx.Stroke();
        ctx.SetFont(new Font(21, "Inter", fontWeight: FontWeight.SemiBold));
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Center;
        ctx.SetFill(Ink);
        ctx.FillText(text, center);
    }

    private void DrawDistance(IContext ctx, NFloat y)
    {
        var width = NFloat.Min(250, Frame.Width - 24);
        if (width <= 0) return;
        var left = Frame.Center.X - width / 2;
        const int ideal = 25;
        const float low = FaceScanSequence.NearCm, high = FaceScanSequence.FarCm;
        NFloat X(float cm) => Frame.Center.X + width * Math.Clamp((cm - ideal) / 20, -0.5f, 0.5f);
        var distance = sequence.DistanceCm;
        string status = distance switch
        {
            null => "Finding face…",
            < low => "Move farther",
            > high => "Move closer",
            _ => "Good"
        };
        bool good = distance is >= low and <= high;
        ctx.SetFont(new Font(13, "Inter"));
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Left;
        ctx.SetFill(Ink);
        ctx.FillText("Distance", new(left, y - 18));
        ctx.TextAlign = TextAlign.Right;
        ctx.SetFill(good ? Teal : Ink);
        ctx.FillText(distance is float cm ? $"{cm:F1} cm · {status}" : status, new(left + width, y - 18));

        ctx.SetFill(new Color(0xB6BFCCFF));
        ctx.FillRect(new Rect(left, y, width, 3));
        ctx.SetFill(Teal);
        ctx.FillRect(new Rect(X(low), y, X(high) - X(low), 3));
        ctx.FillRect(new Rect(X(ideal) - 0.75f, y - 3, 1.5f, 10));
        if (distance is float measured)
        {
            ctx.SetFill(good ? Teal : Ink);
            ctx.BeginPath(); ctx.Arc(new(X(measured), y + 1.5f), 5, 0, MathF.Tau); ctx.Fill();
        }
        ctx.TextAlign = TextAlign.Center;
        ctx.SetFill(Ink);
        ctx.FillText("25 cm", new(X(ideal), y + 19));
    }
}
