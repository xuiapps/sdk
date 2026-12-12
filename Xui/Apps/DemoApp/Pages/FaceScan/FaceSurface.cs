using System.Runtime.InteropServices;
using System.Numerics;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Face-local millimeters. Missing depth stays missing even when ARKit fits a surface there.</summary>
public sealed record FaceSurface(Vector3[] Mesh, short[] Indices, Vector3?[] Observations,
    Vector3 LeftEye, Vector3 RightEye)
{
    public DominoMask.Region[] Regions { get; init; } = [];

    /// <summary>Projects face-local millimeters into clip space for the matching live camera frame.</summary>
    public Matrix4x4? FaceToClip { get; init; }

    // Approximate contact guide around brow, outer cheeks and bridge, scaled to this face.
    public bool InContactBand(Vector3 vertex)
    {
        var offset = (vertex - (LeftEye + RightEye) / 2) / Ipd;
        float x = Math.Abs(offset.X);
        float lower = -0.5f + 0.53f * MathF.Exp(-25 * x * x);
        return (x < 1.08f && (Math.Abs(offset.Y - 0.38f) < 0.1f || Math.Abs(offset.Y - lower) < 0.1f))
            || (Math.Abs(x - 1) < 0.09f && offset.Y >= lower && offset.Y <= 0.38f);
    }

    public float Ipd => Vector3.Distance(LeftEye, RightEye);
}

public sealed class FaceSurfaceView : View
{
    public FaceSurface? Surface { get; set; }
    public bool ShowHeadOrigin { get; init; }
    public DominoMask.Region? LiveRegion { get; set; }
    private IImage? cameraImage;
    public IImage? CameraImage
    {
        get => cameraImage;
        set
        {
            if (cameraImage == value) return;
            cameraImage = value;
            InvalidateMeasure();
            InvalidateRender();
        }
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) =>
        cameraImage is not null && NFloat.IsFinite(available.Width)
            ? new Size(available.Width, available.Width * 4 / 3)
            : base.MeasureCore(available, context);

    public NFloat YawDegrees { get; private set; }
    public NFloat PitchDegrees { get; private set; }
    public event Action? SectionClosed;
    private int dragPointer = -1;
    private Point lastPoint;

