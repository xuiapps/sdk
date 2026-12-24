using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Direction of the forehead in the displayed camera image.</summary>
public enum GuideRoll { Upright, TopToLeft, TopToRight }

/// <summary>The whole guide is the shutter, including the instructions above the preview.</summary>
public class FaceGuide : Button
{
    private readonly IImage image;
    private readonly FaceSequence sequence;
    private uint[] pixels = [];
    private bool hasImage;
    private static readonly Color Green = new(0x35F390FF);
    private static readonly Color Navy = new(0x112434FF);
    public FacePose? Pose { get; private set; }
    public GuideRoll Roll { get; private set; }

    public FaceGuide(IImage image, FaceSequence sequence, Action<FacePose> capture)
    {
        this.image = image;
        this.sequence = sequence;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        Clicked = () =>
        {
            if (!sequence.Armed && Pose is { } pose && sequence.Matches(pose))
                capture(pose);
        };
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(320, 500);
    protected virtual bool MirrorPreview => false;

    public virtual Rect PreviewBounds
    {
        get
        {
            var side = NFloat.Max(0, NFloat.Floor(NFloat.Min(Frame.Width - 24, Frame.Height - 178)));
            return new(Frame.Center.X - side / 2, Frame.Bottom - side - 12, side, side);
        }
    }

    public void Show(FaceFrame? cloud, Matrix4x4 projection, ReadOnlySpan<uint> background)
    {
        int side = (int)PreviewBounds.Width;
        hasImage = side > 0 && background.Length == side * side;
        Pose = null;
        if (hasImage)
        {
            if (pixels.Length != background.Length) pixels = new uint[background.Length];
            background.CopyTo(pixels);
            if (cloud is { Samples.Length: > 0 })
            {
                Pose = FacePose.Measure(cloud.CameraMm, cloud.LeftEye, cloud.RightEye, projection);
                Roll = MeasureRoll((cloud.LeftEye + cloud.RightEye) * .5f, projection, Roll);
                foreach (ref readonly var sample in cloud.Samples.AsSpan())
                {
                    var p = Vector4.Transform(new Vector4(sample.Position, 1), projection);
                    if (p.W <= 0) continue;
                    int x = (int)((.5f + .5f * p.X / p.W) * side);
                    int y = (int)((.5f - .5f * p.Y / p.W) * side);
                    if ((uint)x < side && (uint)y < side) pixels[y * side + x] = 0xFFFFFFFF;
                }
            }
            // Reflect the composite only. Pose measurements and captured samples
            // keep their original coordinates, as do the text and controls.
            if (MirrorPreview)
                for (int y = 0; y < side; y++) pixels.AsSpan(y * side, side).Reverse();
            image.LoadPixels(side, side, MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        InvalidateRender();
    }

    private static GuideRoll MeasureRoll(Vector3 center, Matrix4x4 projection, GuideRoll previous)
    {
        // Use the same head-to-screen projection as the white dots. This works
        // with orientation lock and doesn't turn the guide twice if UIKit rotates.
        var eyes = Vector4.Transform(new Vector4(center, 1), projection);
        var brow = Vector4.Transform(new Vector4(center + 40 * Vector3.UnitY, 1), projection);
        if (eyes.W <= 0 || brow.W <= 0) return previous;
        float x = brow.X / brow.W - eyes.X / eyes.W;
        float y = brow.Y / brow.W - eyes.Y / eyes.W;
        // Keep the previous orientation near 45° to avoid flicker during a turn.
        if (Math.Abs(x) > 1.25f * Math.Abs(y)) return x < 0 ? GuideRoll.TopToLeft : GuideRoll.TopToRight;
        if (Math.Abs(y) > 1.25f * Math.Abs(x)) return GuideRoll.Upright;
        return previous;
    }

    public static Rect GuideBounds(Rect preview, FacePose? pose, int step, bool capturing = false,
        GuideRoll roll = GuideRoll.Upright)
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
        var dx = (current.PhoneYaw - target.PhoneYaw) / 110;
        var dy = (current.Elevation - target.Elevation) / 95;
        bool horizontalOk = Math.Abs(current.Yaw - target.Yaw) <= FacePose.YawTolerance(capturing);
        bool verticalOk = Math.Abs(current.Elevation - target.Elevation) <= FacePose.ElevationTolerance(step, capturing);
        if (roll != GuideRoll.Upright)
        {
            (width, height) = (height, width);
            (dx, dy) = roll == GuideRoll.TopToRight ? (-dy, dx) : (dy, -dx);
            (horizontalOk, verticalOk) = (verticalOk, horizontalOk);
        }
        // Offset already uses preview axes, so only rotate the angular errors.
        if (horizontalOk && Math.Abs(current.Offset.X) > FacePose.FramingTolerance(capturing)) dx = current.Offset.X;
        if (verticalOk && Math.Abs(current.Offset.Y) > FacePose.FramingTolerance(capturing)) dy = current.Offset.Y;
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
        var extra = step == 0 ? 0 : NFloat.Clamp((rect.Top - Frame.Top - 156) / 2, 0, 48);
        var progressY = y - extra;
        DrawProgress(ctx, x, progressY - 73, step, FacePose.ViewName);
        string title = "Capture from slightly above";
        if (step != 0)
        {
            bool left = FacePose.Target(step).PhoneYaw < 0;
            var side = left ? "left" : "right";
            title = $"Move the phone 30° {side}";
            if (extra >= 25)
            {
                DrawTurn(ctx, x, y - 45, left, NFloat.Min(1, extra / 40));
                Line($"Turn 90° {side} · camera on the {side}", y - 43 + extra, 15, Blue, true);
            }
            else
            {
                DrawTurn(ctx, x - 105, y - 35, left, .48f);
                Line($"90° · camera on the {side}", y - 35, 12, Blue, true);
            }
            y += extra;
        }
        Line(title, y - 18, Frame.Width < 340 ? 17 : 20, Ink, true);
        Line(step == 0 ? "Look at the preview with the phone 10° up." : "Keep facing forward. Hold it 10–15° below.",
            y + 9, Frame.Width < 340 ? 12 : 14, Ink);
        Line(sequence.Armed ? $"Capturing · {sequence.Progress} of {FaceModel.PerView}" :
            "Aim for 20 cm. Tap when both ovals turn green.", y + 29, Frame.Width < 350 ? 12 : 14, Ink);
        string hint = Pose?.Guidance(step, sequence.Armed) ??
            (sequence.Armed ? "Waiting for depth…" : hasImage ? "Looking for face depth…" : "Starting front camera…");
        Line(hint, y + 61, 16, ready ? Teal : Blue, true);
        if (rect.Width <= 0) return;

        BeginPreview(ctx, rect);
        void Guide(Rect bounds, Color stroke, int width)
        {
            ctx.BeginPath(); ctx.Ellipse(bounds.Center, bounds.Width / 2, bounds.Height / 2, 0, 0, MathF.Tau);
            ctx.SetStroke(new Color(0x10233399)); ctx.LineWidth = width + 2; ctx.Stroke();
            ctx.BeginPath(); ctx.Ellipse(bounds.Center, bounds.Width / 2, bounds.Height / 2, 0, 0, MathF.Tau);
            ctx.SetStroke(stroke); ctx.LineWidth = width; ctx.Stroke();
        }
        Guide(GuideBounds(rect, null, step, roll: Roll), ready ? Green : new Color(0xC2C8D0FF), 3);
        if (Pose is { } pose)
        {
            Guide(GuideBounds(rect, pose, step, sequence.Armed, Roll), ready ? Green : new Color(0x58DEFFFF), 2);
            if (rect.Width >= 218)
            {
                ctx.BeginPath(); ctx.RoundRect(new(x - 106, rect.Bottom - 38, 212, 26), 13);
                ctx.SetFill(new Color(0x091C32DB)); ctx.Fill();
                Line($"{pose.DistanceMm / 10:F1} cm   ·   {pose.PhoneYaw:0° R;0° L;0°}   ·   {Math.Abs(pose.Elevation):F0}° {(pose.Elevation >= 0 ? "up" : "down")}",
                    rect.Bottom - 25, 13, Colors.White);
            }
        }
        ctx.Restore();
    }

    protected void BeginPreview(IContext ctx, Rect rect)
    {
        ctx.Save();
        Squircle(ctx, rect); ctx.Clip();
        ctx.SetFill(Navy); ctx.FillRect(rect);
        if (hasImage) ctx.DrawImage(image, rect);
    }

    protected static void DrawProgress(IContext ctx, NFloat x, NFloat top, int step, Func<int, string> names)
        => DrawProgress(ctx, x, top, step, names, 3, 92);

    protected static void DrawProgress(IContext ctx, NFloat x, NFloat top, int step, Func<int, string> names, int count, NFloat spacing)
    {
        for (int i = 0; i < count; i++)
        {
            var cx = x + (i - (count - 1) * .5f) * spacing;
            ctx.SetFill(i < step ? Teal : i == step ? Blue : PaleBlue);
            ctx.BeginPath(); ctx.RoundRect(new(cx - spacing / 2 + 4, top, spacing - 8, 4), 2); ctx.Fill();
            ctx.SetFill(i < step ? Teal : i == step ? Blue : Muted);
            ctx.SetFont(new Font(13, "Inter", FontWeight.SemiBold));
            ctx.FillText(names(i), new(cx, top + 20));
        }
    }

    private static void DrawTurn(IContext ctx, NFloat x, NFloat y, bool left, NFloat scale)
    {
        ctx.Save();
        ctx.Translate((x, y));
        ctx.Scale((left ? -scale : scale, scale));
        // The small lens starts at the top and ends at the outer edge.
        ctx.SetStroke(Muted); ctx.LineWidth = 2;
        ctx.BeginPath(); ctx.RoundRect(new(-61, -22, 24, 44), 5); ctx.Stroke();
        ctx.SetFill(Muted);
        ctx.BeginPath(); ctx.Arc(new(-49, -16), 2.5f, 0, MathF.Tau); ctx.Fill();
        ctx.SetStroke(Blue); ctx.LineWidth = 2.5f;
        ctx.BeginPath(); ctx.MoveTo(new(-27, -10));
        ctx.CurveTo(new(-12, -16), new(1, -8), new(1, 8));
        ctx.MoveTo(new(-6, 2)); ctx.LineTo(new(1, 10)); ctx.LineTo(new(8, 2)); ctx.Stroke();
        ctx.BeginPath(); ctx.RoundRect(new(17, -13, 46, 26), 6);
        ctx.SetFill(PaleBlue); ctx.Fill();
        ctx.BeginPath(); ctx.RoundRect(new(17, -13, 46, 26), 6); ctx.Stroke();
        ctx.SetFill(Blue);
        ctx.BeginPath(); ctx.Arc(new(56, 0), 3, 0, MathF.Tau); ctx.Fill();
        ctx.Restore();
    }

    internal static void Squircle(IContext ctx, Rect r)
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
