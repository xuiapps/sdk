using System;
using System.IO;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Graphics.Rasterization;
using Xui.Runtime.Software.Tessellate;

namespace Xui.Runtime.Software;

public partial class SoftwareContext : IPathDrawing
{
    private Color fillColor = new(0xff00ffff);

    public void SetFill(Color color) => fillColor = color;

    public void Fill(FillRule rule = FillRule.NonZero)
    {
        var mesh = PathTesselator.Fill(path, rule);
        MeshRasterizer.Fill(mesh.Polygons, fillColor, checked((int)bitmap.Width), checked((int)bitmap.Height),
            MemoryMarshal.AsBytes(bitmap.Pixels.AsSpan()), MemoryMarshal.Cast<_G16, ushort>(stencil.Alpha.AsSpan()));
    }

    public void SavePng(Stream destination) =>
        PngEncoder.SaveRGBA(destination, bitmap);

    public void Stroke() => throw new NotImplementedException();
}
