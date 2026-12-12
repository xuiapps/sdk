using System.Numerics;
using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp.Example;

public class FaceSurfaceTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenderSyntheticContactSurface(bool section)
    {
        // Three rows across the bridge, with a central ridge and two unobserved corners.
        Vector3[] mesh = [
            new(-50, 20, 0), new(0, 20, 12), new(50, 20, 0),
            new(-50, 0, 5), new(0, 0, 30), new(50, 0, 5),
            new(-50, -20, 8), new(0, -20, 22), new(50, -20, 8)];
        var surface = new FaceSurface(mesh, [0,1,3, 1,4,3, 1,2,4, 2,5,4, 3,4,6, 4,7,6, 4,5,7, 5,8,7],
            [null, mesh[1], null, mesh[3], mesh[4], mesh[5], mesh[6], mesh[7], mesh[8]],
            new(-32, 12, 0), new(32, 12, 0));
        Assert.Equal(64f, surface.Ipd);
        var view = new FaceSurfaceView { Surface = surface, SectionHeight = section ? 0 : null };
        var size = new Size(320, 280);
        using var stream = new MemoryStream();
        using (var ctx = new SvgDrawingContext(size, stream, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
        {
            var frame = new LayoutFrameContext(default, default, ctx, ctx, default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
                new ArrangeConstraints(size, default, (0, 0)));
            LayoutMeasurements measurements = default;
            view.Update(in frame, in update, ref measurements);
        }
        stream.Position = 0;
        var svg = XDocument.Load(stream);
        var rectangles = svg.Descendants().Where(e => e.Name.LocalName == "rect");
        Assert.Equal(section ? 3 : 7, rectangles.Count(e => (string?)e.Attribute("width") == "2"));
        Assert.Contains(svg.Descendants(), e => e.Name.LocalName == "path");
        svg.Save(Path.Combine(AppContext.BaseDirectory, section ? "FaceSection.svg" : "FaceSurface.svg"));
    }
}
