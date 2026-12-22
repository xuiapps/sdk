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
    private readonly MaskLabels labels = new(plan);
    private static readonly Color Ink = new(0x0F1E2EFF), Guide = new(0xDFE6EEFF);

    private bool preview;
    private MaskSpine.Join[] joins = [];
    private MaskBands? bands;
    private MaskTrim? trim;
    private TempleMesh? strips;
    private readonly List<HeadSurface.Triangle> displayTriangles = [];
    private Vector3?[][] projections = [];

    internal void Show(MaskTrim? curves = null, TempleMesh? mesh = null, bool preview = false)
    {
        this.preview = preview;
        trim = curves;
        joins = preview && curves is not null && plan.Spine is { } spine ? spine.Fit(curves) : [];
        bands = joins.Length == 2 && joins.All(j => j.Branches.Length == 2) ? new(plan, curves!, joins) : null;
        projections = mesh is not null ? [] : curves?.Eyes.Select(loop => loop.Select(p =>
            p is { } v ? plan.Profile.Snap(v) : null).ToArray()).ToArray() ?? [];
        strips = mesh;
        displayTriangles.Clear();
        if (mesh is not null)
        foreach (var (a, b, c, d) in mesh.Quads)
        {
            displayTriangles.Add(new(a, b, c));
            displayTriangles.Add(new(c, d, a));
        }
        InvalidateRender();
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(320, 420);

    protected override void RenderCore(IContext ctx)
    {
        int w = (int)NFloat.Ceiling(Frame.Width), h = (int)NFloat.Ceiling(Frame.Height);
        if (w <= 0 || h <= 0) return;
        int density = strips is not null && w * h < 450000 ? 2 : 1;
        w *= density;
        h *= density;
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
        if (strips is not null)
            raster.DrawSurface(strips.Points, strips.Normals, displayTriangles, rotation, Project, w, h, pixels, depth, quadEdges: true);
        else raster.Draw(plan.Surface, rotation, Project, w, h, pixels, depth);
        image.LoadPixels(w, h, pixels);

        ctx.Save(); ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
        ctx.DrawImage(image, Frame);
        Point? Visible(Vector3? point, bool handle = false)
        {
            if (point is not { } p) return null;
            var q = Project(p);
            int x = (int)MathF.Round(q.X), y = (int)MathF.Round(q.Y);
            if ((uint)x >= w || (uint)y >= h || (!handle && depth[y * w + x] > q.Z + 2)) return null;
            return new(Frame.Left + q.X / density, Frame.Top + q.Y / density);
        }
        // A free span and its junction can dip below the skin. Hide the far
        // side only when both the sample and its projection are occluded.
        Point? OnCurve(Vector3? sample, Vector3? snapped) =>
            Visible(sample) ?? (snapped is null || Visible(snapped) is not null ? Visible(sample, true) : null);

        Point? LabelPosition(Vector3? point, bool handle)
        {
            if (!handle)
            {
                foreach (var eye in plan.Eyes)
                    if (point == eye.Junction) return OnCurve(point, eye.Snapped[0]);
                foreach (var guide in plan.NoseGuides)
                    if (point == guide.Center) return OnCurve(point, guide.Snapped[guide.CenterIndex]);
            }
            return Visible(point, handle);
        }

        void Trace(Vector3?[] curve, Color ink, NFloat width, Vector3?[]? reference = null, Range? range = null)
        {
            ctx.BeginPath();
            Vector3? last = null;
            var (offset, count) = (range ?? Range.All).GetOffsetAndLength(curve.Length);
            for (int i = offset; i < offset + count; i++)
            {
                var sample = curve[i];
                var screen = reference is null ? Visible(sample) : OnCurve(sample, reference[i]);
                if (screen is not { } p) { last = null; continue; }
                // Test visibility at full resolution, but avoid sending
                // subpixel segments of the outlines to the canvas.
                if (preview && last is { } previous && i + 1 < offset + count &&
                    Vector3.DistanceSquared(previous, sample!.Value) < Math.Min(4, 2.25f / (scale * scale))) continue;
                if (last is null || Vector3.Distance(last.Value, sample!.Value) > 5) ctx.MoveTo(p);
                else ctx.LineTo(p);
                last = sample;
            }
            if (width > 1) { ctx.SetStroke(Ink); ctx.LineWidth = width + 1.5f; ctx.Stroke(); }
            ctx.SetStroke(ink); ctx.LineWidth = width; ctx.Stroke();
        }
        void NoseAnchor(MaskContours.Rim rim)
        {
            if (OnCurve(rim.Marks[0], rim.Snapped[0]) is not { } p) return;
            ctx.BeginPath(); ctx.Arc(p, 5, 0, MathF.Tau);
            ctx.SetFill(MaskLabels.Yellow); ctx.Fill();
            ctx.SetStroke(Ink); ctx.LineWidth = 1.35f; ctx.Stroke();
        }
        void PadLines(float amount)
        {
            foreach (var guide in plan.NoseGuides)
            {
                if (guide.Origin is not { } origin || Visible(guide.Center) is not { } end ||
                    Visible(origin, true) is not { } start) continue;
                ctx.BeginPath(); ctx.MoveTo(start); ctx.LineTo(end);
                ctx.SetStroke(Ink); ctx.LineWidth = 2.4f; ctx.Stroke();
                ctx.SetStroke(new Color(0xFFFFFFFF)); ctx.LineWidth = 1.2f; ctx.Stroke();
                ctx.BeginPath(); ctx.Arc(start, 2, 0, MathF.Tau);
                ctx.SetFill(new Color(0xFFFFFFFF)); ctx.Fill();
                ctx.SetStroke(Ink); ctx.LineWidth = 1; ctx.Stroke();
                if (Visible(Vector3.Lerp(origin, guide.Center, amount), true) is not { } marker) continue;
                ctx.BeginPath(); ctx.Arc(marker, 3, 0, MathF.Tau);
                ctx.SetFill(MaskLabels.Pad); ctx.Fill();
                ctx.SetStroke(Ink); ctx.LineWidth = 1; ctx.Stroke();
            }
        }
        if (strips is not null)
        {
            var gray = new Color(0x939DAAFF);
            void Guides(MaskContours.Rim rim)
            {
                int Index(int mark) => Array.IndexOf(rim.Curve, rim.Marks[mark]);
                Trace(rim.Curve, gray, 1.5f, range: Index(3)..(Index(4) + 1));
                Trace(rim.Curve, gray, 1.5f, range: ..(Index(1) + 1));
                Trace(rim.Curve, gray, 1.5f, range: Index(6)..);
            }
            Guides(plan.Outer);
            Guides(plan.Inner);
            Trace(plan.Ridge, Guide, 1);
            // The chosen eye curves bound the innermost band.
            if (trim is not null)
            for (int i = 0; i < trim.Eyes.Length; i++)
            {
                var loop = trim.Eyes[i];
                bool left = plan.Eyes[i].Side > 0;
                int brow = Array.IndexOf(loop, plan.Inner.Marks[left ? 3 : 4]);
                int cheek = Array.IndexOf(loop, plan.Inner.Marks[left ? 1 : 6]);
                Trace(loop, new Color(0xFAA8FFFF), 1.25f, range: brow..);
                Trace(loop, new Color(0xFAA8FFFF), 1.25f, range: ..(cheek + 1));
            }
            foreach (int pole in new[] { strips.ForeheadPole, strips.NosePole })
            {
                if (pole < 0 || Visible(strips.Points[pole]) is not { } p) continue;
                ctx.BeginPath(); ctx.Arc(p, 3.5f, 0, MathF.Tau);
                ctx.SetFill(MaskLabels.Cut); ctx.Fill();
                ctx.SetStroke(Ink); ctx.LineWidth = 1; ctx.Stroke();
            }
            labels.Draw(ctx, Frame, Zoom, LabelPosition, majorOnly: true);
            ctx.Restore();
            return;
        }
        if (!preview)
        {
            foreach (var circle in plan.EyeCircles)
                Trace(circle, new Color(0xFFFFFFFF), 1.4f);
        }
        if (trim is not null)
        {
            if (bands is not null)
            {
                foreach (var line in bands.AroundMask)
                    Trace(line.Curve, new Color(0x3FEAD6FF), 1.15f, line.Reference);
                foreach (var line in bands.AroundEyes)
                    Trace(line.Curve, new Color(0xFAA8FFFF), 1.15f, line.Reference);
            }
            if (plan.Spine is { } spine)
                Trace(spine.Ridge.Curve, MaskLabels.Yellow, 1.8f, spine.Ridge.Reference);
            foreach (var join in joins)
            foreach (var arm in join.Branches)
                Trace(arm.Path.Curve, MaskLabels.Cut, 1.8f, arm.Path.Reference);
            Trace(trim.Outer, new Color(0x3FEAD6FF), 2, plan.Outer.Snapped);
            for (int i = 0; i < trim.Eyes.Length; i++)
                Trace(trim.Eyes[i], new Color(0xFAA8FFFF), 2, projections[i]);
            if (preview)
            {
                NoseAnchor(plan.Inner);
                NoseAnchor(plan.Outer);
                foreach (var join in joins)
                {
                    if (join.Branches.Length == 0 || OnCurve(join.Point, join.Reference) is not { } p) continue;
                    ctx.BeginPath(); ctx.Arc(p, 4.5f, 0, MathF.Tau);
                    ctx.SetFill(MaskLabels.Cut); ctx.Fill();
                    ctx.SetStroke(Ink); ctx.LineWidth = 1.35f; ctx.Stroke();
                }
            }
            else PadLines(trim.PadAmount);
            ctx.Restore();
            return;
        }
        void Section(MaskContours.Segment[] cuts)
        {
            foreach (var (a, b) in cuts)
            {
                if (Visible(a) is not { } p || Visible(b) is not { } q) continue;
                ctx.MoveTo(p); ctx.LineTo(q);
            }
        }
        ctx.BeginPath();
        Section(plan.EyeLevel);
        Section(plan.LeftEye);
        Section(plan.RightEye);
        ctx.SetStroke(Guide); ctx.LineWidth = 1; ctx.Stroke();
        Trace(plan.Ridge, Guide, 1);
        Trace(plan.Outer.Curve, new Color(0x3FEAD6FF), 2, plan.Outer.Snapped);
        foreach (var eye in plan.Eyes)
            Trace(eye.Loop, new Color(0xFAA8FFFF), 2, eye.Snapped);
        foreach (var crossing in plan.Inner.Crossings)
            Trace(plan.Inner.Curve, new Color(0x939DAAFF), 3.5f, plan.Inner.Snapped, crossing);
        foreach (var guide in plan.NoseGuides)
        {
            var color = guide.IsPad ? MaskLabels.Pad : MaskLabels.Cut;
            Trace(guide.Curve, color, 2, guide.Snapped);
            if (!guide.IsPad) continue;
            if (OnCurve(guide.Curve[^1], guide.Snapped[^1]) is not { } p) continue;
            ctx.BeginPath(); ctx.Arc(p, 2.5f, 0, MathF.Tau);
            ctx.SetFill(color); ctx.Fill();
            ctx.SetStroke(Ink); ctx.LineWidth = 1; ctx.Stroke();
        }
        PadLines(1);
        labels.Draw(ctx, Frame, Zoom, LabelPosition);
        ctx.Restore();
    }
}
