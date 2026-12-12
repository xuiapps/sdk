using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;

namespace Xui.Tests.DemoApp.Example;

public class PointCloudAlignmentTest
{
    private static Vector3[] Front()
    {
        var points = new List<Vector3>();
        for (int y = -40; y <= 40; y++)
        for (int x = -65; x <= 65; x++)
        {
            float oval = 1 - x * x / (70f * 70) - y * y / (60f * 60);
            if (oval <= 0) continue;
            float nose = 22 * MathF.Exp(-x * x / 75f - (y + 6) * (y + 6) / 370f);
            float eye = 10 * MathF.Exp(-MathF.Pow(Math.Abs(x) - 27, 2) / 110f - (y - 10) * (y - 10) / 50f);
            points.Add(new(x, y, 44 * MathF.Sqrt(oval) + nose - eye));
        }
        return points.ToArray();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void RecoversKnownRigidOffsetOnOverlappingSideWithOutliers(int side)
    {
        var front = Front();
        Vector3 pivot = new(0, 8, 3);
        var overlap = front.Where(p => side * p.X > -5).ToArray();
        var offset = Matrix4x4.CreateRotationY(side * .06f) * Matrix4x4.CreateTranslation(2 * side, -2, 3);
        var raw = overlap.Select(p => Vector3.Transform(p - pivot, offset) + pivot).ToArray();
        var fit = new PointCloudAlignment(front, pivot).Align([..raw, ..raw.Where((_, i) => i % 10 == 0).Select(p => p + new Vector3(0, 0, 22))]);
        Assert.True(fit.Accepted);
        Assert.Equal(Matrix4x4.Identity, fit.At(0));
        Assert.InRange(fit.Overlap, .6f, 1);
        var aligned = fit.At(1);
        float mean = raw.Zip(overlap, (p, truth) => Vector3.Distance(Vector3.Transform(p - pivot, aligned) + pivot, truth)).Average();
        Assert.InRange(mean, 0, .8f);
    }

    [Fact]
    public void ObliqueReferenceReturnsTheCorrectionInHeadCoordinates()
    {
        var rotation = Matrix4x4.CreateRotationX(.24f) * Matrix4x4.CreateRotationY(.8f);
        var reference = Front().Select(p => Vector3.Transform(p, rotation)).ToArray();
        var axis = Vector3.TransformNormal(Vector3.UnitZ, rotation);
        var moving = reference.Select(p => p + new Vector3(3, -2, 1)).ToArray();
        var fit = new PointCloudAlignment(reference, default, axis).Align(moving);
        Assert.True(fit.Accepted);
        float mean = moving.Zip(reference, (p, truth) => Vector3.Distance(Vector3.Transform(p, fit.At(1)), truth)).Average();
        Assert.InRange(mean, 0, .8f);
    }

    [Fact]
    public void FlatAndNonoverlappingSurfacesKeepOriginalPose()
    {
        var front = Front();
        var solver = new PointCloudAlignment(front, default);
        var missing = solver.Align(front.Select(p => p + new Vector3(200, 0, 0)).ToArray());
        Assert.False(missing.Accepted);
        var flat = front.Select(p => p with { Z = 0 }).ToArray();
        var singular = new PointCloudAlignment(flat, default).Align(flat);
        Assert.False(singular.Accepted);
        Assert.Equal(Matrix4x4.Identity, singular.At(1));
    }

    [Fact]
    public void SlidersIndependentlyBlendSidePosesInTheRotatableViewer()
    {
        var front = Front();
        var left = front.Where(p => p.X < 8).Select(p => p + new Vector3(-4, 2, 3)).ToArray();
        var right = front.Where(p => p.X > -8).Select(p => p + new Vector3(4, -2, 3)).ToArray();
        var solver = new PointCloudAlignment(front, default);
        var view = new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [front, left, right], default) { MinimumHeight = 250 };
        var layout = new VerticalStack();
        layout.Add(view);
        CloudAlignmentSlider Add(bool isLeft, Vector3[] points)
        {
            var fit = solver.Align(points);
            Assert.True(fit.Accepted);
            view.SetAlignment(isLeft ? 1 : 2, fit, 1);
            var slider = new CloudAlignmentSlider(isLeft ? 1 : 2, isLeft ? "#2 · −30°" : "#3 · +30°", fit, v => view.SetAlignment(isLeft ? 1 : 2, fit, v));
            layout.Add(slider);
            return slider;
        }
        var a = Add(true, left);
        var b = Add(false, right);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 320, 350), Content = layout };
        var doc = new SVGDocument { Content = window.RootView, Size = (320, 350), FontUris = Xui.Core.Fonts.Inter.URIs };
        doc.ToSVG();
        void Touch(TouchPhase phase, Point position)
        {
            var e = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = position }]);
            window.OnTouch(ref e);
        }
        var center = view.LocalToGlobal(view.Frame.Center);
        Touch(TouchPhase.Start, center);
        Touch(TouchPhase.Move, new(center.X + 32, center.Y));
        Touch(TouchPhase.End, new(center.X + 32, center.Y));
        void Set(CloudAlignmentSlider slider, float fraction)
        {
            var point = slider.LocalToGlobal(new(slider.Frame.Left + 12 + fraction * (slider.Frame.Width - 24), slider.Frame.Center.Y));
            Touch(TouchPhase.Start, point);
            Touch(TouchPhase.End, point);
        }
        Set(a, 0);
        Set(b, .5f);
        Assert.Equal(0, (double)a.Value);
        Assert.Equal(.5, (double)b.Value, 3);
        Assert.Equal(18, (double)view.Yaw, 3);
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawDepthAlignment.png"));
        doc.WritePng(png);
    }
}
