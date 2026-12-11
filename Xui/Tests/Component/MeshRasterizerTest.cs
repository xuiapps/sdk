using Xui.Core.Canvas;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Tessellate;

namespace Xui.Tests.Component;

public class MeshRasterizerTest
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void FillPngPreservesHoleAndTranslucencyAcrossTriangleEdges(int scale)
    {
        int size = 8 * scale;
        var context = new SoftwareContext((uint)size, (uint)size);
        context.Rect((0, 0, size, size));
        context.Rect((2 * scale, 2 * scale, 4 * scale, 4 * scale));
        context.SetFill(new Color(0xff00ff80));
        context.Fill(FillRule.EvenOdd);

        using var stream = new MemoryStream();
        context.SavePng(stream);
        stream.Position = 0;
        var pixels = PngDecoder.LoadRGBA(stream, out int width, out int height);
        Assert.Equal((size, size), (width, height));
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            bool hole = x >= 2 * scale && x < 6 * scale && y >= 2 * scale && y < 6 * scale;
            var expected = hole ? new byte[4] : new byte[] { 255, 0, 255, 128 };
            Assert.Equal(expected, pixels.AsSpan((y * size + x) * 4, 4).ToArray());
        }
    }

    [Fact]
    public void OpenInflectedCubicRetainsBothLobes()
    {
        var path = new Path2D();
        path.MoveTo((0, 4));
        path.CurveTo((2, 0), (6, 8), (8, 4));
        var mesh = PathTesselator.Fill(path, FillRule.EvenOdd);
        var contour = Assert.Single(mesh.Contours);
        Assert.Contains(contour.Points, p => p.Y < 4);
        Assert.Contains(contour.Points, p => p.Y > 4);
        Assert.NotEmpty(mesh.Polygons);
    }

    [Fact]
    public void HalfCoveredOpaqueRedBlendsOverBlue()
    {
        var context = new SoftwareContext(1, 1);
        context.Rect((0, 0, 1, 1));
        context.SetFill(new Color(0x0000ffff));
        context.Fill();
        context.BeginPath();
        context.Rect(((nfloat)0.5, 0, 1, 1));
        context.SetFill(new Color(0xff0000ff));
        context.Fill();
        Assert.Equal(new byte[] { 128, 0, 128, 255 }, context.bitmap.AsBytes().ToArray());
    }
}
