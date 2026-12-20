using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed class MaskReview(IImage image, MaskContours plan) : OrbitView
{
    private readonly SurfaceRaster raster = new();
    private float[] depth = [];
    private byte[] pixels = [];
    private static readonly Color Yellow = new(0xFFDC48FF), Blue = new(0x63BCFFFF),
        Green = new(0x49F498FF), Ink = new(0x0F1E2EFF);

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(320, 420);

    protected override void RenderCore(IContext ctx)
    {
        int w = (int)NFloat.Ceiling(Frame.Width), h = (int)NFloat.Ceiling(Frame.Height);
        if (w <= 0 || h <= 0) return;
        var rotation = Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
            Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
        float scale = (float)Zoom * Math.Min(w / 185f, h / 180f);
        Vector3 Project(Vector3 point)
        {
            var p = Vector3.Transform(point + new Vector3(0, -8, 24), rotation);
            return new(w * .5f + p.X * scale, h * .5f - p.Y * scale, p.Z);
        }
        if (depth.Length != w * h)
        {
            depth = new float[w * h];
            pixels = new byte[depth.Length * 4];
        }
        Array.Fill(depth, float.NegativeInfinity);
        MemoryMarshal.Cast<byte, uint>(pixels.AsSpan()).Fill(0xFF0F1E2Eu);
        raster.Draw(plan.Surface, rotation, Project, w, h, pixels, depth);
        image.LoadPixels(w, h, pixels);

        ctx.Save(); ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
        ctx.DrawImage(image, Frame);
        Point? Visible(Vector3? point)
        {
            if (point is not { } p) return null;
            var q = Project(p);
            int x = (int)MathF.Round(q.X), y = (int)MathF.Round(q.Y);
            if ((uint)x >= w || (uint)y >= h || depth[y * w + x] > q.Z + 2) return null;
            return new(Frame.Left + q.X, Frame.Top + q.Y);
        }
        void Trace(Vector3?[] curve, Color ink)
        {
            ctx.BeginPath();
            Vector3? last = null;
            foreach (var sample in curve)
            {
                if (Visible(sample) is not { } p) { last = null; continue; }
                if (last is null || Vector3.Distance(last.Value, sample!.Value) > 5) ctx.MoveTo(p);
                else ctx.LineTo(p);
                last = sample;
            }
            ctx.SetStroke(Ink); ctx.LineWidth = 4; ctx.Stroke();
            ctx.SetStroke(ink); ctx.LineWidth = 2; ctx.Stroke();
        }
        Trace(plan.Outer.Curve, new Color(0x3FEAD6FF));
        Trace(plan.Inner.Curve, new Color(0xFAA8FFFF));
        Trace(plan.Ridge, Yellow);
        void Landmarks(MaskContours.Rim rim)
        {
            for (int i = 0; i < rim.Marks.Length; i++)
            {
                if (Visible(rim.Marks[i]) is not { } p) continue;
                ctx.BeginPath(); ctx.Arc(p, i == 0 ? 6 : 4.5f, 0, MathF.Tau);
                ctx.SetFill(i switch { 0 => Yellow, 2 or 6 => Green, _ => Blue }); ctx.Fill();
                ctx.SetStroke(Ink); ctx.LineWidth = 1.5f; ctx.Stroke();
            }
        }
        Landmarks(plan.Inner); Landmarks(plan.Outer);
        ctx.Restore();
    }
}
