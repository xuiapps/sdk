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
    private float[] depth = [], skinDepth = [];
    private byte[] pixels = [];
    private readonly MaskLabels labels = new(plan);
    private static readonly Color Ink = new(0x0F1E2EFF), Guide = new(0xDFE6EEFF);

    private bool preview;
    internal enum FaceDisplay { Hidden, Overlay, DepthTest }
    private FaceDisplay faceDisplay;
    private MaskSpine.Join[] joins = [];
    internal MaskBands? Bands { get; private set; }
    private MaskTrim? trim;
    private TempleMesh? strips;
    private NoseCover? fittedCover;
    internal bool Finished { get; private set; }
    internal NoseCover? Cover { get; private set; }
    private readonly List<HeadSurface.Triangle> displayTriangles = [];
    private Vector3?[][] projections = [];
    private bool mirror;
    private MaskLenses? lenses;
    internal MaskLenses.Lens[] Rims { get; private set; } = [];

    private MaskContours.Segment[][] faceClearance = [];
    internal bool ShowLoftEdges { get; set; } = true;
    internal bool ShowLensDiagnostics { get; set; }
    internal MaskOptics? Optics { get; private set; }
    internal HeadsetShell? Shell { get; private set; }
    internal ScreenGuide? Screen { get; private set; }
    private LensField.Overlay[] fields = [];

    private float roll;
    private bool Rolling => ShowLensDiagnostics && roll < 1 && Optics is { } glass &&
        (glass.Eyes[0].Probe is not null || glass.Eyes[1].Probe is not null);

    internal void ShowOptics(MaskOptics? optics)
    {
        if (optics is not null && Optics?.Eyes[0].Probe != optics.Eyes[0].Probe) roll = 0;
        Optics = optics;
        if (optics?.Loft is { } loft) Cover = fittedCover?.ForDisplay(loft.Mask, optics.Plane);
        InvalidateRender();
    }

    private List<TempleMesh.Quad>? tintedTopology;
    private static readonly Vector3 Graphite = new(77, 81, 87);
    private Vector3 tint;
    private Matrix4x4? projection;
    private Vector3? pivot;
    private float orbitSpan = 185;
    private bool Square => mirror || pivot.HasValue;
    protected override bool CanOrbit => !mirror;
    protected override bool InertialOrbit => pivot.HasValue;

    internal void SelectScreen(ScreenGuide.Phone? phone, bool showShell = false, int distance = ScreenGuide.DefaultDistance)
    {
        Screen = phone is { } display ? new ScreenGuide(Optics!.Plane, display, distance) : null;
        if (Optics?.Loft is { } loft)
        {
            Cover = fittedCover?.ForDisplay(loft.Mask, Optics.Plane, distance);
            if (pivot.HasValue) CenterOrbit(loft);
        }
        Shell = null;
        if (showShell && Screen != null && Optics?.Loft?.Grids.Count == 2 && Cover != null)
        {
            try { Shell = new HeadsetShell(Optics, Screen, plan, Cover); }
            catch (InvalidDataException) { /* Leave the guides available for an incomplete fit. */ }
        }
        InvalidateRender();
    }

    internal void Finish()
    {
        Finished = true;
        InvalidateRender();
    }

    internal void Inspect()
    {
        mirror = false;
        projection = null;
        faceDisplay = FaceDisplay.Hidden;
        CenterOrbit(Optics!.Loft!);
        InvalidateRender();
    }

    private void CenterOrbit(LensLoft loft)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        var points = loft.Mask.Points.Concat(loft.Points).Concat(Screen?.Outside ?? []);
        foreach (var p in points)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        pivot = (min + max) / 2;
        orbitSpan = Math.Max(185, 2.15f * points.Max(p => Vector3.Distance(pivot.Value, p)));
    }
    private float? revealTime;
    internal float TraceProgress => Math.Min(1, (revealTime ?? 2.5f) / 2.5f);
    internal bool Revealing => TraceProgress < 1;

    internal void Reveal(MaskFitting scan, Matrix4x4? pose)
    {
        mirror = true;
        projection = pose;
        lenses = scan.Lenses;
        Screen = new ScreenGuide(lenses.Plane, ScreenGuide.ProMax);
        Rims = scan.Rims;
        fields = scan.Fields;
        faceClearance = scan.FaceClearance;
        trim = scan.Curves;
        projections = scan.Projections;
        revealTime = 0;
        InvalidateRender();
    }

    internal void Advance(float seconds, Matrix4x4? pose)
    {
        if (pose.HasValue) projection = pose;
        if (!Revealing && !Rolling && !pose.HasValue) return;
        if (Rolling) roll = Math.Min(1, roll + seconds);
        if (Revealing) revealTime += seconds;
        InvalidateRender();
    }

    internal void Show(MaskTrim? curves = null, TempleMesh? mesh = null, bool preview = false,
        FaceDisplay face = FaceDisplay.Hidden, MaskOptics? optics = null, NoseCover? cover = null)
    {
        revealTime = null;
        Screen = null;
        Optics = optics;
        fields = [];
        this.preview = preview;
        faceDisplay = face;
        trim = curves;
        joins = preview && curves is not null && plan.Spine is { } spine ? spine.Fit(curves) : [];
        Bands = joins.Length == 2 && joins.All(j => j.Branches.Length == 2) ? new(plan, curves!, joins) : null;
        projections = mesh is not null ? [] : curves?.ProjectEyes(plan) ?? [];
        if (mesh is not null && tintedTopology != mesh.Quads)
        {
            tint = MaskTone.Sample(plan, mesh);
            tintedTopology = mesh.Quads;
        }
        strips = mesh;
        fittedCover = cover;
        Cover = optics?.Loft is { } loft ? cover?.ForDisplay(loft.Mask, optics.Plane) : cover;
        displayTriangles.Clear();
        if (mesh is not null)
        foreach (var (a, b, c, d) in mesh.Quads)
        {
            displayTriangles.Add(new(a, b, c));
            displayTriangles.Add(new(c, d, a));
        }
        InvalidateRender();
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) =>
        Square && NFloat.IsFinite(available.Width) ? new(available.Width, available.Width) : new(320, 420);

    protected override void RenderCore(IContext ctx)
    {
        var side = NFloat.Floor(NFloat.Min(Frame.Width, Frame.Height));
        var rect = Square ? new Rect(Frame.Center.X - side / 2, Frame.Top, side, side) : Frame;
        if (rect.Width <= 0 || rect.Height <= 0) return;
        int w = mirror ? MaskReveal.Side : (int)NFloat.Ceiling(rect.Width);
        int h = mirror ? MaskReveal.Side : (int)NFloat.Ceiling(rect.Height);
        int density = !mirror && w * h < 450000 ? 2 : 1;
        w *= density;
        h *= density;
        var rotation = Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
            Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
        float scale = (float)Zoom * Math.Min(w / orbitSpan, h / 180f);
        Vector3 Project(Vector3 point)
        {
            if (mirror) return MaskReveal.Project(point, projection);
            var p = Vector3.Transform(point - (pivot ?? new Vector3(0, 8, -24)), rotation);
            return new(w * .5f + p.X * scale, h * .5f - p.Y * scale, p.Z);
        }
        if (depth.Length != w * h)
        {
            depth = new float[w * h];
            pixels = new byte[depth.Length * 4];
        }
        Array.Fill(depth, float.NegativeInfinity);
        MemoryMarshal.Cast<byte, uint>(pixels.AsSpan()).Fill(0xFF0F1E2Eu);
        if (strips is null || faceDisplay != FaceDisplay.Hidden)
            raster.Draw(plan.Surface, rotation, Project, w, h, pixels, depth);
        float wire = Finished ? 0 : .65f * w / (float)rect.Width;
        if (strips is not null)
        {
            // Keep the fitted front visible where it sits just under the scan.
            // Back faces still test against the skin, even before adding glass.
            if (faceDisplay == FaceDisplay.Overlay)
            {
                if (skinDepth.Length != depth.Length) skinDepth = new float[depth.Length];
                depth.CopyTo(skinDepth, 0);
                Array.Fill(depth, float.NegativeInfinity);
            }
            var fitted = Optics?.Loft?.Mask ?? strips;
            var material = Optics?.Loft is null ? tint : Graphite;
            raster.DrawSurface(fitted.Points, fitted.Normals, displayTriangles, rotation, Project,
                w, h, pixels, depth, material, wire,
                faceDisplay == FaceDisplay.Overlay ? skinDepth : null, twoSided: pivot.HasValue,
                weights: Finished ? null : Optics?.Loft?.MaskWeights, graphite: Finished);
            if (Cover is { } cover)
                raster.DrawSurface(cover.Points, cover.Normals, cover.Faces, rotation, Project,
                    w, h, pixels, depth, material, wire,
                    faceDisplay == FaceDisplay.Overlay ? skinDepth : null,
                    twoSided: pivot.HasValue, outlines: cover.Outlines, overrun: Finished ? null : cover.Overrun, graphite: Finished);
        }
        if (Optics is { } optics)
        {
            // The fitted patch overlays the face. The lenses
            // must still disappear behind the nose on the far side.
            if (faceDisplay == FaceDisplay.Overlay)
                for (int i = 0; i < depth.Length; i++) depth[i] = Math.Max(depth[i], skinDepth[i]);
            if (optics.Loft is { } loft)
                raster.DrawSurface(loft.Points, loft.Normals, loft.Faces, rotation, Project,
                    w, h, pixels, depth, Graphite, ShowLoftEdges ? wire : 0,
                    twoSided: pivot.HasValue, outlines: loft.Outlines,
                    weights: Finished ? null : loft.LoftWeights, graphite: Finished);
            if (Shell is { } shell)
                raster.DrawSurface(shell.Points, shell.Normals, shell.Faces, rotation, Project,
                    w, h, pixels, depth, Graphite, 0, twoSided: true, graphite: Finished);
            raster.DrawGlass(optics.Glass, optics.Caps, optics.Edges, Project, w, h, pixels, depth, Finished);
        }
        image.LoadPixels(w, h, pixels);

        ctx.Save();
        if (Square) FaceGuide.Squircle(ctx, rect);
        else { ctx.BeginPath(); ctx.Rect(rect); }
        ctx.Clip();
        ctx.DrawImage(image, rect);
        Point? Visible(Vector3? point, bool handle = false, bool skin = false)
        {
            if (point is not { } p) return null;
            var q = Project(p);
            int x = (int)MathF.Round(q.X), y = (int)MathF.Round(q.Y);
            var buffer = skin && faceDisplay == FaceDisplay.Overlay ? skinDepth : depth;
            if ((uint)x >= w || (uint)y >= h || (!handle && buffer[y * w + x] > q.Z + 2)) return null;
            return new(rect.Left + q.X * rect.Width / w, rect.Top + q.Y * rect.Height / h);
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

        void Trace(Vector3?[] curve, Color ink, NFloat width, Vector3?[]? reference = null, Range? range = null,
            float reach = float.PositiveInfinity, bool vertical = false)
        {
            ctx.BeginPath();
            Vector3? last = null;
            var (offset, count) = (range ?? Range.All).GetOffsetAndLength(curve.Length);
            for (int i = offset; i < offset + count; i++)
            {
                var sample = curve[i];
                if (sample is { } v && (vertical ? Math.Abs(v.Y) : Across(v)) > reach)
                {
                    last = null;
                    continue;
                }
                var screen = reference is null ? Visible(sample) : OnCurve(sample, reference[i]);
                if (screen is not { } p) { last = null; continue; }
                // Test visibility at full resolution, but avoid sending
                // subpixel segments of the outlines to the canvas.
                if ((preview || revealTime.HasValue) && last is { } previous && i + 1 < offset + count &&
                    Vector3.DistanceSquared(previous, sample!.Value) < Math.Min(4, 2.25f / (scale * scale))) continue;
                if (last is null || Vector3.Distance(last.Value, sample!.Value) > 5) ctx.MoveTo(p);
                else ctx.LineTo(p);
                last = sample;
            }
            if (!preview && width > 1) { ctx.SetStroke(Ink); ctx.LineWidth = width + 1.5f; ctx.Stroke(); }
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
        void ClosedPath(Vector3[] curve)
        {
            bool start = true;
            for (int i = 0; i <= curve.Length; i++)
            {
                if (Visible(curve[i % curve.Length]) is not { } p) { start = true; continue; }
                if (start) ctx.MoveTo(p); else ctx.LineTo(p);
                start = false;
            }
        }

        void DrawFields()
        {
            void ClipRim(Vector3[] rim)
            {
                ctx.BeginPath();
                for (int i = 0; i < rim.Length; i++)
                {
                    var q = Project(rim[i]);
                    var p = new Point(rect.Left + q.X * rect.Width / w, rect.Top + q.Y * rect.Height / h);
                    if (i == 0) ctx.MoveTo(p); else ctx.LineTo(p);
                }
                ctx.ClosePath();
                ctx.Clip();
            }

            for (int eye = 0; eye < fields.Length; eye++)
            {
                var rim = Rims[eye].Outline;
                var field = fields[eye];
                ctx.Save();
                ClipRim(rim);
                var blue = new Color(0x49B6FFFF);
                if (Visible(field.Center) is { } center)
                {
                    ctx.BeginPath(); ctx.Arc(center, .85f, 0, MathF.Tau);
                    ctx.SetFill(blue); ctx.Fill();
                }
                ctx.BeginPath();
                foreach (var ring in field.Rings) ClosedPath(ring);
                ctx.SetStroke(blue); ctx.LineWidth = .55f; ctx.Stroke();

                // Keep the entire stroke inside the shared field.
                ClipRim(field.Overlap);
                ctx.BeginPath();
                ClosedPath(field.Overlap);
                ctx.SetStroke(new Color(0x1675FFFF)); ctx.LineWidth = 3.6f; ctx.Stroke();
                ctx.Restore();
            }
        }
        if (pivot.HasValue && Shell == null && Screen is { } screen)
        {
            void Outline(Vector3[] rim, Color color, NFloat width)
            {
                ctx.BeginPath();
                ClosedPath(rim);
                ctx.SetStroke(color);
                ctx.LineWidth = width;
                ctx.Stroke();
            }
            Outline(screen.Outside, new Color(0xFFAB43FF), 1.8f);
            foreach (var opening in screen.Openings)
                Outline(opening, new Color(0xFFE581FF), 1.15f);
        }
        if (ShowLensDiagnostics && Optics is { } glass)
        {
            foreach (var lens in glass.Eyes)
            {
                ctx.SetStroke(Colors.White);
                ctx.LineCap = LineCap.Round;
                for (int level = 0; level < lens.Sections.Length; level++)
                {
                    if (lens.Sections[level].Length == 0) continue;
                    ctx.BeginPath();
                    Vector3? lastEnd = null;
                    foreach (var segment in lens.Sections[level])
                    {
                        if (Visible(segment.A, skin: true) is not { } a ||
                            Visible(segment.B, skin: true) is not { } b) continue;
                        if (lastEnd != segment.A) ctx.MoveTo(a);
                        ctx.LineTo(b);
                        lastEnd = segment.B;
                    }
                    ctx.LineWidth = 1.25f - .2f * level;
                    ctx.Stroke();
                }
                DrawContacts(lens.Contacts);
                Point? previous = null;
                foreach (var hit in lens.Limits.Hits)
                {
                    if (Visible(hit, skin: true) is not { } point) continue;
                    // Leave space between dots on densely sampled runs.
                    if (previous is { } last)
                    {
                        var dx = last.X - point.X;
                        var dy = last.Y - point.Y;
                        if (dx * dx + dy * dy < 36) continue;
                    }
                    ctx.BeginPath(); ctx.Arc(point, 2, 0, MathF.Tau);
                    ctx.SetFill(new Color(0xFF414BFF)); ctx.Fill();
                    ctx.SetStroke(Colors.White); ctx.LineWidth = .7f; ctx.Stroke();
                    previous = point;
                }
            }

            void DrawBrow(LensProbe.Fan fan)
            {
                var blue = new Color(0x43CCFFFF);
                if (fan.Used > 0 && Visible(fan.A, skin: true) is { } a && Visible(fan.B, skin: true) is { } b)
                {
                    ctx.BeginPath(); ctx.MoveTo(a); ctx.LineTo(b);
                    ctx.SetStroke(Ink); ctx.LineWidth = 2.8f; ctx.Stroke();
                    ctx.SetStroke(blue); ctx.LineWidth = 1.5f; ctx.Stroke();
                }
                for (int i = 0; i < fan.Hits.Length; i++)
                {
                    if (Visible(fan.Hits[i].Projected, skin: true) is not { } p) continue;
                    bool used = i >= fan.First && i < fan.First + fan.Used;
                    ctx.BeginPath(); ctx.Arc(p, used ? 1.9f : 1.25f, 0, MathF.Tau);
                    ctx.SetFill(used ? blue : Guide); ctx.Fill();
                    ctx.SetStroke(Ink); ctx.LineWidth = .65f; ctx.Stroke();
                }
            }

            void DrawProbe(LensProbe ball)
            {
                var path = ball.Path;
                float position = roll * (2 - roll) * (path.Length - 1);
                int i = (int)position;
                var center = Vector3.Lerp(path[i], path[Math.Min(i + 1, path.Length - 1)], position - i);
                if (Visible(center, skin: true) is not { } p) return;

                // Project the sphere silhouette at its current depth. Its
                // radius stays circular when the lens plane turns edge-on.
                var q = Project(center);
                float Axis(Vector3 axis)
                {
                    var v = Project(center + LensProbe.Radius * axis) - q;
                    return v.X * v.X + v.Y * v.Y;
                }
                var r = MathF.Sqrt(.5f * (Axis(Vector3.UnitX) + Axis(Vector3.UnitY) + Axis(Vector3.UnitZ))) * rect.Width / w;
                var gold = new Color(0xFFBD27FF);
                ctx.BeginPath(); ctx.Arc(p, r, 0, MathF.Tau);
                ctx.SetFill(new Color(0xFFBD2755)); ctx.Fill();
                ctx.SetStroke(Ink); ctx.LineWidth = 2.4f; ctx.Stroke();
                ctx.SetStroke(gold); ctx.LineWidth = 1.5f; ctx.Stroke();
                ctx.BeginPath(); ctx.Arc(p, 1.6f, 0, MathF.Tau);
                ctx.SetFill(gold); ctx.Fill();
                if (roll < 1) return;
                foreach (var hit in ball.Contacts)
                {
                    if (Visible(hit, skin: true) is not { } point) continue;
                    ctx.BeginPath(); ctx.Arc(point, 2.1f, 0, MathF.Tau);
                    ctx.SetFill(new Color(0x36FCCCFF)); ctx.Fill();
                    ctx.SetStroke(Ink); ctx.LineWidth = .8f; ctx.Stroke();
                }
            }

            void DrawContacts(MaskLenses.Contact?[] contacts)
            {
                ctx.LineCap = LineCap.Round;
                for (int i = 0; i < contacts.Length; i++)
                {
                    if (contacts[i] is not { } hit || Visible(hit.Skin, skin: true) is not { } point) continue;
                    Point? Neighbor(int index) =>
                        contacts[index] is { } other && other.AtLimit == hit.AtLimit &&
                        Vector3.DistanceSquared(hit.Skin, other.Skin) <= 2.25f
                            ? Visible(other.Skin, skin: true) : null;

                    var next = Neighbor((i + 1) % contacts.Length);
                    if (next is null && Neighbor((i + contacts.Length - 1) % contacts.Length) is not null) continue;
                    float t = Math.Clamp((hit.Gap - MaskLenses.Clearance) / (MaskLenses.NearLimit - MaskLenses.Clearance), 0, 1);
                    Color color = hit.AtLimit ? new(0xFF6700FF) :
                        new(Math.Min(1, 1.25f * (1 - t)), Math.Min(1, .71f + .9f * t), .04f + .45f * t, 1f);
                    ctx.BeginPath();
                    if (next is { } b)
                    {
                        ctx.MoveTo(point); ctx.LineTo(b);
                        ctx.SetStroke(color); ctx.LineWidth = hit.AtLimit ? 4 : 2.8f; ctx.Stroke();
                    }
                    else
                    {
                        ctx.Arc(point, hit.AtLimit ? 2.7f : 1.5f, 0, MathF.Tau);
                        ctx.SetFill(color); ctx.Fill();
                    }
                }
            }

            // A solid dip and a larger hollow projection stay distinguishable
            // even when looking directly down the plane normal.
            if (plan.NoseDip is { } dip && Visible(dip, skin: true) is { } root &&
                Visible(glass.ProjectDip(dip), true) is { } projected)
            {
                var red = new Color(0xF41D35FF);
                ctx.BeginPath(); ctx.MoveTo(root); ctx.LineTo(projected);
                ctx.SetStroke(red); ctx.LineWidth = 1; ctx.Stroke();
                ctx.BeginPath(); ctx.Arc(root, 2.7f, 0, MathF.Tau);
                ctx.SetFill(red); ctx.Fill();
                ctx.SetStroke(Colors.White); ctx.LineWidth = .8f; ctx.Stroke();
                ctx.BeginPath(); ctx.Arc(projected, 5, 0, MathF.Tau);
                ctx.SetStroke(Colors.White); ctx.LineWidth = 3; ctx.Stroke();
                ctx.SetStroke(red); ctx.LineWidth = 1.7f; ctx.Stroke();
            }
            foreach (var lens in glass.Eyes)
            {
                if (lens.Probe is { } ball) DrawProbe(ball);
                if (!Rolling && lens.Limits.Brow is { } fan) DrawBrow(fan);
            }
        }
        if (strips is not null)
        {
            if (strips.ForeheadPole >= 0)
            {
                ctx.Restore();
                return;
            }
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
            labels.Draw(ctx, Frame, Zoom, LabelPosition, majorOnly: true);
            ctx.Restore();
            return;
        }
        static float Across(Vector3 p) => Math.Abs(p.X) + Math.Max(0, -p.Z);
        if (revealTime is { } time)
        {
            float Sweep(float start, float duration, float span)
            {
                float t = Math.Clamp((time - start) / duration, 0, 1);
                return t >= 1 ? float.PositiveInfinity : span * t * t * (3 - 2 * t);
            }
            if (time > 1.5f)
            {
                float span = Sweep(1.5f, 1, 140);
                for (int mm = 1; mm < faceClearance.Length; mm++)
                {
                    if (faceClearance[mm].Length == 0) continue;
                    ctx.BeginPath();
                    Section(faceClearance[mm], span);
                    ctx.SetStroke(Colors.White);
                    ctx.LineWidth = mm % 5 == 0 ? .85f : .45f;
                    ctx.Stroke();
                }
            }
            float horizontal = Sweep(0, 1, 160);
            float vertical = Sweep(0, 1, 82);
            ctx.BeginPath();
            Section(plan.EyeLevel, horizontal);
            Section(plan.LeftEye, vertical, true);
            Section(plan.RightEye, vertical, true);
            ctx.SetStroke(Colors.White); ctx.LineWidth = 1.2f; ctx.Stroke();
            if (time > 1)
                Trace(plan.Ridge, Colors.White, 1, reach: Sweep(1, .5f, 80), vertical: true);
            if (time > 1.5f && trim is not null)
            {
                float reach = Sweep(1.5f, 1, 140);
                Trace(trim.Outer, new Color(0x3FEAD6FF), 2, plan.Outer.Snapped, reach: reach);
                for (int i = 0; i < trim.Eyes.Length; i++)
                    Trace(trim.Eyes[i], new Color(0xFAA8FFFF), 2, projections[i], reach: reach);
            }
            if (time > 1.5f && lenses is not null)
            {
                var green = new Color(0x25ED76FF);
                float progress = Math.Min(1, Sweep(1.5f, 1, 1));
                Point At(Vector3 point)
                {
                    var p = Project(point);
                    return new(rect.Left + p.X * rect.Width / w, rect.Top + p.Y * rect.Height / h);
                }
                void Dot(Vector3 point, Color color, NFloat radius)
                {
                    ctx.BeginPath(); ctx.Arc(At(point), radius, 0, MathF.Tau);
                    ctx.SetFill(color); ctx.Fill();
                    ctx.SetStroke(Colors.White); ctx.LineWidth = .55f; ctx.Stroke();
                }
                if (Screen is { } display)
                {
                    var gray = new Color(0xB0B7C1FF);
                    ctx.BeginPath();
                    ctx.MoveTo(At(display.Outside[0]));
                    for (int i = 1; i <= progress * display.Outside.Length; i++)
                        ctx.LineTo(At(display.Outside[i % display.Outside.Length]));
                    ctx.SetStroke(gray); ctx.LineWidth = 1.65f; ctx.Stroke();
                    // Only the forward sections reach the phone. Emphasize the
                    // intersection so it can be seen even in a frontal view.
                    ctx.BeginPath();
                    Section(faceClearance[(int)ScreenGuide.DefaultDistance], Sweep(1.5f, 1, 140));
                    ctx.SetStroke(gray); ctx.LineWidth = 2.5f; ctx.Stroke();
                }
                if (progress >= 1 && !ShowLensDiagnostics) DrawFields();
                foreach (var lens in Rims)
                {
                    var edge = lens.Outline;
                    int count = (int)(progress * edge.Length);
                    if (count > 0)
                    {
                        ctx.BeginPath(); ctx.MoveTo(At(edge[0]));
                        for (int i = 1; i <= count; i++) ctx.LineTo(At(edge[i % edge.Length]));
                        ctx.SetStroke(green); ctx.LineWidth = 1.7f; ctx.Stroke();
                        // A nominal 4 mm pupil and the lens cross share the
                        // gaze axis. Project in 3D so they separate in profile.
                        var plane = lenses.Plane;
                        var pupil = lenses.Pupil(plan.Surface, Math.Sign(lens.Center.X));
                        ctx.BeginPath();
                        for (int i = 0; i <= 32; i++)
                        {
                            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 32);
                            var p = At(pupil + 2 * (plane.Across * cos + plane.Up * sin));
                            if (i == 0) ctx.MoveTo(p); else ctx.LineTo(p);
                        }
                        ctx.SetStroke(Colors.White); ctx.LineWidth = 1; ctx.Stroke();
                        var center = At(plane.ToHead(plane.Project(pupil)));
                        // Leave the blue zero-degree marker visible inside the cross.
                        ctx.BeginPath();
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            ctx.MoveTo(new(center.X + sign, center.Y)); ctx.LineTo(new(center.X + 3 * sign, center.Y));
                            ctx.MoveTo(new(center.X, center.Y + sign)); ctx.LineTo(new(center.X, center.Y + 3 * sign));
                        }
                        ctx.SetStroke(green); ctx.LineWidth = 1.5f; ctx.Stroke();
                    }
                    if (!ShowLensDiagnostics) continue;
                    ctx.BeginPath();
                    for (int i = 0; i < count; i += 4)
                    {
                        ctx.MoveTo(At(edge[i]));
                        ctx.LineTo(At(LensRefinement.CombTip(edge, i)));
                    }
                    ctx.SetStroke(new Color(0xFFCE62FF)); ctx.LineWidth = .65f; ctx.Stroke();
                    for (int i = 0; i < count; i += MaskLenses.Steps / 8)
                        Dot(edge[i], green, 2);
                    for (int i = 0; i < (int)(progress * MaskLenses.Steps); i++)
                        if (lens.Limits.Hits[i] is { } hit) Dot(hit, new Color(0xFF414BFF), 1.6f);
                }
            }
            // The zero plane stays readable even when it coincides with the green rim.
            if (time > 1.5f && faceClearance[0].Length > 0)
            {
                ctx.BeginPath();
                Section(faceClearance[0], Sweep(1.5f, 1, 140));
                ctx.SetStroke(new Color(0xFF2020FF)); ctx.LineWidth = 2; ctx.Stroke();
            }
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
            if (Bands is { } bands)
            {
                foreach (var line in bands.AroundMask)
                    Trace(line.Curve, new Color(0x3FEAD6FF), .8f, line.Reference);
                foreach (var line in bands.AroundEyes)
                    Trace(line.Curve, new Color(0xFAA8FFFF), .8f, line.Reference);
            }
            if (plan.Spine is { } spine)
                Trace(spine.Ridge.Curve, MaskLabels.Yellow, preview ? 1 : 1.8f, spine.Ridge.Reference);
            foreach (var join in joins)
            foreach (var arm in join.Branches)
                Trace(arm.Path.Curve, MaskLabels.Cut, 1, arm.Path.Reference);
            Trace(trim.Outer, new Color(0x3FEAD6FF), preview ? 1 : 2, plan.Outer.Snapped);
            for (int i = 0; i < trim.Eyes.Length; i++)
                Trace(trim.Eyes[i], new Color(0xFAA8FFFF), preview ? 1 : 2, projections[i]);
            if (!preview) PadLines(trim.PadAmount);
            ctx.Restore();
            return;
        }
        void Section(MaskContours.Segment[] cuts, float reach = float.PositiveInfinity, bool vertical = false)
        {
            foreach (var (a, b) in cuts)
            {
                if ((vertical ? Math.Abs(a.Y) : Across(a)) > reach) continue;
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
