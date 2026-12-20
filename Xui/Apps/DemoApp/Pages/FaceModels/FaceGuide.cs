using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>The whole guide is the shutter, including the instructions above the preview.</summary>
public sealed class FaceGuide : Button
{
    private readonly IImage image;
    private readonly FaceSequence sequence;
    private uint[] pixels = [];
    private bool hasImage;
    private static readonly Color Green = new(0x35F390FF);
    private static readonly Color Navy = new(0x112434FF);
    public FacePose? Pose { get; private set; }

    public FaceGuide(IImage image, FaceSequence sequence, Action<FacePose> capture)
    {
        this.image = image;
        this.sequence = sequence;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        Clicked = () =>
        {
            if (!sequence.Armed && !sequence.Complete && Pose is { } pose && pose.Matches(sequence.View))
                capture(pose);
        };
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(320, 500);

    public Rect PreviewBounds
    {
        get
        {
            var side = NFloat.Max(0, NFloat.Floor(NFloat.Min(Frame.Width - 24, Frame.Height - 178)));
            return new(Frame.Center.X - side / 2, Frame.Bottom - side - 12, side, side);
        }
    }

    public void Show(RawDepthShot? cloud, Matrix4x4 projection, ReadOnlySpan<uint> background)
    {
        int side = (int)PreviewBounds.Width;
        hasImage = side > 0 && background.Length == side * side;
        Pose = null;
        if (hasImage)
        {
            if (pixels.Length != background.Length) pixels = new uint[background.Length];
            background.CopyTo(pixels);
            if (cloud is { Points.Length: > 0 })
            {
                Pose = FacePose.Measure(cloud.Camera, cloud.LeftEye, cloud.RightEye, projection);
                foreach (var point in cloud.Points)
                {
                    var p = Vector4.Transform(new Vector4(point, 1), projection);
                    if (p.W <= 0) continue;
                    int x = (int)((.5f + .5f * p.X / p.W) * side);
                    int y = (int)((.5f - .5f * p.Y / p.W) * side);
                    if ((uint)x < side && (uint)y < side) pixels[y * side + x] = 0xFFFFFFFF;
                }
            }
            image.LoadPixels(side, side, MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        InvalidateRender();
    }

    public static Rect GuideBounds(Rect preview, FacePose? pose, int step, bool capturing = false)
    {
        var target = FacePose.Target(step);
        var current = pose ?? target;
        var scale = Math.Clamp(FacePose.IdealMm / current.DistanceMm, .48f, 1.34f);
        var width = preview.Width * .265f * scale;
        var height = preview.Height * .335f * scale;
        // The angle error moves the guide as the phone orbits the face, even
        // when the user keeps the eyes perfectly centered in the image.
        // When the angle is good, guide the final framing without letting
        // camera aim cancel a large yaw or elevation error.
        var dx = (current.Yaw - target.Yaw) / 110;
        var dy = (target.Elevation - current.Elevation) / 95;
        if (Math.Abs(current.Offset.X) > FacePose.FramingTolerance(capturing) && Math.Abs(dx) <= FacePose.YawTolerance(capturing) / 110)
            dx = current.Offset.X;
        if (Math.Abs(current.Offset.Y) > FacePose.FramingTolerance(capturing) && Math.Abs(dy) <= FacePose.ElevationTolerance(step, capturing) / 95)
            dy = current.Offset.Y;
        // Ease toward the edge so the guide keeps moving through the full
        // front-to-side angle change. Leave room for the distance readout.
        static NFloat Travel(NFloat delta, NFloat room) =>
            room > 0 ? room * NFloat.Tanh(delta / room) : 0;
        var horizontal = (preview.Width - width) * .43f;
        var vertical = (preview.Height - height) * .43f;
        if (dy > 0 && preview.Width >= 218) vertical = NFloat.Min(vertical, (preview.Height - height) / 2 - 42);
        return new(preview.Center.X + Travel(dx * preview.Width, horizontal) - width / 2,
            preview.Center.Y + Travel(dy * preview.Height, vertical) - height / 2, width, height);
    }

    protected override void RenderCore(IContext ctx)
    {
        int step = Math.Min(2, sequence.View);
        bool ready = Pose?.Matches(step, sequence.Armed) == true;
        var rect = PreviewBounds;
        var x = Frame.Center.X;
        ctx.SetFill(Colors.White); ctx.FillRect(Frame);
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Center;
        void Line(string text, NFloat y, int size, Color color, bool bold = false)
        {
            ctx.SetFont(new Font(size, "Inter", bold ? FontWeight.SemiBold : FontWeight.Normal));
            ctx.SetFill(color); ctx.FillText(text, new(x, y));
        }

        var y = (Frame.Top + rect.Top) / 2;
        for (int i = 0; i < 3; i++)
        {
            var cx = x + (i - 1) * 92;
            ctx.SetFill(i < step ? Teal : i == step ? Blue : PaleBlue);
            ctx.BeginPath(); ctx.RoundRect(new(cx - 42, y - 73, 84, 4), 2); ctx.Fill();
            ctx.SetFill(i < step ? Teal : i == step ? Blue : Muted);
            ctx.SetFont(new Font(13, "Inter", FontWeight.SemiBold));
            ctx.FillText(i switch { 0 => "Front", 1 => "Left", _ => "Right" }, new(cx, y - 53));
        }
        Line(step switch { 0 => "Capture from slightly above", 1 => "Move the phone 30° left", _ => "Move the phone 30° right" },
            y - 18, Frame.Width < 340 ? 17 : 20, Ink, true);
        Line(step == 0 ? "Look at the preview with the phone 10° up." : "Keep facing forward. Hold it 10–15° below.",
            y + 9, Frame.Width < 340 ? 12 : 14, Ink);
        Line(sequence.Armed ? $"Capturing · {sequence.Progress} of {FaceModel.PerView}" :
            "Aim for 20 cm. Tap when both ovals turn green.", y + 29, Frame.Width < 350 ? 12 : 14, Ink);
        string hint = Pose?.Guidance(step, sequence.Armed) ??
            (sequence.Armed ? "Waiting for depth…" : hasImage ? "Looking for face depth…" : "Starting front camera…");
        Line(hint, y + 61, 16, ready ? Teal : Blue, true);
        if (rect.Width <= 0) return;

        ctx.Save();
        Squircle(ctx, rect); ctx.Clip();
        ctx.SetFill(Navy); ctx.FillRect(rect);
        if (hasImage) ctx.DrawImage(image, rect);
        void Guide(Rect bounds, Color stroke, int width)
        {
            ctx.BeginPath(); ctx.Ellipse(bounds.Center, bounds.Width / 2, bounds.Height / 2, 0, 0, MathF.Tau);
            ctx.SetStroke(new Color(0x10233399)); ctx.LineWidth = width + 2; ctx.Stroke();
            ctx.BeginPath(); ctx.Ellipse(bounds.Center, bounds.Width / 2, bounds.Height / 2, 0, 0, MathF.Tau);
            ctx.SetStroke(stroke); ctx.LineWidth = width; ctx.Stroke();
        }
        Guide(GuideBounds(rect, null, step), ready ? Green : new Color(0xC2C8D0FF), 3);
        if (Pose is { } pose)
        {
            Guide(GuideBounds(rect, pose, step, sequence.Armed), ready ? Green : new Color(0x58DEFFFF), 2);
            if (rect.Width >= 218)
            {
                ctx.BeginPath(); ctx.RoundRect(new(x - 106, rect.Bottom - 38, 212, 26), 13);
                ctx.SetFill(new Color(0x091C32DB)); ctx.Fill();
                Line($"{pose.DistanceMm / 10:F1} cm   ·   {pose.Yaw:+0;-0;0}°   ·   {Math.Abs(pose.Elevation):F0}° {(pose.Elevation >= 0 ? "up" : "down")}",
                    rect.Bottom - 25, 13, Colors.White);
            }
        }
        ctx.Restore();
    }

    private static void Squircle(IContext ctx, Rect r)
    {
        var x = r.Center.X; var y = r.Center.Y;
        var k = r.Width * .46f;
        ctx.BeginPath(); ctx.MoveTo(new(x, r.Top));
        ctx.CurveTo(new(x + k, r.Top), new(r.Right, y - k), new(r.Right, y));
        ctx.CurveTo(new(r.Right, y + k), new(x + k, r.Bottom), new(x, r.Bottom));
        ctx.CurveTo(new(x - k, r.Bottom), new(r.Left, y + k), new(r.Left, y));
        ctx.CurveTo(new(r.Left, y - k), new(x - k, r.Top), new(x, r.Top));
        ctx.ClosePath();
    }
}