    public void ResetRotation()
    {
        EndDrag();
        YawDegrees = PitchDegrees = 0;
        InvalidateRender();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble) return;
        if (e.Type == PointerEventType.Down && dragPointer == -1 && Surface is not null && CameraImage is null)
        {
            dragPointer = e.PointerId;
            lastPoint = e.State.Position;
            CapturePointer(dragPointer, PointerGestures.Drag);
        }
        else if (e.PointerId == dragPointer)
        {
            if ((e.Type is PointerEventType.Move or PointerEventType.Up) && CameraImage is null && Surface is not null)
                RotateTo(e.State.Position);
            if (e.Type is PointerEventType.Up or PointerEventType.Cancel) EndDrag();
            else if (e.Type == PointerEventType.LostCapture) dragPointer = -1;
        }
    }

    protected override void OnDeactivate()
    {
        EndDrag();
        base.OnDeactivate();
    }

    private void EndDrag()
    {
        if (dragPointer == -1) return;
        int pointer = dragPointer;
        dragPointer = -1;
        ReleasePointer(pointer);
    }

    private void RotateTo(Point point)
    {
        var delta = point - lastPoint;
        lastPoint = point;
        if ((delta.X == 0 && delta.Y == 0) || Frame.Width <= 0 || Frame.Height <= 0) return;
        YawDegrees = (YawDegrees + 180 * delta.X / Frame.Width) % 360;
        PitchDegrees = NFloat.Clamp(PitchDegrees + 180 * delta.Y / Frame.Height, -85, 85);
        if (SectionHeight.HasValue)
        {
            SectionHeight = null;
            SectionClosed?.Invoke();
        }
        InvalidateRender();
    }

    public int? SectionHeight { get; set; }

    protected override void RenderCore(IContext ctx)
    {
        ctx.SetFill(PaleBlue);
        ctx.FillRect(Frame);
        if (CameraImage is { } camera)
        {
            var width = NFloat.Min(Frame.Width, Frame.Height * 3 / 4);
            var height = width * 4 / 3;
            var bounds = new Rect(Frame.Center.X - width / 2, Frame.Center.Y - height / 2, width, height);
            if (camera.Size == Size.Empty) return;
            ctx.DrawImage(camera, bounds);
            if (Surface?.FaceToClip is not { } projection) return;
            ctx.Save();
            ctx.BeginPath(); ctx.Rect(bounds); ctx.Clip();
            DrawSurface(ctx, Surface, bounds, projection);
            ctx.Restore();
        }
        else if (Surface is { } face) DrawSurface(ctx, face, Frame, null);
    }

    private void DrawSurface(IContext ctx, FaceSurface face, Rect bounds, Matrix4x4? projection)
    {
        var scale = (float)Math.Min((double)bounds.Width / 220, (double)bounds.Height / 240);
        var rotation = Matrix4x4.CreateRotationY((float)YawDegrees * MathF.PI / 180)
            * Matrix4x4.CreateRotationX((float)PitchDegrees * MathF.PI / 180);
        Point Project(Vector3 p)
        {
            if (projection is { } matrix)
            {
                var clip = Vector4.Transform(new Vector4(p, 1), matrix);
                return new(bounds.Center.X + bounds.Width * (clip.X / clip.W) / 2,
                    bounds.Center.Y - bounds.Height * (clip.Y / clip.W) / 2);
            }
            if (SectionHeight.HasValue) return new(bounds.Center.X + scale * p.X, bounds.Center.Y - scale * p.Z);
            var rotated = Vector3.Transform(p, rotation);
            return new(bounds.Center.X + scale * rotated.X, bounds.Center.Y - scale * rotated.Y);
        }

        var region = projection.HasValue ? LiveRegion : null;
        bool Visible(int index) => region is null || DominoMask.PreferredView(face.Regions[index]) == region;

        ctx.SetStroke(projection.HasValue ? new Color(0xE2E9F19F) : Muted);
        ctx.LineWidth = 0.5f;
        ctx.BeginPath();
        for (var i = 0; i < face.Indices.Length; i += 3)
        {
            if (!Visible(face.Indices[i]) || !Visible(face.Indices[i + 1]) || !Visible(face.Indices[i + 2])) continue;
            var a = face.Mesh[face.Indices[i]];
            var b = face.Mesh[face.Indices[i + 1]];
            var c = face.Mesh[face.Indices[i + 2]];
            if (SectionHeight is int y)
            {
                Point? first = null;
                Cut(a, b); Cut(b, c); Cut(c, a);
                void Cut(Vector3 u, Vector3 v)
                {
                    if ((u.Y < y) == (v.Y < y)) return;
                    var point = Project(Vector3.Lerp(u, v, (y - u.Y) / (v.Y - u.Y)));
                    if (first is Point start) { ctx.MoveTo(start); ctx.LineTo(point); }
                    else first = point;
                }
            }
            else
            {
                ctx.MoveTo(Project(a)); ctx.LineTo(Project(b)); ctx.LineTo(Project(c)); ctx.ClosePath();
            }
        }
        ctx.Stroke();
        if (SectionHeight is null)
        {
            ctx.SetFill(new Color(0xE59A3AFF));
            for (int i = 0; i < face.Mesh.Length; i++)
                if (Visible(i) && face.Observations[i] is null && face.InContactBand(face.Mesh[i]))
                {
                    var p = Project(face.Mesh[i]);
                    ctx.FillRect(new Rect(p.X - 1.5f, p.Y - 1.5f, 3, 3));
                }
        }
        ctx.SetFill(Teal);
        for (int i = 0; i < face.Observations.Length; i++)
            if (Visible(i) && face.Observations[i] is Vector3 p && (SectionHeight is not int y || Math.Abs(p.Y - y) <= 2))
            {
                var point = Project(p);
                ctx.FillRect(new Rect(point.X - 1, point.Y - 1, 2, 2));
            }
        if (SectionHeight.HasValue || region.HasValue) return;
        if (ShowHeadOrigin && projection.HasValue)
        {
            var origin = Project(Vector3.Zero);
            ctx.SetStroke(new Color(0xFFCC55FF));
            ctx.LineWidth = 2;
            ctx.BeginPath();
            ctx.Arc(origin, 6, 0, MathF.Tau);
            ctx.MoveTo(origin);
            ctx.LineTo(Project(new Vector3(0, 0, 25)));
            ctx.Stroke();
        }
        ctx.SetFill(Blue);
        foreach (var eye in new[] { face.LeftEye, face.RightEye })
        {
            ctx.BeginPath();
            ctx.Arc(Project(eye), 4, 0, MathF.Tau);
            ctx.Fill();
        }
    }
}
