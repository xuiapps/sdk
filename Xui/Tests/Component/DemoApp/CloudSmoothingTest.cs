using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Tests.DemoApp.Example;

public class CloudSmoothingTest
{
    private static RawDepthShot Read(float[] z, int w) =>
        RawDepthPoints.Read(z, w, z.Length / w, w, new(w, z.Length / w), new(250),
            new(w / 2, z.Length / w / 2), default, [], Matrix4x4.CreateTranslation(0, 0, .25f),
            new(-32, 0, 0), new(32, 0, 0));

    [Theory]
    [InlineData(0, 255)]
    [InlineData(1, 223)]
    [InlineData(7, 32)]
    [InlineData(8, 0)]
    public void MissingAndDistantNeighborsReduceTheCenterWeight(int missing, byte expected)
    {
        var z = Enumerable.Repeat(.25f, 49).ToArray();
        for (int i = 0; i < missing; i++) z[i] = i % 2 == 0 ? 0 : .256f;
        var shot = Read(z, 7);
        int center = Array.FindIndex(shot.Points, p => p.LengthSquared() < .0001f);
        Assert.Equal(expected, shot.NeighborhoodSupport[center]);
        Assert.Equal(expected, shot.Weights[center]);
        Assert.Equal(0, shot.NeighborhoodSupport[^1]);
    }

    [Fact]
    public void SmoothingAttenuatesJitterPreservesGapsAndCanBeUndone()
    {
        var z = Enumerable.Repeat(.25f, 225).ToArray();
        z[112] += .001f;
        z[111] = 0;
        var shot = Read(z, 15);
        var raw = shot.Points.ToArray();
        int center = Array.FindIndex(raw, p => p.X == 0 && p.Y == 0);
        var two = CloudSmoothing.Apply(shot, 2);
        var eight = CloudSmoothing.Apply(shot, 8);
        Assert.InRange(-two[center].Z, .01f, .8f);
        Assert.InRange(-eight[center].Z, 0, -two[center].Z);
        Assert.Equal(raw.Length, eight.Length);
        Assert.Equal(raw, shot.Points);
        Assert.Same(shot.Points, CloudSmoothing.Apply(shot, 0));
        z[112] = .257f;
        shot = Read(z, 15);
        Assert.InRange(Math.Abs(CloudSmoothing.Apply(shot, 8)[center].Z), 0, .35f);
    }

