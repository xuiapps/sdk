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

    private ForeheadCurves? forehead;
    private MaskTrim? trim;
    private TempleMesh? strips;
    private readonly List<HeadSurface.Triangle> displayTriangles = [];
    private Vector3?[][] projections = [];

    internal void Show(MaskTrim? curves = null, TempleMesh? mesh = null, bool preview = false)
    {
        forehead = curves is not null && mesh is null && preview ? new(plan, curves) : null;
        trim = curves;
        projections = mesh is not null || preview ? [] : curves?.Eyes.Select(loop => loop.Select(p =>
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
        if (forehead is not null)
        {
            DrawForehead(ctx, forehead, rotation);
            return;
        }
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
                if (last is null || Vector3.Distance(last.Value, sample!.Value) > 5) ctx.MoveTo(p);
                else ctx.LineTo(p);
                last = sample;
            }
            if (width > 1) { ctx.SetStroke(Ink); ctx.LineWidth = width + 1.5f; ctx.Stroke(); }
            ctx.SetStroke(ink); ctx.LineWidth = width; ctx.Stroke();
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
        foreach (var circle in plan.EyeCircles)
            Trace(circle, new Color(0xFFFFFFFF), 1.4f);
        if (trim is not null)
        {
            Trace(trim.Outer, new Color(0x3FEAD6FF), 2, plan.Outer.Snapped);
            for (int i = 0; i < trim.Eyes.Length; i++)
                Trace(trim.Eyes[i], new Color(0xFAA8FFFF), 2, projections[i]);
            PadLines(trim.PadAmount);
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

    private void DrawForehead(IContext ctx, ForeheadCurves curves, Matrix4x4 rotation)
    {
        var c = curves.Corners;
        var center = (c[0] + c[1] + c[4] + c[5]) / 4;
        float scale = (float)Zoom * Math.Min((float)Frame.Width / 94, (float)Frame.Height / 100);
        Point Project(Vector3 v)
        {
            var p = Vector3.Transform(v - center, rotation);
            return new(Frame.Center.X + scale * p.X, Frame.Center.Y - scale * p.Y);
        }
        ctx.Save();
        ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
        ctx.SetFill(Ink); ctx.FillRect(Frame);
        var mint = new Color(0x3FEAD6FF);
        var pink = new Color(0xFAA8FFFF);
        void Stroke(Color color, NFloat width)
        {
            ctx.SetStroke(color); ctx.LineWidth = width; ctx.Stroke();
        }
        void Draw(ForeheadCurves.Pair pair, Color color, NFloat width)
        {
            var (a, b) = pair;
            ctx.BeginPath(); ctx.MoveTo(Project(a.A));
            ctx.CurveTo(Project(a.B), Project(a.C), Project(a.D));
            ctx.CurveTo(Project(b.B), Project(b.C), Project(b.D));
            Stroke(color, width);
        }
        ctx.BeginPath();
        void Cap(int a, int b) { ctx.MoveTo(Project(c[a])); ctx.LineTo(Project(c[b])); }
        Cap(0, 2); Cap(1, 3); Cap(4, 5);
        Stroke(Guide, 1.4f);
        foreach (var edge in curves.Boundaries)
        {
            ctx.BeginPath(); ctx.MoveTo(Project(edge[0]!.Value));
            for (int i = 1; i < edge.Length; i++) ctx.LineTo(Project(edge[i]!.Value));
            Stroke(edge == curves.Boundaries[0] ? mint : pink, 2.2f);
        }
        foreach (var line in curves.Axes) Draw(line, Guide, 1.1f);
        foreach (var line in curves.Across) Draw(line, mint, 1.45f);
        foreach (var line in curves.Turns) Draw(line, pink, 1.45f);
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Center;
        ctx.SetFont(new Font(11, "Inter", FontWeight.SemiBold));
        string[] names = ["RTO", "LTO", "RTI", "LTI", "RJ", "LJ"];
        for (int i = 0; i < c.Length; i++)
        {
            var p = Project(c[i]);
            ctx.SetFill(i < 4 ? new Color(0x63BCFFFF) : MaskLabels.Pad);
            ctx.BeginPath(); ctx.Arc(p, 3.8f, 0, MathF.Tau); ctx.Fill();
            ctx.FillText(names[i], new(p.X + (i % 2 == 0 ? -18 : 18), p.Y + (i < 2 ? -10 : 10)));
        }
        ctx.BeginPath(); ctx.Arc(Project(curves.Pole), 4, 0, MathF.Tau);
        ctx.SetFill(MaskLabels.Cut); ctx.Fill(); Stroke(Ink, 1);
        ctx.Restore();
    }
}
