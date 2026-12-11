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
    private Color fillColor = new(0xff00ffff);

    private LinearGradientPaint? fillGradient;
    private MeshClip? clip;
    private readonly nfloat pixelScale;
    private AffineTransform DeviceTransform => AffineTransform.Scale((pixelScale, pixelScale));
    private nfloat Flatness => (nfloat)0.1 / pixelScale;

    public void SetFill(Color color)
    {
        fillColor = color;
        fillGradient = null;
    }

    public void SetFill(LinearGradient gradient)
    {
        fillGradient = new LinearGradientPaint(new LinearGradient(DeviceTransform * gradient.StartPoint,
            DeviceTransform * gradient.EndPoint, gradient.GradientStops));
    }

    public void Clip()
    {
        clip ??= new MeshClip(checked((int)bitmap.Width), checked((int)bitmap.Height));
        clip.Intersect(PathTesselator.FillWithPatches(path, FillRule.NonZero, Flatness), DeviceTransform);
    }

    private Color strokeColor = new(0x000000ff);
    public nfloat LineWidth { get; set; } = 1;
    public nfloat MiterLimit { get; set; } = 10;
    public LineCap LineCap { get; set; }
    public LineJoin LineJoin { get; set; }
    public void SetStroke(Color color) => strokeColor = color;

    public void Fill(FillRule rule = FillRule.NonZero) => Draw(PathTesselator.FillWithPatches(path, rule, Flatness), fillColor, fillGradient);

    public void Stroke()
    {
        var stroke = PathTesselator.Stroke(path, LineWidth, LineCap, LineJoin, MiterLimit, Flatness);
        Draw(new QuadraticFillMesh(stroke.Polygons, Array.Empty<QuadraticPatch>()), strokeColor);
    }

    private void Draw(QuadraticFillMesh mesh, Color color, LinearGradientPaint? gradient = null)
    {
        MeshRasterizer.Fill(mesh, DeviceTransform, color, gradient, clip, checked((int)bitmap.Width), checked((int)bitmap.Height),
            MemoryMarshal.AsBytes(bitmap.Pixels.AsSpan()), MemoryMarshal.Cast<_G16, ushort>(stencil.Alpha.AsSpan()));
    }

    public void SavePng(Stream destination) =>
        PngEncoder.SaveRGBA(destination, bitmap);

}
