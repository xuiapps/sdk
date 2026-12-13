using System.Numerics;
using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp.Example;

public class RawCaptureGuideTest
{
    private static RawDepthShot Shot(float yaw, float pitch = 0) =>
        new([Vector3.One], [Vector3.UnitZ], new(-32, 0, 0), new(32, 0, 0), new(0, 0, 250), new(yaw, pitch));

    [Fact]
    public void OptionalTargetsAndTwelveShotLimitUseActualTwoAxisPose()
    {
        var set = new RawCaptureSet();
        Assert.Equal(-1, set.ReferenceIndex);
        Assert.False(set.Add(new([], [], default, default, Vector3.UnitZ, default)));
        Assert.True(set.Add(Shot(28, 16)));
        Assert.False(set.HasTarget(35));
        Assert.True(set.Add(Shot(-34)));
        Assert.True(set.Add(Shot(26)));
        Assert.False(set.HasTarget(35));
        Assert.True(set.Add(Shot(2, 20)));
        Assert.True(set.Add(Shot(7)));
        Assert.True(set.HasTarget(-35));
        Assert.True(set.HasTarget(0));
        Assert.True(set.Add(Shot(35)));
        Assert.True(set.HasTarget(35));
        Assert.Equal(4, set.ReferenceIndex);
        while (!set.Full) Assert.True(set.Add(Shot(-14)));
        Assert.False(set.Add(Shot(0)));
        Assert.Equal(12, set.Shots.Count);
    }

    [Fact]
    public void DrawsRecommendedTargetsSuccessfulShutterAnglesAndLiveRing()
    {
        var set = new RawCaptureSet();
        set.Add(Shot(-40, 3));
        set.Add(Shot(2));
        set.Add(Shot(49, 18));
        var guide = new RawCaptureGuide(set) { Current = new(25, -7) };
        Assert.InRange(new CaptureAngle(30, 0).OnDisk().X, .85f, .86f);
        Assert.Equal(1, new CaptureAngle(35, 0).OnDisk().X, 4);
        Assert.Equal(1, new CaptureAngle(58, 0).OnDisk().X, 4);
        var camera = new RawPointCloudView(new SoftwareImagePipeline().CreateImage()) { MinimumHeight = 250 };
        camera.ShowLive(WeightInspectionTest.SyntheticShot());
        var content = new VerticalStack();
        content.Add(camera); content.Add(guide);
        var doc = new SVGDocument { Content = content, Size = (300, 436), FontUris = Xui.Core.Fonts.Inter.URIs };
        var svg = XDocument.Parse(doc.ToSVG().TrimStart('\uFEFF'));
        var paths = svg.Descendants().Where(e => e.Name.LocalName == "path");
        Assert.Equal(3, paths.Count(p => (string?)p.Attribute("fill") == "#32FF48"));
        Assert.Equal(2, paths.Count(p => (string?)p.Attribute("stroke") == "#FFFFFF"));
        Assert.Single(paths, p => (string?)p.Attribute("fill") == "#727B8D");
        Assert.Contains("up to 12", svg.Root!.Value);
        Assert.Contains("35° left and 35° right", svg.Root.Value);
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawCaptureGuide.png"));
        doc.WritePng(png);
    }
}
