using System;
using System.IO;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Graphics.Rasterization;
using Xui.Runtime.Software.Tessellate;

namespace Xui.Runtime.Software;

public partial class SoftwareContext : IPathDrawing, IPathClipping
{
    private readonly nfloat pixelScale;
    private AffineTransform DeviceTransform => AffineTransform.Scale((pixelScale, pixelScale)) * state.Transform;
    private nfloat Flatness => (nfloat)0.1 / pixelScale;

    public void SetFill(Color color) => state.Fill = new(state.Filter.Apply(color), null);
    public void SetFill(LinearGradient gradient) => state.Fill = Linear(gradient);
    public void SetStroke(Color color) => state.Stroke = new(state.Filter.Apply(color), null);
    public void SetStroke(LinearGradient gradient) => state.Stroke = Linear(gradient);

    public void Clip() => ClipPath(path);

    private void ClipPath(Path2D shape)
    {
        state.Clip = state.Clip?.Fork() ?? new MeshClip(checked((int)bitmap.Width), checked((int)bitmap.Height));
        state.Clip.Intersect(PathTesselator.FillWithPatches(shape, FillRule.NonZero, Flatness), DeviceTransform);
    }

    public nfloat LineWidth { get => state.Width; set => state.Width = value; }
    public nfloat MiterLimit { get => state.Miter; set => state.Miter = value; }
    public LineCap LineCap { get => state.Cap; set => state.Cap = value; }
    public LineJoin LineJoin { get => state.Join; set => state.Join = value; }

    public void Fill(FillRule rule = FillRule.NonZero) => FillPath(path, rule, state.Fill);
    private void FillPath(Path2D shape, FillRule rule, Paint paint) =>
        Draw(PathTesselator.FillWithPatches(shape, rule, Flatness), paint);

    public void Stroke() => StrokePath(path);
    private void StrokePath(Path2D shape)
    {
        var stroke = PathTesselator.Stroke(shape, LineWidth, LineCap, LineJoin, MiterLimit, Flatness,
            state.Dashes, state.DashOffset);
        Draw(new QuadraticFillMesh(stroke.Polygons, Array.Empty<QuadraticPatch>()), state.Stroke);
    }

    private void Draw(QuadraticFillMesh mesh, Paint paint)
    {
        MeshRasterizer.FillPaint(mesh, DeviceTransform, paint.Color, paint.Sample, state.Alpha, state.Clip,
            checked((int)bitmap.Width), checked((int)bitmap.Height),
            MemoryMarshal.AsBytes(bitmap.Pixels.AsSpan()), MemoryMarshal.Cast<_G16, ushort>(stencil.Alpha.AsSpan()));
    }

    public void SavePng(Stream destination) =>
        PngEncoder.SaveRGBA(destination, bitmap);

}
