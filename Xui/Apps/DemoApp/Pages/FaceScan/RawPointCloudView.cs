using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class RawPointCloudView(IImage image, IReadOnlyList<RawDepthShot> captures, Vector3 initialCenter) : View
{
    private readonly RawDepthShot[] clouds = captures.ToArray();
    private Vector3[][]? smoothed;
    private Vector3 center = initialCenter;
    // Keep scale at the eye midpoint. Perspective makes changes in depth visible from the front too.
    private readonly float reviewDistance = captures.Count == 0 ? 0 :
        Math.Max(1, Vector3.Distance(captures[0].Camera, initialCenter));
    private RawDepthShot? live;
    private Matrix4x4 liveRotation = Matrix4x4.Identity;
    private int selected = -1;
    public RawPointCloudView(IImage image) : this(image, [], default) { }

    private FaceGeometryPlan? plan;
    private bool ellipseContours = true;

    internal void ShowContours(bool show)
    {
        ellipseContours = show;
        InvalidateRender();
    }

    internal RawPointCloudView CopyForPlanner(IImage target)
    {
        var copy = new RawPointCloudView(target, clouds, center) { smoothed = smoothed };
        Array.Copy(transforms, copy.transforms, transforms.Length);
        return copy;
    }

    internal FaceGeometryPlan BuildPlan(int reference, CancellationToken token) =>
        FaceGeometryPlan.Build(clouds[reference].LeftEye, clouds[reference].RightEye,
            smoothed ?? clouds.Select(c => c.Points).ToArray(), transforms, token, clouds);

    public void ShowPlan(FaceGeometryPlan geometry)
    {
        plan = geometry;
        InvalidateRender();
    }

    public void ShowLive(RawDepthShot? frame)
    {
        live = frame;
        if (frame is not null)
        {
            center = frame.Center;
            var up = Math.Abs(frame.ToCamera.Y) < .99f ? Vector3.UnitY : Vector3.UnitX;
            liveRotation = Matrix4x4.Transpose(Matrix4x4.CreateWorld(Vector3.Zero, -frame.ToCamera, up));
        }
        dirty = true;
        InvalidateRender();
    }

    public void SelectCloud(int index)
    {
        selected = index;
        dirty = true;
        InvalidateRender();
    }

    private int first = -1, second = -1;
    private Point a, b;
    public NFloat Zoom { get; private set; } = 1;
    public NFloat Yaw { get; private set; }
    public NFloat Pitch { get; private set; }
    private int width, height;
    private byte[] pixels = [];
    private bool dirty = true;
    private float PixelsPerMm => (float)Zoom * Math.Min(width / 210f, height / (width > height ? 150f : 210f));
    private float[] depths = [];
    private readonly Matrix4x4[] transforms = Enumerable.Repeat(Matrix4x4.Identity, captures.Count).ToArray();

    public void ShowSmoothed(Vector3[][]? positions)
    {
        smoothed = positions;
        dirty = true;
        InvalidateRender();
    }

    public void SetAlignment(int index, CloudFit fit)
    {
        transforms[index] = fit.At(1);
        dirty = true;
        InvalidateRender();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || live is not null) return;
        var id = e.PointerId;
        var position = e.State.Position;
        if (e.Type == PointerEventType.Down)
        {
            if (first < 0) (first, a) = (id, position);
            else if (second < 0 && first != id) (second, b) = (id, position);
            else return;
            CapturePointer(id, PointerGestures.Drag);
        }
        else if (id == first || id == second)
        {
            if (e.Type == PointerEventType.Move)
            {
                if (second < 0)
                {
                    var delta = position - a;
                    Yaw = (Yaw + 180 * delta.X / NFloat.Max(1, Frame.Width)) % 360;
                    Pitch = NFloat.Clamp(Pitch + 180 * delta.Y / NFloat.Max(1, Frame.Height), -90, 90);
                    a = position;
                }
                else
                {
                    var before = (a - b).Magnitude;
                    if (id == first) a = position; else b = position;
                    if (before > 1) Zoom = NFloat.Clamp(Zoom * (a - b).Magnitude / before, 0.25f, 8);
                }
                dirty = true;
                InvalidateRender();
            }
            else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                if (id == first) (first, a) = (second, b);
                second = -1;
                if (e.Type != PointerEventType.LostCapture) ReleasePointer(id);
            }
        }
    }

    protected override void RenderCore(IContext ctx)
    {
        int w = (int)NFloat.Ceiling(Frame.Width), h = (int)NFloat.Ceiling(Frame.Height);
        if (w <= 0 || h <= 0) return;
        if (w != width || h != height)
        {
            (width, height) = (w, h);
            pixels = new byte[checked(w * h * 4)];
            depths = new float[w * h];
            dirty = true;
        }
        if (dirty)
        {
            Array.Fill(depths, float.NegativeInfinity);
            var colors = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
            colors.Fill(0xFF14232D);
            float scale = PixelsPerMm;
            var rotation = Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
                Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
            for (int i = 0; i < (live is null ? clouds.Length : 1); i++)
            {
                if (selected >= 0 && selected != i) continue;
                var shot = live ?? clouds[i];
                var transform = live is null ? transforms[i] * rotation : liveRotation;
                var points = smoothed?[i] ?? shot.Points;
                for (int j = 0; j < points.Length; j++)
                {
                    var point = Vector3.Transform(points[j] - center, transform);
                    if (live is null && point.Z >= reviewDistance - 1) continue;
                    float projectedScale = live is null ? scale * reviewDistance / (reviewDistance - point.Z) : scale;
                    int x = (int)MathF.Round(w * .5f + point.X * projectedScale);
                    int y = (int)MathF.Round(h * .5f - point.Y * projectedScale);
                    if ((uint)x >= w || (uint)y >= h) continue;
                    int pixel = y * w + x;
                    if (point.Z <= depths[pixel]) continue;
                    depths[pixel] = point.Z;
                    uint gray = 54 + (uint)shot.Weights[j] * 201 / 255;
                    colors[pixel] = 0xFF000000 | gray * 0x010101;
                }
            }
            image.LoadPixels(w, h, pixels);
            dirty = false;
        }
        ctx.DrawImage(image, Frame);
        if (plan is { } geometry) DrawPlan(ctx, geometry);
        if (live is { } frame)
        {
            var scale = PixelsPerMm;
            void Marker(Vector3 p, Color color, int radius)
            {
                var v = Vector3.Transform(p - center, liveRotation);
                ctx.SetStroke(color); ctx.LineWidth = 1.5f; ctx.BeginPath();
                ctx.Arc(new(Frame.Center.X + v.X * scale, Frame.Center.Y - v.Y * scale), radius, 0, MathF.Tau);
                ctx.Stroke();
            }
            Marker(frame.LeftEye, new Color(0x779EFFFF), 3);
            Marker(frame.RightEye, new Color(0x779EFFFF), 3);
            Marker(Vector3.Zero, new Color(0xFFCC55FF), 4);
        }
    }

    private void DrawPlan(IContext ctx, FaceGeometryPlan geometry)
    {
        var rotation = Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
            Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
        Point Project(Vector3 local)
        {
            var p = Vector3.Transform(geometry.ToHead(local) - center, rotation);
            float scale = PixelsPerMm * reviewDistance / Math.Max(1, reviewDistance - p.Z);
            return new(Frame.Center.X + p.X * scale, Frame.Center.Y - p.Y * scale);
        }
        void Plane(Vector3 a, Vector3 b, float far, Color tint)
        {
            ctx.BeginPath(); ctx.MoveTo(Project(a)); ctx.LineTo(Project(b));
            ctx.LineTo(Project(b with { Z = far })); ctx.LineTo(Project(a with { Z = far })); ctx.ClosePath();
            ctx.SetFill(tint); ctx.Fill();
            tint.Alpha *= 3; ctx.SetStroke(tint); ctx.LineWidth = 1; ctx.Stroke();
        }
        void Mark(Vector3 point, Color color, float r)
        {
            ctx.SetFill(color); ctx.BeginPath(); ctx.Arc(Project(point), r, 0, MathF.Tau); ctx.Fill();
        }
        void Line(Vector3[] points, Color color, float thickness)
        {
            if (points.Length == 0) return;
            if (points.Length == 1) { Mark(points[0], color, 1); return; }
            ctx.BeginPath(); ctx.MoveTo(Project(points[0]));
            for (int i = 1; i < points.Length; i++) ctx.LineTo(Project(points[i]));
            ctx.SetStroke(color); ctx.LineWidth = thickness; ctx.Stroke();
        }
        ctx.Save();
        ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
        float half = geometry.EyeSpan / 2;
        var vertical = new Color(0x54C9FFFF);
        var horizontal = new Color(0x55EBB0FF);
        var ridge = new Color(0xFFAA43FF);
        foreach (float x in new[] { -half, half })
            Plane(new(x, -55, 0), new(x, 68, 0), 42, new Color(0x54C9FF20));
        Plane(new(-85, 0, 0), new(85, 0, 0), 42, new Color(0x55EBB020));
        foreach (var run in geometry.LeftSection) Line(run, vertical, 2);
        foreach (var run in geometry.RightSection) Line(run, vertical, 2);
        foreach (var run in geometry.EyeLevel) Line(run, horizontal, 2);
        void Segments(EllipseContours.Segment[] segments, Color color, float thickness)
        {
            if (segments.Length == 0) return;
            ctx.BeginPath();
            Vector3? last = null;
            foreach (var segment in segments)
            {
                if (segment.A != last) ctx.MoveTo(Project(segment.A));
                ctx.LineTo(Project(segment.B));
                last = segment.B;
            }
            ctx.SetStroke(color); ctx.LineWidth = thickness; ctx.Stroke();
        }
        if (ellipseContours)
        {
            foreach (var level in geometry.Contours.Levels) Segments(level, new Color(0x71DFDEFF), 1.4f);
            void Rim(EllipseContours.RimArc[] arcs, Color measured, Color estimated)
            {
                foreach (var arc in arcs)
                {
                    Segments(arc.Segments, measured, 3);
                    ctx.SetLineDash([3, 3]);
                    Segments(arc.Estimated, estimated, 2);
                    ctx.SetLineDash([]);
                }
            }
            Rim(geometry.Contours.Arcs, new Color(0xFF39D8FF), new Color(0xFFA3E9FF));
            Rim(geometry.Contours.InnerArcs, new Color(0xFFDC48FF), new Color(0xFFEAB0FF));
        }
        else foreach (var wire in geometry.Mask)
        {
            var vertices = wire.Vertices;
            int i = 1;
            while (i < vertices.Length)
            {
                bool measured = vertices[i - 1].Supported && vertices[i].Supported;
                ctx.BeginPath();
                ctx.MoveTo(Project(vertices[i - 1].Position));
                do { ctx.LineTo(Project(vertices[i++].Position)); }
                while (i < vertices.Length && (vertices[i - 1].Supported && vertices[i].Supported) == measured);
                if (!measured) ctx.SetLineDash([3, 3]);
                ctx.SetStroke(measured ? new Color(wire.Boundary ? 0xFFE873FFu : 0xE8D885B0u) : new Color(0xE0B8ECFF));
                ctx.LineWidth = wire.Boundary ? 2 : 1;
                ctx.Stroke();
                if (!measured) ctx.SetLineDash([]);
            }
        }
        foreach (var point in geometry.TempleLandmarks) Mark(point, horizontal, 7);
        foreach (var point in geometry.VerticalLandmarks) Mark(point, vertical, 7);
        Line(geometry.Ridge, ridge, 3);
        foreach (var run in geometry.UpperRidge) Line(run, ridge, 3);
        if (geometry.Tip is { } tip) Mark(tip, ridge, 8);
        if (geometry.ClosestToEyes is { } closest)
        {
            Mark(closest, ridge, 8);
            ctx.BeginPath(); ctx.Arc(Project(closest), 4, 0, MathF.Tau);
            ctx.SetStroke(new Color(0x14232DFF)); ctx.LineWidth = 2; ctx.Stroke();
        }
        if (geometry.NoseAnchors is { } anchors)
        {
            var anchorColor = new Color(0xFFA8EEFF);
            Mark(anchors.Upper, new Color(0x14232DFF), 5);
            Mark(anchors.Upper, anchorColor, 3.5f);
            Mark(anchors.Lower, new Color(0x14232DFF), 5);
            Mark(anchors.Lower, anchorColor, 3.5f);
        }
        Mark(new(-half, 0, 0), Colors.White, 2.5f);
        Mark(new(half, 0, 0), Colors.White, 2.5f);
        ctx.Restore();
    }

    protected override void OnDeactivate()
    {
        int oldFirst = first, oldSecond = second;
        first = second = -1;
        if (oldFirst >= 0) ReleasePointer(oldFirst);
        if (oldSecond >= 0) ReleasePointer(oldSecond);
        image.LoadPixels(1, 1, [0, 0, 0, 0]);
        pixels = [];
        depths = [];
        width = height = 0;
        base.OnDeactivate();
    }
}
