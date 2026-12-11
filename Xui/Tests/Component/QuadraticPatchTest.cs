using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Graphics.Rasterization;
using Xui.Runtime.Software.Tessellate;

namespace Xui.Tests.Component;

public class QuadraticPatchTest
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SameMeshMatchesQuadraticAtBothScales(bool inward, bool mirror)
    {
        var path = new Path2D();
        path.MoveTo((1, 4));
        path.CurveTo((5, inward ? 8 : 0), (9, 4));
        path.LineTo((9, 9));
        path.LineTo((1, 9));
        var mesh = PathTesselator.FillWithPatches(path);
        Assert.Equal(!inward, Assert.Single(mesh.Patches).ChordSide);

        foreach (int scale in new[] { 1, 32 })
        {
            int size = 10 * scale;
            var coverage = new ushort[size * size];
            var pixels = new byte[size * size * 4];
            var transform = new AffineTransform(mirror ? -scale : scale, 0, 0, scale, mirror ? size : 0, 0);
            MeshRasterizer.Fill(mesh, transform, new Color(0xff000080), size, size, pixels, coverage);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int count = 0;
                for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                {
                    double px = (x + (sx + 0.5) / 4) / scale;
                    double py = (y + (sy + 0.5) / 4) / scale;
                    double t = ((mirror ? 10 - px : px) - 1) / 8;
                    double curve = 4 + (inward ? 8 : -8) * t * (1 - t);
                    if (t >= 0 && t <= 1 && py >= curve && py < 9) count++;
                }
                Assert.Equal(count * 16, (int)coverage[y * size + x]);
                Assert.Equal(count * 8, (int)pixels[(y * size + x) * 4 + 3]);
            }
        }
    }

    [Theory]
    [InlineData(FillRule.NonZero, 0)]
    [InlineData(FillRule.EvenOdd, 1)]
    public void NestedContourUsesRequestedWinding(FillRule rule, int patches)
    {
        var path = new Path2D();
        path.Rect((0, 0, 10, 10));
        path.MoveTo((2, 4));
        path.CurveTo((5, 2), (8, 4));
        path.LineTo((5, 7));
        Assert.Equal(patches, PathTesselator.FillWithPatches(path, rule).Patches.Count);
    }

    [Fact]
    public void CrossingControlHullFallsBackToWindingSweep()
    {
        var path = new Path2D();
        path.MoveTo((0, 4));
        path.CurveTo((4, 0), (8, 4));
        path.LineTo((4, 1));
        var mesh = PathTesselator.FillWithPatches(path);
        Assert.Empty(mesh.Patches);
        Assert.Equal(PathTesselator.Fill(path, FillRule.NonZero).Polygons.ToArray(), mesh.Interior.ToArray());
    }
}
