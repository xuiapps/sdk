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
        raster.Draw(plan.Surface, rotation, Project, w, h, pixels, depth, plan.Bridge.Vertices);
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
        Trace(plan.Bridge.Left, Green);
        Trace(plan.Bridge.Right, Green);
        Trace(plan.Ridge, Yellow);
        Color AnchorColor(Vector3 anchor)
        {
            if (anchor == plan.Inner.Marks[0] || anchor == plan.Outer.Marks[0]) return Yellow;
            if (anchor == plan.Inner.Marks[2] || anchor == plan.Inner.Marks[5] ||
                anchor == plan.Outer.Marks[2] || anchor == plan.Outer.Marks[5] ||
                anchor == plan.Inner.Pad[0] || anchor == plan.Inner.Pad[^1]) return Green;
            if (anchor == plan.Inner.LeftCorner || anchor == plan.Inner.RightCorner) return new Color(0xFAA8FFFF);
            if (anchor == plan.Outer.LeftCorner || anchor == plan.Outer.RightCorner) return new Color(0x3FEAD6FF);
            return Blue;
        }
        void Marker(Point p, Color color, NFloat radius, NFloat stroke)
        {
            ctx.BeginPath(); ctx.Arc(p, radius, 0, MathF.Tau);
            ctx.SetFill(color); ctx.Fill();
            ctx.SetStroke(Ink); ctx.LineWidth = stroke; ctx.Stroke();
        }

        ctx.BeginPath();
        foreach (var handle in plan.Handles)
        {
            if (Visible(handle.Anchor) is not { } a || Visible(handle.Control) is not { } b) continue;
            ctx.MoveTo(a); ctx.LineTo(b);
        }
        ctx.SetStroke(new Color(0x878D96FF)); ctx.LineWidth = 1; ctx.Stroke();

        void Landmarks(MaskContours.Rim rim)
        {
            void Anchor(Vector3? v, NFloat radius)
            {
                if (v is { } anchor && Visible(anchor) is { } p)
                    Marker(p, AnchorColor(anchor), radius, 1.35f);
            }
            for (int i = 0; i < rim.Marks.Length; i++)
                Anchor(rim.Marks[i], i == 0 ? 5 : 4.5f);
            Anchor(rim.LeftCorner, 3.75f);
            Anchor(rim.RightCorner, 3.75f);
            if (rim.Pad.Length > 0)
            {
                Anchor(rim.Pad[0], 3.5f);
                Anchor(rim.Pad[^1], 3.5f);
            }
        }
        Landmarks(plan.Inner); Landmarks(plan.Outer);
        foreach (var handle in plan.Handles)
        {
            if (Visible(handle.Anchor) is null || Visible(handle.Control) is not { } point) continue;
            Marker(point, AnchorColor(handle.Anchor), 2.3f, .85f);
        }
        ctx.Restore();
    }
}
