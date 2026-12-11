using System.Runtime.CompilerServices;
using Xui.Apps.DemoApp.Examples;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp.Example;

/// <summary>
/// Component tests for the AnimatedHeartExample.
/// Renders the heart at key time points within its beat cycle (BPM=72, cycle≈0.833s)
/// and compares SVG snapshots to verify the animation produces correct output.
///
/// Key phases within a single heartbeat cycle:
///   t=0.00s  (x=0.00) — Rest: no pulse, heart at natural scale.
///   t=0.10s  (x=0.12) — Primary peak: heart maximally expanded.
///   t=0.25s  (x=0.30) — Gap: between primary and secondary pulses, heart at rest.
///   t=0.35s  (x=0.42) — Secondary peak: heart expanded (smaller echo pulse).
/// </summary>
public class AnimatedHeartExampleTest
{
    [Theory]
    [InlineData("AnimatedHeart.Rest", 0.0)]
    [InlineData("AnimatedHeart.PrimaryPeak", 0.10)]
    [InlineData("AnimatedHeart.BetweenPulses", 0.25)]
    [InlineData("AnimatedHeart.SecondaryPeak", 0.35)]
    public void SvgSnapshotAtTimePoint(string name, double timeSeconds)
    {
        var view = new AnimatedHeartExample();
        var actual = RenderAtTime(view, TimeSpan.FromSeconds(timeSeconds));

        SoftwareGalleryTest.CaptureSnapshot(name, new AnimatedHeartExample(), TimeSpan.FromSeconds(timeSeconds));

        var expectedPath = GetSnapshotPath($"Snapshots/{name}.svg");
        var actualPath = GetSnapshotPath($"Snapshots/{name}.Actual.svg");

        string expected;
        try
        {
            expected = File.ReadAllText(expectedPath);
        }
        catch
        {
            expected = "";
        }

        try
        {
            Assert.Equal(expected, actual);
        }
        catch
        {
            File.WriteAllText(actualPath, actual);
            throw;
        }
    }

    private static string GetSnapshotPath(string fileName, [CallerFilePath] string callerPath = "")
    {
        var sourceDir = Path.GetDirectoryName(callerPath)!;
        return Path.Combine(sourceDir, fileName);
    }

    private static string RenderAtTime(View view, TimeSpan animationTime)
    {
        var size = new Size(600, 400);
        using var stream = new MemoryStream();
        using (var context = new SvgDrawingContext(size, stream, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
        {
            var frame = new LayoutFrameContext(TimeSpan.Zero, animationTime, context, context, default);
            var update = new LayoutUpdate(
                LayoutPass.Animate | LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
                new ArrangeConstraints(size, default, (0, 0)));
            LayoutMeasurements measurements = default;
            view.Update(in frame, in update, ref measurements);
        }
        stream.Position = 0;
        return new StreamReader(stream).ReadToEnd();
    }
}
