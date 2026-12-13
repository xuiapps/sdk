using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Math2D;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;

namespace Xui.Tests.DemoApp.Example;

public class RawDepthTest
{
    [Fact]
    public void ReadsEveryValidPixelInsideTheEyeEllipsoidIncludingBoundaryAndSkipsRowPadding()
    {
        float[] depth = [.25f, .25f, .25f, .25f, .25f, .25f, .25f, float.NaN, 0, float.PositiveInfinity];
        var headPose = Matrix4x4.CreateTranslation(.01f, 0, .25f);
        var cloud = RawDepthPoints.Read(depth, 4, 2, 5, new(8, 4), new(10, 10), new(0, 0),
            default, [], headPose, new(-20, 0, 0), new(40, 0, 0)).Points;
        Assert.Equal(5, cloud.Length);
        Assert.Equal(new Vector3(110, 0, 0), cloud[2]);
        Assert.InRange(Vector3.Distance(cloud[3], new(10, -50, 0)), 0, .001f);
        Assert.InRange(Vector3.Distance(cloud[4], new(60, -50, 0)), 0, .001f);
    }

    [Fact]
    public void CropExtendsElevenCentimetersToBothTemples()
    {
        var depth = Enumerable.Repeat(.25f, 225).ToArray();
        var cloud = RawDepthPoints.Read(depth, 225, 1, 225, new(225, 1), new(250, 250), new(112, 0),
            default, [], Matrix4x4.CreateTranslation(0, 0, .25f), new(-32, 0, 0), new(32, 0, 0)).Points;
        Assert.Equal(221, cloud.Length);
        Assert.Equal(-110f, cloud[0].X, 3);
        Assert.Equal(110f, cloud[^1].X, 3);
    }

    [Fact]
    public void VerticalCropPreservesTheAsymmetricEllipsoidProportions()
    {
        var depth = Enumerable.Repeat(.25f, 157).ToArray();
        var cloud = RawDepthPoints.Read(depth, 1, 157, 1, new(1, 157), new(250, 250), new(0, 89),
            default, [], Matrix4x4.CreateTranslation(0, 0, .25f), new(-32, 0, 0), new(32, 0, 0)).Points;
        Assert.Equal(155, cloud.Length);
        Assert.Equal(88f, cloud[0].Y, 3);
        Assert.Equal(-66f, cloud[^1].Y, 3);
    }

    [Fact]
    public void PointsInsideEitherEyeAreRetainedWithZeroWeight()
    {
        var shot = RawDepthPoints.Read(Enumerable.Repeat(.25f, 121 * 7).ToArray(),
            121, 7, 121, new(121, 7), new(250, 250), new(60, 3), default, [],
            Matrix4x4.CreateTranslation(0, 0, .25f), new(-32, 0, 0), new(32, 0, 0));
        Assert.Equal(847, shot.Points.Length);
        foreach (int x in new[] { -49, -32, -15, 15, 32, 49 })
            Assert.Equal(0, shot.Weights[3 * 121 + 60 + x]);
        Assert.Equal(255, shot.Weights[3 * 121 + 60]);
        Assert.Contains(shot.Points, p => Math.Abs(p.X - 32) < 1);
    }

    [Fact]
    public void TwoCameraPosesRecoverTheSameHeadLocalPoint()
    {
        Vector3[] Read(Matrix4x4 cameraToHead, int principalX) =>
            RawDepthPoints.Read([.25f], 1, 1, 1, new(1, 1), new(10, 10), new(principalX, 0),
                default, [], cameraToHead, new(-50, 0, 0), new(50, 0, 0)).Points;
        var a = Read(Matrix4x4.CreateTranslation(0, 0, .25f), -1);
        var b = Read(Matrix4x4.CreateRotationZ(MathF.PI) * Matrix4x4.CreateTranslation(0, 0, .25f), 1);
        Assert.InRange(Vector3.Distance(Assert.Single(a), Assert.Single(b)), 0, .001f);
        Assert.InRange(a[0].X, 24.99f, 25.01f);
    }

    [Fact]
    public void LivePreviewOverlaysOnlyEyesAndHeadOrigin()
    {
        var face = FaceSurfaceTest.SyntheticSurface() with { Mesh = [], Indices = [], Observations = [] };
        var view = new FaceSurfaceView { CameraImage = FaceSurfaceTest.SyntheticCameraImage(), Surface = face, ShowHeadOrigin = true };
        var document = new SVGDocument { Content = view, Size = (240, 320), FontUris = Xui.Core.Fonts.Inter.URIs };
        var svg = document.ToSVG();
        Assert.Contains("#FFCC55", svg);
        Assert.DoesNotContain("width=\"2\" height=\"2\"", svg);
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawDepthMarkers.png"));
        document.WritePng(png);
    }

    [Fact]
    public void DragAndPinchInspectTwoSyntheticHalfClouds()
    {
        var left = new List<Vector3>();
        var right = new List<Vector3>();
        for (int y = -76; y <= 76; y += 2)
        for (int x = -63; x <= 63; x += 2)
        {
            float oval = 1 - x * x / (64f * 64) - y * y / (78f * 78);
            if (oval <= 0) continue;
            float nose = 21 * MathF.Exp(-x * x / 75f - (y + 6) * (y + 6) / 370f);
            float eye = 10 * MathF.Exp(-MathF.Pow(Math.Abs(x) - 27, 2) / 110f - (y - 10) * (y - 10) / 50f);
            (x < 0 ? left : right).Add(new(x, y, 44 * MathF.Sqrt(oval) + nose - eye));
        }
        var image = new SoftwareImagePipeline().CreateImage();
        RawDepthShot Shot(List<Vector3> points) => new(points.ToArray(), points.Select(p =>
            Vector3.Normalize(new Vector3(p.X / 64, p.Y / 78, p.Z / 44))).ToArray(),
            new(-32, 0, 0), new(32, 0, 0), new(0, 0, 250), default);
        var view = new RawPointCloudView(image, [Shot(left), Shot(right)], Vector3.Zero);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 300, 320), Content = view };
        var doc = new SVGDocument { Content = window.RootView, Size = (300, 320), FontUris = Xui.Core.Fonts.Inter.URIs };
        doc.ToSVG();
        var start = view.LocalToGlobal(view.Frame.Center);
        void Touch(int id, TouchPhase phase, int x)
        {
            var e = new TouchEventRef([new Touch { Index = id, Phase = phase, Position = new(start.X + x, start.Y) }]);
            window.OnTouch(ref e);
        }
        Touch(1, TouchPhase.Start, -60);
        Touch(1, TouchPhase.Move, -10);
        Assert.Equal(30, (double)view.Yaw, 3);
        Touch(2, TouchPhase.Start, 30);
        Touch(2, TouchPhase.Move, 50);
        Assert.Equal(1.5, (double)view.Zoom, 3);
        Touch(1, TouchPhase.End, -10);
        Touch(2, TouchPhase.Move, 60);
        Assert.Equal(36, (double)view.Yaw, 3);
        Touch(2, TouchPhase.End, 60);
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawDepthCloud.png"));
        doc.WritePng(png);
    }
}
