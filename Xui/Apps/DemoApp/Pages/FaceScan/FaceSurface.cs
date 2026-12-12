using System.Runtime.InteropServices;
using System.Numerics;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Face-local millimeters. Missing depth stays missing even when ARKit fits a surface there.</summary>
public sealed record FaceSurface(Vector3[] Mesh, short[] Indices, Vector3?[] Observations,
    Vector3 LeftEye, Vector3 RightEye)
{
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
    public IImage? CameraImage { get; set; }
    internal Rect CameraBounds => new(Frame.X, Frame.Y, Frame.Width * (NFloat)0.55, Frame.Height);
    public int YawDegrees { get; set; }
    public int? SectionHeight { get; set; }

    protected override void RenderCore(IContext ctx)
    {
        ctx.SetFill(PaleBlue);
        ctx.FillRect(Frame);
        var surfaceBounds = Frame;
        if (CameraImage is { } camera)
        {
            var cameraBounds = CameraBounds;
            if (camera.Size != Size.Empty) ctx.DrawImage(camera, cameraBounds);
            surfaceBounds = new Rect(cameraBounds.Right, Frame.Y, Frame.Width - cameraBounds.Width, Frame.Height);
        }
        if (Surface is not { } face) return;

        var scale = (float)Math.Min((double)surfaceBounds.Width / 220, (double)surfaceBounds.Height / 240);
        var yaw = YawDegrees * MathF.PI / 180;
        Point Project(Vector3 p) => new(surfaceBounds.Center.X + scale * (SectionHeight.HasValue
            ? p.X : p.X * MathF.Cos(yaw) + p.Z * MathF.Sin(yaw)),
            surfaceBounds.Center.Y - scale * (SectionHeight.HasValue ? p.Z : p.Y));

        ctx.SetStroke(Muted);
        ctx.LineWidth = 0.5f;
        ctx.BeginPath();
        for (var i = 0; i < face.Indices.Length; i += 3)
        {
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
                if (face.Observations[i] is null && face.InContactBand(face.Mesh[i]))
                {
                    var p = Project(face.Mesh[i]);
                    ctx.FillRect(new Rect(p.X - 1.5f, p.Y - 1.5f, 3, 3));
                }
        }
        ctx.SetFill(Teal);
        foreach (var sample in face.Observations)
            if (sample is Vector3 p && (SectionHeight is not int y || Math.Abs(p.Y - y) <= 2))
            {
                var point = Project(p);
                ctx.FillRect(new Rect(point.X - 1, point.Y - 1, 2, 2));
            }
        if (SectionHeight.HasValue) return;
        ctx.SetFill(Blue);
        foreach (var eye in new[] { face.LeftEye, face.RightEye })
        {
            ctx.BeginPath();
            ctx.Arc(Project(eye), 4, 0, MathF.Tau);
            ctx.Fill();
        }
    }
}
