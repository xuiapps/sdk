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
    private (Vector3 Left, Vector3 Right)? trackedEyes;
    private uint[]? background;
    private Matrix4x4 liveProjection;
    private int selected = -1;
    public RawPointCloudView(IImage image) : this(image, [], default) { }

    private FaceGeometryPlan? plan;
    private LensPlan? lenses;
    private (int Gaze, float Distance, EyeOffset Offset) lensPose;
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
    private ScanStage stage;

    internal void ShowPlan(FaceGeometryPlan geometry, FaceQuadMesh controls, FaceQuadMesh? surface, ScanStage stage)
    {
        plan = geometry;
        lenses = null;
        controlMesh = controls;
        surfaceMesh = surface;
        this.stage = stage;
        dirty = true;
        InvalidateRender();
    }

    internal Vector3[][] PrepareSightlines(int radius, CancellationToken token) =>
        LensPlan.PrepareSightlines(clouds, radius, token);

    internal LensPlan? ShowLens(ScanSettings settings, Vector3[][] sightlines)
    {
        if (plan is null || stage != ScanStage.Lens) return null;
        var pose = (settings.GazeDownDegrees, settings.LensDistanceMm, settings.EyeOffset);
        if (lenses is null || lensPose != pose)
        {
            lensPose = pose;
            lenses = new LensPlan(plan, sightlines,
                transforms, settings.GazeDownDegrees, settings.LensDistanceMm, clouds, settings.EyeOffset);
        }
        lenses.SetPreview(settings.LensDiameterMm, settings.SymmetricLenses);
        InvalidateRender();
        return lenses;
    }

    public static Matrix4x4 LiveProjection(Matrix4x4 headToWorld, Matrix4x4 cameraToWorld, Matrix4x4 worldToClip)
    {
        // Remove any front-camera reflection in display space, after orientation.
        var cameraToClip = cameraToWorld * worldToClip;
        if (cameraToClip.M11 * cameraToClip.M22 - cameraToClip.M12 * cameraToClip.M21 < 0)
            worldToClip *= Matrix4x4.CreateScale(-1, 1, 1);
        return Matrix4x4.CreateScale(.001f) * headToWorld * worldToClip;
    }

    public void ShowLive(RawDepthShot? frame, Matrix4x4 headMmToClip, uint[]? cameraPixels = null,
        (Vector3 Left, Vector3 Right)? eyes = null)
    {
        live = frame;
        trackedEyes = frame is null ? eyes : (frame.LeftEye, frame.RightEye);
        background = cameraPixels;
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
    private Matrix4x4 ReviewRotation => Matrix4x4.CreateRotationY((float)Yaw * MathF.PI / 180) *
        Matrix4x4.CreateRotationX((float)Pitch * MathF.PI / 180);
    private float[] depths = [];
    private Vector3[] shellPositions = [], shellScreen = [];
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
        if (clouds.Length == 0 && live is null && background is not { Length: > 0 })
        {
            DrawWaiting(ctx);
            return;
        }
        if (stage is ScanStage.Smooth or ScanStage.Shell && plan is { } finalPlan)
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
            if (background?.Length == colors.Length) background.CopyTo(colors);
            else colors.Fill(0xFF14232D);
            float scale = PixelsPerMm;
            var rotation = ReviewRotation;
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
                    if (stage >= ScanStage.Preview && shot.Colors is { } samples && samples[j] != 0)
                    {
                        // Cover the spacing between adjacent samples at the review scale.
                        for (int row = y; row <= Math.Min(y + 1, h - 1); row++)
                        for (int col = x; col <= Math.Min(x + 1, w - 1); col++)
                            Plot(row * w + col, pixelPosition.Z, samples[j], colors);
                        continue;
                    }
                    uint gray = 54 + (uint)shot.Weights[j] * 201 / 255;
                    Plot(pixel, pixelPosition.Z, 0xFF000000 | gray * 0x010101, colors);
                }
            }
            if (stage >= ScanStage.Preview && plan is not null && surfaceMesh is not null)
                DrawShell(plan, surfaceMesh, rotation, colors);
            image.LoadPixels(w, h, pixels);
            dirty = false;
        }
        ctx.DrawImage(image, Frame);
        if (plan is { } geometry)
        {
            if (stage >= ScanStage.Preview) DrawEyes(ctx, geometry);
            else DrawPlan(ctx, geometry);
        }
        if (trackedEyes is { } eyes)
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
            Marker(eyes.Left, new Color(0x779EFFFF), 3);
            Marker(eyes.Right, new Color(0x779EFFFF), 3);
            Marker(Vector3.Zero, new Color(0xFFCC55FF), 4);
            ctx.Restore();
        }
    }

    private void DrawEyes(IContext ctx, FaceGeometryPlan geometry)
    {
        var rotation = ReviewRotation;
        ctx.Save();
        ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
        Point Project(Vector3 position, out float scale)
        {
            var p = Vector3.Transform(position - center, rotation);
            scale = PixelsPerMm * reviewDistance / Math.Max(1, reviewDistance - p.Z);
            return new(Frame.Center.X + p.X * scale, Frame.Center.Y - p.Y * scale);
        }
        void Ring(Vector3 position, bool pupil)
        {
            var at = Project(position, out float scale);
            // Screen-space circles stay round in profile. Only the physical
            // outline scales with zoom and the eye's distance from the viewer.
            NFloat radius = pupil ? 3 : EyeLandmark.RadiusMm * scale;
            ctx.BeginPath(); ctx.Arc(at, radius, 0, MathF.Tau);
            ctx.SetStroke(new Color(0x102337BB)); ctx.LineWidth = 3; ctx.Stroke();
            ctx.SetStroke(pupil ? new Color(0x779EFFFF) : new Color(0xE2F3FFFF));
            ctx.LineWidth = 1.5f; ctx.Stroke();
        }
        Ring(lenses?.Left.SightOrigin ?? geometry.LeftEye.Center, false);
        Ring(lenses?.Right.SightOrigin ?? geometry.RightEye.Center, false);
        if (lenses is { } pair)
        {
            DrawLens(pair, pair.Left, pair.Right);
            DrawLens(pair, pair.Right, pair.Left);
        }
        Ring(lenses?.Left.Pupil ?? geometry.LeftEye.Pupil, true);
        Ring(lenses?.Right.Pupil ?? geometry.RightEye.Pupil, true);
        if (lenses is { } preview && (preview.HasOutline(preview.Left) || preview.HasOutline(preview.Right)))
            DrawLensKey(ctx);
        ctx.Restore();

        void DrawLens(LensPlan pair, LensEye eye, LensEye other)
        {
            Point OnLens(Vector2 p) => Project(pair.Plane.ToHead(eye.ToPlane(p)), out _);
            void Trace(LensEye profile, bool smoothed = false)
            {
                ctx.BeginPath(); ctx.MoveTo(OnLens(pair.Outline(profile, 0, smoothed: smoothed)));
                for (int i = 0; i < LensPlan.RayCount; i++)
                for (int step = 1; step <= 4; step++)
                    ctx.LineTo(OnLens(pair.Outline(profile, i, step / 4f, smoothed)));
                ctx.ClosePath();
            }
            var at = OnLens(Vector2.Zero);
            var origin = Project(eye.SightOrigin, out _);
            ctx.BeginPath(); ctx.MoveTo(origin); ctx.LineTo(at);
            ctx.LineWidth = 2; ctx.SetStroke(new Color(0xFF934DFF)); ctx.Stroke();
            // Both profiles use inward-positive X. Mapping the other profile
            // onto this eye reflects it without adding any comparison markers.
            if (pair.HasOutline(other))
            {
                Trace(other);
                ctx.SetStroke(new Color(0xBFC4CAFF)); ctx.LineWidth = 1; ctx.Stroke();
            }
            if (!pair.HasOutline(eye)) return;
            // Separate spokes avoid tessellating a many-way intersection at the pupil.
            ctx.SetStroke(new Color(0xFFF2B53A)); ctx.LineWidth = .65f;
            for (int i = 0; i < LensPlan.RayCount; i++)
            {
                ctx.BeginPath(); ctx.MoveTo(origin); ctx.LineTo(OnLens(pair.Outline(eye, i))); ctx.Stroke();
            }
            Trace(eye);
            ctx.SetStroke(new Color(0x102337BB)); ctx.LineWidth = 3; ctx.Stroke();
            ctx.SetStroke(new Color(0xFFDD63FF)); ctx.LineWidth = 1.25f; ctx.Stroke();
            Trace(eye, smoothed: true);
            ctx.SetStroke(new Color(0x0B342DBB)); ctx.LineWidth = 3; ctx.Stroke();
            ctx.SetStroke(LensGreen); ctx.LineWidth = 1.8f; ctx.Stroke();
            for (int i = 0; i < LensPlan.RayCount; i++)
            {
                float weight = eye.ControlWeight(i);
                var p = OnLens(pair.Outline(eye, i));
                ctx.BeginPath(); ctx.Arc(p, 1.25f + .85f * weight, 0, MathF.Tau);
                ctx.SetStroke(new Color(0x14232DFF)); ctx.LineWidth = 1; ctx.Stroke();
                ctx.SetFill(ContactColor(weight)); ctx.Fill();
            }
            ctx.SetFill(new Color(0xFFF4BBFF));
            ctx.BeginPath(); ctx.Arc(at, 2, 0, MathF.Tau); ctx.Fill();
        }
    }

    private static readonly Color LensGreen = new(0x41FFA0FF);
    private static Color ContactColor(NFloat weight)
    {
        static Color Mix(Color a, Color b, NFloat t) => new(
            a.Red + (b.Red - a.Red) * t, a.Green + (b.Green - a.Green) * t,
            a.Blue + (b.Blue - a.Blue) * t, 1);
        Color yellow = new(0xFFE04EFF), orange = new(0xFF9135FF), red = new(0xFF4845FF);
        var t = weight * 3;
        return t < 1 ? Mix(LensGreen, yellow, t) : t < 2 ? Mix(yellow, orange, t - 1) : Mix(orange, red, t - 2);
    }

    private void DrawLensKey(IContext ctx)
    {
        var y = Frame.Bottom - 12;
        ctx.SetFill(new Color(0x10202DD9)); ctx.FillRect(new Rect(Frame.Left, y - 11, Frame.Width, 23));
        ctx.SetStroke(LensGreen); ctx.LineWidth = 2;
        ctx.BeginPath(); ctx.MoveTo(new(Frame.Left + 10, y)); ctx.LineTo(new(Frame.Left + 28, y)); ctx.Stroke();
        ctx.SetFont(new Font(11, "Inter")); ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Left; ctx.SetFill(Colors.White);
        ctx.FillText("Lens shape", new(Frame.Left + 34, y));
        ctx.TextAlign = TextAlign.Right;
        ctx.FillText("Free", new(Frame.Right - 100, y));
        ctx.FillText("Fixed", new(Frame.Right - 10, y));
        for (int i = 0; i < 4; i++)
        {
            ctx.SetFill(ContactColor((NFloat)i / 3));
            ctx.BeginPath(); ctx.Arc(new(Frame.Right - 88 + 13 * i, y), 3.5f, 0, MathF.Tau); ctx.Fill();
        }
    }

    private void Plot(int index, float z, uint color, Span<uint> colors)
    {
        if (z <= depths[index]) return;
        depths[index] = z;
        colors[index] = color;
    }

    // Share the cloud's depth buffer so the nose and cheeks can occlude the shell in profile.
    private void DrawShell(FaceGeometryPlan geometry, FaceQuadMesh shell, Matrix4x4 rotation, Span<uint> colors)
    {
        if (shellPositions.Length != shell.Vertices.Length)
        {
            shellPositions = new Vector3[shell.Vertices.Length];
            shellScreen = new Vector3[shell.Vertices.Length];
        }
        var points = shellPositions;
        var screen = shellScreen;
        for (int i = 0; i < points.Length; i++)
        {
            if (shell.Vertices[i] is not { } vertex) continue;
            var p = Vector3.Transform(geometry.ToHead(vertex) - center, rotation);
            points[i] = p;
            float inverse = 1 / Math.Max(1, reviewDistance - p.Z);
            float scale = PixelsPerMm * reviewDistance * inverse;
            screen[i] = new(width * .5f + p.X * scale, height * .5f - p.Y * scale, inverse);
        }
        foreach (var q in shell.Quads)
        {
            float light = Lighting(points[q.A], points[q.B], points[q.C], points[q.D]);
            uint color = 0xFF000000 | (uint)(29 + 55 * light) << 16 |
                (uint)(93 + 108 * light) << 8 | (uint)(105 + 109 * light);
            Triangle(screen[q.A], screen[q.B], screen[q.C], color, colors);
            Triangle(screen[q.A], screen[q.C], screen[q.D], color, colors);
        }
    }

    private void Triangle(Vector3 a, Vector3 b, Vector3 c, uint color, Span<uint> colors)
    {
        var min = Vector3.Min(a, Vector3.Min(b, c));
        var max = Vector3.Max(a, Vector3.Max(b, c));
        int left = Math.Max(0, (int)MathF.Ceiling(min.X)), right = Math.Min(width - 1, (int)max.X);
        int top = Math.Max(0, (int)MathF.Ceiling(min.Y)), bottom = Math.Min(height - 1, (int)max.Y);
        var ab = b - a;
        var ac = c - a;
        float area = ab.X * ac.Y - ab.Y * ac.X;
        if (Math.Abs(area) < 1e-6f) return;
        for (int y = top; y <= bottom; y++)
        for (int x = left; x <= right; x++)
        {
            float u = ((x - a.X) * ac.Y - (y - a.Y) * ac.X) / area;
            float v = ((y - a.Y) * ab.X - (x - a.X) * ab.Y) / area;
            if (u < 0 || v < 0 || u + v > 1) continue;
            float inverse = a.Z + u * ab.Z + v * ac.Z;
            Plot(y * width + x, reviewDistance - 1 / inverse, color, colors);
        }
    }

    private static float Lighting(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var n = Vector3.Cross(c - a, d - b);
        return n.LengthSquared() < 1e-8f ? 0 :
            Math.Abs(Vector3.Dot(Vector3.Normalize(n), new Vector3(-.32f, .43f, .84f)));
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
        var rotation = ReviewRotation;
        Vector3 Camera(Vector3 p) => Vector3.Transform(geometry.ToHead(p) - center, rotation);
        Point Project(Vector3 p)
        {
            float scale = PixelsPerMm * reviewDistance / Math.Max(1, reviewDistance - p.Z);
            return new(Frame.Center.X + p.X * scale, Frame.Center.Y - p.Y * scale);
        }
        ctx.Save();
        ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
        if (stage < ScanStage.Smooth)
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
                float light = Lighting(a, b, c, d);
                ctx.SetFill(new Color((byte)(29 + 55 * light), (byte)(93 + 108 * light),
                    (byte)(105 + 109 * light), (byte)255));
                ctx.Fill();
            }
            ctx.SetStroke(surfaceMesh is null ? new Color(0x6CE1D0FF) : new Color(0x184C56FF));
            ctx.LineWidth = surfaceMesh is null ? 1.6f : .65f;
            ctx.Stroke();
        }
        if (stage < ScanStage.Smooth)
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
        background = null;
        pixels = [];
        depths = [];
        width = height = 0;
        base.OnDeactivate();
    }
}
