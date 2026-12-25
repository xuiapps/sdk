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
    public void CameraColorsFollowTheFinalPoseAndUseUnreflectedDisplayCoordinates()
    {
        byte[] y = [10, 20, 30, 40, 0, 0, 50, 60, 70, 80, 0, 0];
        byte[] uv = [128, 128, 128, 148, 0, 0];
        var camera = new CameraColorFrame(y, 6, uv, 6, 4, 2, new(1, 1), new(2, 1));
        var projection = RawPointCloudView.LiveProjection(Matrix4x4.Identity, Matrix4x4.Identity,
            Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 2, 2, .01f, 10));
        uint[] pixels = new uint[8];
        camera.DrawPreview(pixels, 4, 2, projection);
        Assert.Equal(0xFF441A28u, pixels[3]);
        Assert.Equal(0xFF0A0A0Au, pixels[0]);
        Assert.Equal(0xFF323232u, pixels[4]);
        var portrait = RawPointCloudView.LiveProjection(Matrix4x4.Identity, Matrix4x4.Identity,
            Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 2, 2, .01f, 10) *
            Matrix4x4.CreateRotationZ(MathF.PI / 2));
        uint[] rotated = new uint[8];
        camera.DrawPreview(rotated, 2, 4, portrait);
        Assert.Equal(pixels[3], rotated[0]);
        Assert.Equal(pixels[4], rotated[7]);
        var shot = new RawDepthShot([new(5, 0, 0), new(0, 0, 0), new(5, 0, 260)],
            new Vector3[3], default, default, new(5, 0, 250), default);
        var closeup = new CameraColorFrame(y, 6, uv, 6, 4, 2, new(50, 50), new(2, 1));
        closeup.Colorize(shot, Matrix4x4.CreateTranslation(.005f, 0, .25f));
        Assert.Equal(new uint[] { pixels[6], pixels[5], 0 }, shot.Colors);
        Array.Clear(y);
        Assert.Equal(pixels[6], shot.Colors![0]);
    }

    internal static CameraColorFrame SyntheticCamera()
    {
        const int size = 256;
        var y = new byte[size * size];
        var uv = new byte[size * size / 2];
        for (int i = 0; i < y.Length; i++)
        {
            int x = i % size - 128, row = i / size - 128;
            y[i] = (byte)Math.Clamp(190 - (x * x + row * row) / 160, 50, 190);
        }
        for (int i = 0; i < uv.Length; i += 2)
        {
            uv[i] = 106;
            uv[i + 1] = 155;
        }
        return new(y, size, uv, size, size, size, new(200, 200), new(128, 128));
    }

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
    public void LiveProjectionMovesDepthAndPoseMarkersTogetherAndClipsAtCameraEdges()
    {
        var shot = new RawDepthShot([new(20, 40, 0)], [Vector3.UnitZ],
            new(-32, 0, 0), new(32, 0, 0), new(0, 0, 200), default);
        var view = new RawPointCloudView(new SoftwareImagePipeline().CreateImage());
        var doc = new SVGDocument { Content = view, Size = (200, 200), FontUris = Xui.Core.Fonts.Inter.URIs };
        byte[] At(float x, float y, float z)
        {
            var projection = RawPointCloudView.LiveProjection(Matrix4x4.CreateTranslation(x, y, z),
                Matrix4x4.Identity, Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 2, 1, .01f, 10));
            view.ShowLive(shot, projection);
            using var png = new MemoryStream(); doc.WritePng(png); png.Position = 0;
            return PngDecoder.LoadRGBA(png, out _, out _);
        }
        static bool Near(byte[] pixels, int x, int y, Func<byte,byte,byte,bool> color)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int i = 4 * (200 * (y + dy) + x + dx);
                if (color(pixels[i], pixels[i+1], pixels[i+2])) return true;
            }
            return false;
        }
        static bool Dot(byte r, byte g, byte b) => r == g && g == b && r >= 54;
        static bool Eye(byte r, byte g, byte b) => b > 140 && b > r + 40;
        var center = At(0, 0, -.2f);
        Assert.True(Near(center, 110, 80, Dot));
        Assert.True(Near(center, 84, 97, Eye));
        var moved = At(.04f, .02f, -.2f);
        Assert.True(Near(moved, 130, 70, Dot));
        Assert.True(Near(moved, 104, 87, Eye));
        Assert.False(Near(moved, 110, 80, Dot));
        Assert.True(Near(At(.04f, .02f, -.4f), 115, 85, Dot));
        var outside = At(.4f, 0, -.2f);
        Assert.All(outside.Chunk(4), p => Assert.Equal(new byte[] { 20, 35, 45, 255 }, p));
    }

    [Fact]
    public void DrawsRecommendedTargetsSuccessfulShutterAnglesAndLiveRing()
    {
        var set = new RawCaptureSet();
        var right = CaptureAngle.FromCameraDirection(140, -10, 170);
        Assert.Equal(35, RawCaptureSet.Target(right));
        set.Add(Shot(right.Yaw, right.Pitch));
        set.Add(Shot(-2));
        set.Add(Shot(49, 18));
        var current = CaptureAngle.FromCameraDirection(-105, 30, 225);
        Assert.True(current.OnDisk().X < 0 && current.OnDisk().Y > 0);
        var guide = new RawCaptureGuide(set) { Current = current };
        Assert.InRange(new CaptureAngle(30, 0).OnDisk().X, .85f, .86f);
        Assert.Equal(1, new CaptureAngle(35, 0).OnDisk().X, 4);
        Assert.Equal(1, new CaptureAngle(58, 0).OnDisk().X, 4);
        var image = new SoftwareImagePipeline().CreateImage();
        var camera = new RawPointCloudView(image) { MinimumHeight = 250, MaximumHeight = 250 };

        var content = new VerticalStack();
        content.Add(camera); content.Add(guide);
        content.Add(new ScanStages(_ => { }));
        var doc = new SVGDocument { Content = content, Size = (330, 484), FontUris = Xui.Core.Fonts.Inter.URIs };
        var empty = doc.ToSVG();
        Assert.Contains("front camera", empty);
        Assert.Contains("looking for a face...", empty);
        Assert.Contains("modifier stack", empty);
        Assert.Contains("Preview", empty);
        Assert.Contains("Lens", empty);
        using (var waiting = File.Create(Path.Combine(AppContext.BaseDirectory, "RawCaptureWaiting.png"))) doc.WritePng(waiting);
        var lens = Matrix4x4.CreatePerspectiveFieldOfView(.85f, 330f / 250, .01f, 10);
        var headPose = Matrix4x4.CreateTranslation(.026f, .013f, -.3f);
        var projection = RawPointCloudView.LiveProjection(headPose, Matrix4x4.Identity, lens);
        Assert.Equal(projection, RawPointCloudView.LiveProjection(headPose, Matrix4x4.Identity,
            lens * Matrix4x4.CreateScale(-1, 1, 1)));
        var pixels = new uint[330 * 250];
        SyntheticCamera().DrawPreview(pixels, 330, 250,
            RawPointCloudView.LiveProjection(Matrix4x4.Identity, Matrix4x4.Identity, lens));
        var shot = WeightInspectionTest.SyntheticShot(step: 3);
        camera.ShowLive(null, projection, pixels, (shot.LeftEye, shot.RightEye));
        var tracking = doc.ToSVG();
        Assert.Equal(2, tracking.Split("#779EFF").Length - 1);
        Assert.Contains("#FFCC55", tracking);
        using (var pending = File.Create(Path.Combine(AppContext.BaseDirectory, "RawTrackingBeforeDepth.png")))
            doc.WritePng(pending);
        camera.ShowLive(shot, projection, pixels);
        var svg = XDocument.Parse(doc.ToSVG().TrimStart('\uFEFF'));
        var paths = svg.Descendants().Where(e => e.Name.LocalName == "path");
        Assert.DoesNotContain("looking for a face...", svg.Root!.Value);
        Assert.Equal(2, paths.Count(p => (string?)p.Attribute("stroke") == "#779EFF"));
        Assert.Single(paths, p => (string?)p.Attribute("stroke") == "#FFCC55");
        Assert.Equal(2, paths.Count(p => (string?)p.Attribute("fill") == "#32FF48"));
        Assert.Equal(2, paths.Count(p => (string?)p.Attribute("stroke") == "#FFFFFF"));
        Assert.Single(paths, p => (string?)p.Attribute("fill") == "#727B8D");
        Assert.Contains("tap Capture", svg.Root!.Value);
        Assert.Contains("35° left and 35° right", svg.Root.Value);
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawCaptureGuide.png"));
        doc.WritePng(png);
    }
}