    [Fact]
    public void EightMillimeterSliderMovesNoisyVerticesAndRepaintsTheSameProfile()
    {
        const int w = 111, h = 91;
        var depth = new float[w * h];
        var random = new Random(406);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = x - w / 2, v = y - h / 2;
            if (u * u / 3000 + v * v / 1950 >= 1) continue;
            float ridge = 15 * MathF.Exp(-u * u / 130 - v * v / 475);
            float noise = random.NextSingle() * 4 - 2 + ((y * w + x) % 31 == 0 ? 9 : 0);
            depth[y * w + x] = .25f - (ridge + noise) / 1000;
        }
        var shot = Read(depth, w);
        var view = new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [shot], shot.Center) { MinimumHeight = 180 };
        var layout = new VerticalStack();
        layout.Add(view);
        SmoothingSlider? slider = null;
        slider = new SmoothingSlider(radius =>
        {
            var (positions, shift) = CloudSmoothing.ApplyAll([shot], radius);
            view.ShowSmoothed(positions);
            slider!.RmsShiftMm = shift;
        });
        layout.Add(slider);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 320, 230), Content = layout };
        var doc = new SVGDocument { Content = window.RootView, Size = (320, 230), FontUris = Xui.Core.Fonts.Inter.URIs };
        doc.ToSVG();
        void Touch(TouchPhase phase, Point p)
        {
            var e = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = p }]);
            window.OnTouch(ref e);
        }
        byte[] Capture(bool eight, string? name = null)
        {
            var p = slider.LocalToGlobal(new(eight ? slider.Frame.Right - 12 : slider.Frame.Left + 12, slider.Frame.Center.Y));
            Touch(TouchPhase.Start, p);
            Touch(TouchPhase.End, p);
            using var png = new MemoryStream();
            doc.WritePng(png);
            if (name is not null) File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, name), png.ToArray());
            png.Position = 0;
            var pixels = PngDecoder.LoadRGBA(png, out int width, out _);
            return pixels[..(width * 180 * 4)];
        }

        var front = Capture(false);
        var frontSmoothed = Capture(true);
        Assert.True(ChangedPixels(front, frontSmoothed) > 100);
        var start = view.LocalToGlobal(view.Frame.Center);
        var end = new Point(start.X + view.Frame.Width / 2, start.Y);
        Touch(TouchPhase.Start, start);
        Touch(TouchPhase.Move, end);
        Touch(TouchPhase.End, end);
        Assert.Equal(90, (double)view.Yaw, 3);

        var raw = Capture(false, "RawSmoothingOff.png");
        var smooth = Capture(true, "RawSmoothing8mm.png");
        Assert.InRange(slider.RmsShiftMm, 1, 4);
        Assert.True(ChangedPixels(raw, smooth) > 200);
        Assert.Equal(raw, Capture(false));

        static int ChangedPixels(byte[] a, byte[] b)
        {
            int changed = 0;
            for (int i = 0; i < a.Length; i += 4)
                if (a[i] != b[i]) changed++;
            return changed;
        }
    }

    [Fact]
    public void TiltedPlaneAndUnsupportedPointsKeepTheirShape()
    {
        Vector3[] points = (from y in Enumerable.Range(-12, 25)
                            from x in Enumerable.Range(-12, 25)
                            select new Vector3(x, y, .45f * x - .35f * y)).Append(new(40, 0, -8)).ToArray();
        var shot = new RawDepthShot(points, new Vector3[points.Length], new(-32, 0, 0), new(32, 0, 0), new(0, 0, 250), default);
        var smoothed = CloudSmoothing.Apply(shot, 8);
        Assert.All(points.Zip(smoothed), pair => Assert.InRange(Vector3.Distance(pair.First, pair.Second), 0, .001f));
    }

    [Fact]
    public void SupportedDepthStepSurvivesAtEightMillimeters()
    {
        var points = (from y in Enumerable.Range(-12, 25)
                      from x in Enumerable.Range(-12, 25)
                      select new Vector3(x, y, x < 0 ? 0 : 10)).ToArray();
        var shot = new RawDepthShot(points, new Vector3[points.Length], new(-32, 0, 0), new(32, 0, 0), new(0, 0, 250), default);
        var smoothed = CloudSmoothing.Apply(shot, 8);
        Assert.All(points.Zip(smoothed), pair => Assert.InRange(Vector3.Distance(pair.First, pair.Second), 0, .001f));
    }

    [Fact]
    public void LegacyFileEstimatesSupportFromTheStoredRasterOrder()
    {
        var z = Enumerable.Repeat(.25f, 121).ToArray();
        z[59] = 0;
        var shot = Read(z, 11);
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.xuiscan");
        try
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                void V(Vector3 v) { writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z); }
                writer.Write("XuiRawFace"); writer.Write(1); writer.Write(1);
                V(shot.LeftEye); V(shot.RightEye); V(shot.Camera);
                writer.Write(0f); writer.Write(0f); writer.Write(shot.Points.Length);
                for (int i = 0; i < shot.Points.Length; i++) { V(shot.Points[i]); V(shot.Normals[i]); }
            }
            var restored = Assert.Single(RawScanFile.Load(path));
            Assert.Equal(shot.NeighborhoodSupport, restored.NeighborhoodSupport);
            Assert.Equal(shot.Points, restored.Points);
        }
        finally { File.Delete(path); }
    }
}
