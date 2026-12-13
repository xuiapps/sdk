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
    private readonly Vector3 center = initialCenter;
    // Keep scale at the eye midpoint. Perspective makes changes in depth visible from the front too.
    private readonly float reviewDistance = captures.Count == 0 ? 0 :
        Math.Max(1, Vector3.Distance(captures[0].Camera, initialCenter));
    private RawDepthShot? live;
    private Matrix4x4 liveProjection;
    private int selected = -1;
    public RawPointCloudView(IImage image) : this(image, [], default) { }

    private FaceGeometryPlan? plan;
    internal RawPointCloudView CopyForPlanner(IImage target)
    {
        var copy = new RawPointCloudView(target, clouds, center) { smoothed = smoothed };
        Array.Copy(transforms, copy.transforms, transforms.Length);
        return copy;
    }

    internal FaceGeometryPlan BuildPlan(int reference, CancellationToken token) =>
        FaceGeometryPlan.Build(clouds[reference].LeftEye, clouds[reference].RightEye,
            smoothed ?? clouds.Select(c => c.Points).ToArray(), transforms, token, clouds);

    private FaceQuadMesh controlMesh = FaceQuadMesh.Empty;
    private FaceQuadMesh? surfaceMesh;
    private bool surfaceOnly;

    internal void ShowPlan(FaceGeometryPlan geometry, FaceQuadMesh controls, FaceQuadMesh? surface, bool final)
    {
        plan = geometry;
        controlMesh = controls;
        surfaceMesh = surface;
        surfaceOnly = final;
        InvalidateRender();
    }

    public static Matrix4x4 MirroredProjection(Matrix4x4 headToWorld, Matrix4x4 cameraToWorld, Matrix4x4 worldToClip)
    {
        // Portrait rotation preserves the winding of the native camera's XY
        // basis. Reflect only when the front-camera projection hasn't already.
        var cameraToClip = cameraToWorld * worldToClip;
        if (cameraToClip.M11 * cameraToClip.M22 - cameraToClip.M12 * cameraToClip.M21 > 0)
            worldToClip *= Matrix4x4.CreateScale(-1, 1, 1);
        return Matrix4x4.CreateScale(.001f) * headToWorld * worldToClip;
    }

    public void ShowLive(RawDepthShot? frame, Matrix4x4 headMmToClip)
    {
        live = frame;
        liveProjection = headMmToClip;
        dirty = true;
        InvalidateRender();
    }

    private Vector3 LivePixel(Vector3 p)
    {
        var clip = Vector4.Transform(new Vector4(p, 1), liveProjection);
        if (!(clip.W > 0)) return new(-1, -1, float.NegativeInfinity);
        return new((.5f + .5f * clip.X / clip.W) * width, (.5f - .5f * clip.Y / clip.W) * height, -clip.W);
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
        if (phase != EventPhase.Bubble || clouds.Length == 0) return;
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
        if (clouds.Length == 0 && live is null)
        {
            DrawWaiting(ctx);
            return;
        }
        if (surfaceOnly && plan is { } finalPlan)
        {
            width = w; height = h;
            ctx.SetFill(new Color(0x14232DFF)); ctx.FillRect(Frame);
            DrawPlan(ctx, finalPlan);
            return;
        }
        if (w != width || h != height || depths.Length != w * h)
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
                var transform = live is null ? transforms[i] * rotation : default;
                var points = smoothed?[i] ?? shot.Points;
                for (int j = 0; j < points.Length; j++)
                {
                    Vector3 pixelPosition;
                    if (live is not null) pixelPosition = LivePixel(points[j]);
                    else
                    {
                        var point = Vector3.Transform(points[j] - center, transform);
                        if (point.Z >= reviewDistance - 1) continue;
                        float magnification = scale * reviewDistance / (reviewDistance - point.Z);
                        pixelPosition = new(w * .5f + point.X * magnification, h * .5f - point.Y * magnification, point.Z);
                    }
                    int x = (int)MathF.Round(pixelPosition.X), y = (int)MathF.Round(pixelPosition.Y);
                    if ((uint)x >= w || (uint)y >= h) continue;
                    int pixel = y * w + x;
                    if (pixelPosition.Z <= depths[pixel]) continue;
                    depths[pixel] = pixelPosition.Z;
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
            ctx.Save(); ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
            void Marker(Vector3 p, Color color, int radius)
            {
                var v = LivePixel(p);
                if (!float.IsFinite(v.Z)) return;
                ctx.SetStroke(color); ctx.LineWidth = 1.5f; ctx.BeginPath();
                ctx.Arc(new(Frame.Left + v.X, Frame.Top + v.Y), radius, 0, MathF.Tau);
                ctx.Stroke();
            }
            Marker(frame.LeftEye, new Color(0x779EFFFF), 3);
            Marker(frame.RightEye, new Color(0x779EFFFF), 3);
            Marker(Vector3.Zero, new Color(0xFFCC55FF), 4);
            ctx.Restore();
        }
    }

    private void DrawWaiting(IContext ctx)
    {
        ctx.SetFill(new Color(0x14232DFF)); ctx.FillRect(Frame);
        var x = Frame.Center.X; var y = Frame.Center.Y - 19;
        ctx.SetStroke(new Color(0xC4D3DFFF)); ctx.LineWidth = 1.5f;
        ctx.BeginPath(); ctx.Ellipse(new(x, y), 12, 14, 0, 0, MathF.Tau); ctx.Stroke();
        ctx.BeginPath(); ctx.MoveTo(new(x - 6, y - 2)); ctx.LineTo(new(x - 3, y - 2));
        ctx.MoveTo(new(x + 3, y - 2)); ctx.LineTo(new(x + 6, y - 2));
        ctx.MoveTo(new(x - 4, y + 4)); ctx.CurveTo(new(x - 2, y + 7), new(x + 2, y + 7), new(x + 4, y + 4)); ctx.Stroke();
        ctx.TextAlign = TextAlign.Center; ctx.TextBaseline = TextBaseline.Middle;
        ctx.SetFill(Colors.White); ctx.SetFont(new Font(14, "Inter"));
        ctx.FillText("front camera", new(x, y + 29));
        ctx.SetFill(new Color(0xB7C7D3FF)); ctx.SetFont(new Font(12, "Inter"));
        ctx.FillText("looking for a face...", new(x, y + 46));
    }

    private void DrawPlan(IContext ctx, FaceGeometryPlan geometry)
    {
        var rotation = Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
            Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
        Vector3 Camera(Vector3 p) => Vector3.Transform(geometry.ToHead(p) - center, rotation);
        Point Project(Vector3 p)
        {
            float scale = PixelsPerMm * reviewDistance / Math.Max(1, reviewDistance - p.Z);
            return new(Frame.Center.X + p.X * scale, Frame.Center.Y - p.Y * scale);
        }
        ctx.Save();
        ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
        if (!surfaceOnly)
        {
            ctx.SetFill(new Color(0x14232D88));
            ctx.FillRect(Frame);
        }
        var mesh = surfaceMesh ?? controlMesh;
        var positions = new Vector3[mesh.Vertices.Length];
        for (int i = 0; i < positions.Length; i++)
            if (mesh.Vertices[i] is { } p) positions[i] = Camera(p);
        foreach (var q in mesh.Quads.OrderBy(q => positions[q.A].Z + positions[q.B].Z + positions[q.C].Z + positions[q.D].Z))
        {
            var a = positions[q.A]; var b = positions[q.B]; var c = positions[q.C]; var d = positions[q.D];
            ctx.BeginPath(); ctx.MoveTo(Project(a)); ctx.LineTo(Project(b));
            ctx.LineTo(Project(c)); ctx.LineTo(Project(d)); ctx.ClosePath();
            if (surfaceMesh is not null)
            {
                var n = Vector3.Cross(c - a, d - b);
                float light = n.LengthSquared() < 1e-8f ? 0 :
                    Math.Abs(Vector3.Dot(Vector3.Normalize(n), new Vector3(-.32f, .43f, .84f)));
                ctx.SetFill(new Color((byte)(29 + 55 * light), (byte)(93 + 108 * light),
                    (byte)(105 + 109 * light), (byte)255));
                ctx.Fill();
            }
            ctx.SetStroke(surfaceMesh is null ? new Color(0x6CE1D0FF) : new Color(0x184C56FF));
            ctx.LineWidth = surfaceMesh is null ? 1.6f : .65f;
            ctx.Stroke();
        }
        if (!surfaceOnly)
        {
            void NoseMarker(Vector3? landmark, Color color, float radius)
            {
                if (landmark is not { } p) return;
                ctx.BeginPath(); ctx.Arc(Project(Camera(p)), radius, 0, MathF.Tau);
                ctx.SetFill(color); ctx.Fill();
            }
            for (int i = 0; i < controlMesh.Vertices.Length; i++)
            {
                if (controlMesh.Vertices[i] is not { } p) continue;
                int col = i % controlMesh.Columns;
                if (col == 0) continue;
                var color = col switch
                {
                    6 or 14 => new Color(0x55EBB0FF),
                    3 or 9 or 11 or 17 => new Color(0x54C9FFFF),
                    _ => new Color(0xC073FFFF)
                };
                var at = Project(Camera(p));
                ctx.SetFill(color); ctx.BeginPath();
                ctx.Arc(at, FaceQuadMesh.IsPurple(col) ? 3.5f : 5, 0, MathF.Tau); ctx.Fill();
                if (i >= controlMesh.Columns && col is 6 or 14)
                {
                    ctx.BeginPath(); ctx.Arc(at, 8, 0, MathF.Tau);
                    ctx.SetStroke(color); ctx.LineWidth = 2; ctx.Stroke();
                }
            }
            var referenceGray = new Color(0xA8AEB5FF);
            NoseMarker(geometry.ClosestToEyes, referenceGray, 4);
            NoseMarker(geometry.Tip, referenceGray, 4);
            if (controlMesh.Rows == 2 && controlMesh.Columns > 0)
            {
                var anchorOrange = new Color(0xFFAA43FF);
                NoseMarker(controlMesh.Vertices[0], anchorOrange, 5);
                NoseMarker(controlMesh.Vertices[controlMesh.Columns], anchorOrange, 5);
            }
        }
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
