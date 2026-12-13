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
    public void ThreeTargetsRequireMatchingYawAndPitchAndAllowRetakes()
    {
        var set = new RawCaptureSet();
        Assert.Equal(-1, set.ReferenceIndex);
        Assert.False(set.Add(new([], [], default, default, Vector3.UnitZ, default)));
        Assert.False(set.Add(Shot(28, 16)));
        Assert.True(set.Add(Shot(34)));
        Assert.True(set.Add(Shot(-34)));
        Assert.False(set.Full);
        Assert.True(set.Add(Shot(0)));
        Assert.True(set.Full);
        var replacement = Shot(-36);
        Assert.True(set.Add(replacement));
        Assert.Same(replacement, set.Shots[1]);
        Assert.Equal(2, set.ReferenceIndex);
        Assert.Equal(3, set.Shots.Count);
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
        var image = new SoftwareImagePipeline().CreateImage();
        const int width = 216, height = 288;
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = 4 * (y * width + x);
            pixels[i] = 62; pixels[i+1] = (byte)(48 + y / 6); pixels[i+2] = (byte)(48 + x / 5); pixels[i+3] = 255;
        }
        var shot = WeightInspectionTest.SyntheticShot();
        var sparse = new RawDepthShot(shot.Points.Where((_, i) => i % 7 == 0).ToArray(),
            shot.Normals.Where((_, i) => i % 7 == 0).ToArray(), shot.LeftEye, shot.RightEye, shot.Camera, shot.Angle);
        RawCameraOverlay.Draw(pixels, width, height, Matrix4x4.CreateScale(.011f,.00825f,1), sparse);
        Assert.Equal((byte)60, pixels[4 * ((height / 2) * width + width / 2 + 4)]);
        image.LoadPixels(width, height, pixels);
        var camera = new FaceSurfaceView { CameraImage = image, MinimumHeight = 250, MaximumHeight = 250 };
        var content = new VerticalStack();
        content.Add(camera); content.Add(guide);
        content.Add(new ScanStages(_ => { }));
        var doc = new SVGDocument { Content = content, Size = (330, 484), FontUris = Xui.Core.Fonts.Inter.URIs };
        var svg = XDocument.Parse(doc.ToSVG().TrimStart('\uFEFF'));
        var paths = svg.Descendants().Where(e => e.Name.LocalName == "path");
        Assert.Equal(2, paths.Count(p => (string?)p.Attribute("fill") == "#32FF48"));
        Assert.Equal(2, paths.Count(p => (string?)p.Attribute("stroke") == "#FFFFFF"));
        Assert.Single(paths, p => (string?)p.Attribute("fill") == "#727B8D");
        Assert.Contains("tap Capture", svg.Root!.Value);
        Assert.Contains("35° left and 35° right", svg.Root.Value);
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawCaptureGuide.png"));
        doc.WritePng(png);
    }
}
