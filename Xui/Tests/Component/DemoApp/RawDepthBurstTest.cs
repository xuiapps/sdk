using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp.Example;

public class RawDepthBurstTest
{
    private static Matrix4x4 Pose(float x = 0) => Matrix4x4.CreateTranslation(x, 0, .25f);

    private static RawDepthShot? Frame(RawDepthBurst burst, float[] z, int w, int h, double time, Matrix4x4 pose) =>
        burst.Add(z, w, h, z.Length / h, new(w, h), new(250), new(w / 2, h / 2), default, [],
            pose, new(-32, 0, 0), new(32, 0, 0), default, time);

    [Fact]
    public void ColorOnlyDisplayTicksCannotStarveStartupOrRepeatedCaptures()
    {
        var timing = new DepthFrameTiming();
        Assert.True(timing.ShowPreview(1, false));
        Assert.False(timing.TakeDepth(1, 0, false));
        Assert.False(timing.ShouldReplace(1.015, 0));
        Assert.True(timing.ShouldReplace(1.015, 1.016));
        Assert.True(timing.TakeDepth(1.017, 1.016, false));
        Assert.True(timing.ShowPreview(1.017, true));
        Assert.False(timing.ShowPreview(1.1, false));
        Assert.True(timing.ShowPreview(1.3, false));

        var burst = new RawDepthBurst();
        for (int capture = 0; capture < 4; capture++)
        {
            double start = 1.31 + capture * .5;
            Assert.True(timing.TakeDepth(start, start, false));
            Assert.True(timing.ShowPreview(start, true));
            RawDepthShot? shot = null;
            for (int i = 1; i <= 3; i++)
            {
                double depth = start + i / 30.0;
                // Every display tick lands on a color-only frame after depth arrived.
                Assert.False(timing.ShouldReplace(depth, 0));
                Assert.True(timing.TakeDepth(depth, depth, true));
                Assert.False(timing.TakeDepth(depth + .016, depth, true));
                shot = Frame(burst, [.25f], 1, 1, depth, Pose());
            }
            Assert.Single(shot!.Points);
            Assert.True(timing.ShowPreview(start + .48, false));
        }
    }

    [Fact]
    public void ReprojectsAcrossPixelsAndRequiresIndependentDepthSupport()
    {
        var burst = new RawDepthBurst();
        Assert.Null(Frame(burst, [0, 0, .25f, 0, .21f, 9], 5, 1, 1, Pose()));
        Assert.Null(Frame(burst, [0, 0, .25f, 0, .21f, 9], 5, 1, 1, Pose()));
        Assert.Equal(1, burst.Count);
        Assert.Null(Frame(burst, [0, .251f, 0, 0, 0, 9], 5, 1, 1.03, Pose(.001f)));
        var shot = Frame(burst, [0, .22f, 0, 0, 0, 9], 5, 1, 1.06, Pose(.001f));
        var point = Assert.Single(shot!.Points);
        Assert.Equal(0f, point.X, 3);
        Assert.Equal(-.5f, point.Z, 3);
        Assert.Equal(0, burst.Count);
    }

    [Fact]
    public void MotionTrackingGapsAndCancellationRestartTheBurst()
    {
        var burst = new RawDepthBurst();
        var turned = Matrix4x4.CreateRotationZ(.08f) * Pose(.012f);
        void Add(double time, Matrix4x4 pose, int expected)
        {
            Assert.Null(Frame(burst, [.25f], 1, 1, time, pose));
            Assert.Equal(expected, burst.Count);
        }
        Add(0, Pose(), 1);
        Add(.03, Pose(.012f), 1);
        Add(.06, turned, 1);
        Add(.09, turned, 2);
        Add(1, turned, 1);
        burst.Reset();
        Add(1.03, turned, 1);
        Add(1.06, turned, 2);
        Assert.Single(Frame(burst, [.25f], 1, 1, 1.09, turned)!.Points);
    }

    [Fact]
    public void AveragesJitterRejectsSpikesAndPreservesADepthStep()
    {
        const int w = 111, h = 81;
        var truth = new float[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = x - w / 2, v = y - h / 2;
            if (u * u / 2900 + v * v / 1600 >= 1) continue;
            truth[y * w + x] = .25f - .018f * MathF.Exp(-u * u / 70 - v * v / 300) - (x < 32 ? .007f : 0);
        }
        var burst = new RawDepthBurst();
        var random = new Random(231);
        RawDepthShot? fused = null, single = null;
        for (int frame = 0; frame < 3; frame++)
        {
            var z = truth.Select((d, i) => d == 0 ? 0 : d + random.NextSingle() * .002f - .001f +
                ((i + 11 * frame) % 31 == 0 ? .013f : 0)).ToArray();
            if (frame == 0)
                single = RawDepthPoints.Read(z, w, h, w, new(w, h), new(250), new(w / 2, h / 2), default, [],
                    Pose(), new(-32, 0, 0), new(32, 0, 0));
            fused = Frame(burst, z, w, h, 1 + .03 * frame, Pose());
        }
        var expected = truth.Where(d => d > 0).Select(d => (.25f - d) * 1000).ToArray();
        Assert.Equal(expected.Length, fused!.Points.Length);
        float Rms(RawDepthShot s) => MathF.Sqrt(s.Points.Zip(expected, (p, z) => (p.Z - z) * (p.Z - z)).Average());
        Assert.True(Rms(fused) < Rms(single!) / 3);
        Assert.All(fused.Points.Zip(expected), pair => Assert.InRange(Math.Abs(pair.First.Z - pair.Second), 0, 1.01f));

        var content = new VerticalStack();
        foreach (var (title, shot) in new[] { ("One frame", single!), ("Three frames fused", fused) })
        {
            content.Add(new Label { Text = $"{title} · {Rms(shot):F2} mm RMS error", TextColor = Colors.Black, FontSize = 14, FontFamily = "Inter", MinimumHeight = 24 });
            content.Add(new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [shot], shot.Center) { MinimumHeight = 165 });
        }
        var doc = new SVGDocument { Content = new Border { Content = content, BackgroundColor = Colors.White }, Size = (300, 378), FontUris = Xui.Core.Fonts.Inter.URIs };
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawDepthBurst.png"));
        doc.WritePng(png);
    }
}
