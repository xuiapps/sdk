using System;
using System.IO;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Graphics.Rasterization;
using Xui.Runtime.Software.Tessellate;

namespace Xui.Runtime.Software;

public partial class SoftwareContext : IPathDrawing
{
    private Color fillColor = new(0xff00ffff);

    public void SetFill(Color color) => fillColor = color;

    private Color strokeColor = new(0x000000ff);
    public nfloat LineWidth { get; set; } = 1;
    public nfloat MiterLimit { get; set; } = 10;
    public LineCap LineCap { get; set; }
    public LineJoin LineJoin { get; set; }
    public void SetStroke(Color color) => strokeColor = color;

    public void Fill(FillRule rule = FillRule.NonZero) => Draw(PathTesselator.FillWithPatches(path, rule), fillColor);

    public void Stroke()
    {
        var stroke = PathTesselator.Stroke(path, LineWidth, LineCap, LineJoin, MiterLimit, (nfloat)0.25);
        Draw(new QuadraticFillMesh(stroke.Polygons, Array.Empty<QuadraticPatch>()), strokeColor);
    }

    private void Draw(QuadraticFillMesh mesh, Color color)
    {
        MeshRasterizer.Fill(mesh, AffineTransform.Identity, color, checked((int)bitmap.Width), checked((int)bitmap.Height),
            MemoryMarshal.AsBytes(bitmap.Pixels.AsSpan()), MemoryMarshal.Cast<_G16, ushort>(stencil.Alpha.AsSpan()));
    }

    public void SavePng(Stream destination) =>
        PngEncoder.SaveRGBA(destination, bitmap);

}
