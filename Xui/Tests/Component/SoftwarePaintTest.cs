using Xui.Core.Canvas;
using Xui.Runtime.Software;

namespace Xui.Tests.Component;

public class SoftwarePaintTest
{
    [Fact]
    public void GradientUsesDeviceScaleAndCopiesStops()
    {
        var ctx = new SoftwareContext(4, 2, 2);
        GradientStop[] stops = [(0, Colors.Red), (0.5f, Colors.Lime), (1, Colors.Blue)];
        ctx.SetFill(new LinearGradient((0, 0), (2, 0), stops));
        stops[1] = (0.5f, Colors.White);
        ctx.Rect((0, 0, 2, 1));
        ctx.Fill();
        Assert.Equal(new byte[] { 191, 64, 0, 255, 64, 191, 0, 255, 0, 191, 64, 255, 0, 64, 191, 255 },
            ctx.bitmap.AsBytes()[..16].ToArray());
        ctx.SetFill(Colors.White);
        ctx.Fill();
        Assert.Equal(255, (int)ctx.bitmap[0, 0].Blue);
    }

    [Fact]
    public void RepaintingClipEdgePreservesItsCoverage()
    {
        var ctx = new SoftwareContext(1, 1);
        ctx.Rect((0, 0, (nfloat)0.5, 1));
        ctx.Clip();
        ctx.Clip();
        ctx.BeginPath();
        ctx.Rect((0, 0, 1, 1));
        ctx.SetFill(Colors.Red);
        ctx.Fill();
        ctx.SetFill(Colors.Blue);
        ctx.Fill();
        Assert.Equal(new byte[] { 0, 0, 128, 128 }, ctx.bitmap.AsBytes().ToArray());

        ctx.BeginPath();
        ctx.Rect(((nfloat)0.5, 0, (nfloat)0.5, 1));
        ctx.Clip();
        ctx.SetFill(Colors.White);
        ctx.Fill();
        Assert.Equal(new byte[] { 0, 0, 128, 128 }, ctx.bitmap.AsBytes().ToArray());
    }
}
