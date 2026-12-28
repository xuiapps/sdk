using System.Runtime.InteropServices;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed class MaskGuide : FaceGuide
{
    private static readonly Color Green = new(0x35F390FF), Yellow = new(0xFFDB53FF);
    private readonly FaceSequence sequence;
    internal static FaceSequence NewSequence() => new() { PoseGate = Matches, ViewCount = FaceModel.MaskViews };

    internal MaskGuide(IImage image, FaceSequence sequence, Action<FacePose> capture)
        : base(image, sequence, capture) => this.sequence = sequence;

    // Use head angles throughout. FacePose.Elevation measures the camera above the eyes.
    internal static CaptureAngle Target(int step) => step switch
    {
        0 or FaceModel.LidView => new(0, 10),
        2 => new(0, -15),
        3 => new(-32, 10),
        4 => new(32, 10),
        _ => throw new ArgumentOutOfRangeException(nameof(step))
    };

    private static bool Matches(FacePose pose, int step, bool armed)
    {
        var target = Target(step);
        float yawTolerance = armed ? 10 : 6;
        float pitchTolerance = armed ? 8 : 4;
        return pose.DistanceMm is >= 180 and <= 250 &&
            Math.Abs(pose.Yaw - target.Yaw) <= yawTolerance &&
            Math.Abs(-pose.Elevation - target.Pitch) <= pitchTolerance &&
            Math.Abs(pose.Offset.X) <= .22f && Math.Abs(pose.Offset.Y) <= .22f;
    }

    public override Rect PreviewBounds => PreviewRect(Frame);

    internal static Rect PreviewRect(Rect frame)
    {
        var side = NFloat.Max(0, NFloat.Floor(NFloat.Min(frame.Width - 24, frame.Height - 176)));
        return new(frame.Center.X - side / 2, frame.Top + 12, side, side);
    }

    protected override void RenderCore(IContext ctx)
    {
        int step = Math.Min(sequence.ViewCount - 1, sequence.View);
        var target = Target(step);
        var rect = PreviewBounds;
        var x = rect.Center.X;
        var y = rect.Center.Y;
        ctx.SetFill(Colors.White); ctx.FillRect(Frame);
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Center;
        void Line(string text, NFloat at, int size, Color ink, bool bold = false)
        {
            ctx.SetFont(new Font(size, "Inter", bold ? FontWeight.SemiBold : FontWeight.Normal));
            ctx.SetFill(ink); ctx.FillText(text, new(x, at));
        }

        bool ready = Pose is { } p && sequence.Matches(p);
        var hint = sequence.Armed ? "Waiting for depth…" : "Looking for a face…";
        if (rect.Width > 0)
        {
            BeginPreview(ctx, rect);
            var radius = NFloat.Min(115, rect.Width * .33f);
            var ry = radius * RawCaptureGuide.VerticalScale;
            ctx.BeginPath(); ctx.Ellipse(rect.Center, radius, ry, 0, 0, MathF.Tau);
            ctx.SetFill(new Color(0x091C3266)); ctx.Fill();
            ctx.SetStroke(ready ? Green : Colors.White); ctx.LineWidth = 1.5f; ctx.Stroke();

            void Dot(CaptureAngle angle, bool cursor)
            {
                var d = angle.OnDisk();
                var at = new Point(x + (radius - 13) * d.X, y + (ry - 9) * d.Y);
                ctx.BeginPath(); ctx.Arc(at, cursor ? 11 : 6, 0, MathF.Tau);
                ctx.SetStroke(new Color(0x092338DD)); ctx.LineWidth = cursor ? 5 : 3; ctx.Stroke();
                if (cursor)
                {
                    ctx.SetStroke(ready ? Green : new Color(0x61DEFFFF)); ctx.LineWidth = 3; ctx.Stroke();
                }
                else { ctx.SetFill(ready ? Green : Colors.White); ctx.Fill(); }
            }
            Dot(target, false);
            if (Pose is { } pose)
            {
                Dot(new(pose.Yaw, -pose.Elevation), true);
                bool near = pose.DistanceMm < 180;
                if (near || pose.DistanceMm > 250)
                {
                    ctx.SetStroke(Yellow); ctx.LineWidth = 3;
                    ctx.BeginPath();
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var center = x + sign * radius * .53f;
                        int dir = near ? sign : -sign;
                        var tip = center + dir * 13;
                        ctx.MoveTo(new(center - dir * 13, y)); ctx.LineTo(new(tip, y));
                        ctx.MoveTo(new(tip - dir * 8, y - 8)); ctx.LineTo(new(tip, y)); ctx.LineTo(new(tip - dir * 8, y + 8));
                    }
                    ctx.Stroke();
                    ctx.BeginPath(); ctx.RoundRect(new(x - 108, y + ry + 10, 216, 32), 16);
                    ctx.SetFill(new Color(0x091C32E6)); ctx.Fill();
                    Line(near ? "move away from camera" : "move closer to camera", y + ry + 26, 15, Yellow, true);
                    hint = "Stay within 18–25 cm";
                }
                else if (ready) hint = sequence.Armed ? "Hold still" : "Ready · tap anywhere";
                else if (Math.Abs(pose.Offset.X) > .22f || Math.Abs(pose.Offset.Y) > .22f) hint = "Center your face in the preview";
                else if (Math.Abs(pose.Yaw - target.Yaw) > (sequence.Armed ? 10 : 6))
                    hint = pose.Yaw > target.Yaw ? "Turn a little left" : "Turn a little right";
                else hint = -pose.Elevation > target.Pitch ? "Lower your chin" : "Raise your chin";
                Line($"{pose.DistanceMm / 10:F1} cm", y + (step == 2 ? -1 : 1) * ry * .57f, 13, Colors.White, true);
            }
            ctx.Restore();
        }

        var middle = (rect.Bottom + Frame.Bottom - 54) / 2;
        Line(step switch { 0 => "Look at the camera", 1 => "Keep your chin up", 2 => "Face forward", 3 => "Turn 32° left", _ => "Turn 32° right" },
            middle - 34, 22, Ink, true);
        Line(step == FaceModel.LidView ? "Stay 10° up. Keep both eyes closed until the buzz." :
            step == 2 ? "Keep the phone upright. Tilt your chin 15° down." : "Keep the phone upright. Tilt your chin 10° up.",
            middle - 4, Frame.Width < 360 ? 12 : 14, Muted);
        if (ready && step == FaceModel.LidView)
            hint = sequence.Armed ? "Close both eyes and hold" : "Ready · tap, then close your eyes";
        else if (ready && step == 0 && sequence.Armed) hint = "Keep both eyes open";
        Line(hint, middle + 30, 17, ready ? Teal : Blue, true);
        if (sequence.Armed)
            Line($"{sequence.Progress} of 5", middle + 51, 13, Muted);
        DrawProgress(ctx, x, Frame.Bottom - 46, sequence.View, i => i switch { 0 => "Up", 1 => "Closed", 2 => "Down", 3 => "Left", _ => "Right" },
            sequence.ViewCount, NFloat.Min(92, (Frame.Width - 24) / sequence.ViewCount));
    }
}
