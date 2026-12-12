using System.Numerics;
using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Software;

namespace Xui.Tests.DemoApp.Example;

public class FaceScanSequenceTest
{
    private readonly FaceScanSequence scan = new();
    private Guid anchor = Guid.NewGuid();
    private double time;
    private readonly FaceSurface face = new([new(-30, 0, 0), new(0, 0, 20), new(30, 0, 0), new(0, 20, 0)],
        [0, 1, 3, 1, 2, 3], new Vector3?[4], new(32, 0, 0), new(-32, 0, 0))
    {
        Regions = [DominoMask.Region.LeftTurn, DominoMask.Region.Front, DominoMask.Region.RightTurn, DominoMask.Region.Nose]
    };

    // Camera moves toward the subject's right eye when the subject turns to their left.
    private void Observe(float yaw, int frames = 1, bool depth = true, float pitch = 0, Vector3?[]? observations = null, float distanceMm = 250)
    {
        var angle = yaw * MathF.PI / 180;
        var camera = distanceMm * new Vector3(MathF.Sin(angle), MathF.Tan(pitch * MathF.PI / 180), MathF.Cos(angle));
        var samples = new Vector3?[4];
        if (depth)
        {
            int vertex = yaw < -10 ? 0 : yaw > 10 ? 2 : 1;
            samples[vertex] = face.Mesh[vertex];
        }
        var frame = face with { Observations = observations ?? samples };
        for (int i = 0; i < frames; i++)
        {
            time += 0.1;
            scan.Observe(anchor, time, camera, frame, () => FaceSurfaceTest.SyntheticCameraImage((int)yaw / 3));
        }
    }

    private void Calibrate()
    {
        Observe(0, 9, depth: false);
        Assert.True(scan.Calibrated);
        Assert.Null(scan.Countdown);
    }

    [Theory]
    [InlineData(-30)]
    [InlineData(30)]
    public void CalibrationThenFiveSecondsAndThreeSecondsOfFeedbackPerPose(int firstSide)
    {
        Observe(0, 60, distanceMm: 310);
        Assert.False(scan.Calibrated);
        Assert.Null(scan.ActiveRegion);
        Observe(0, 4);
        Observe(0, distanceMm: 210);
        Observe(0, 4);
        Assert.False(scan.Calibrated);
        Calibrate();
        Observe(firstSide, 60);
        Assert.Empty(scan.Photos);
        foreach (int angle in new[] { 0, firstSide, -firstSide })
        {
            for (int frame = 0; frame < 12 && scan.Countdown is null; frame++) Observe(angle);
            for (int digit = 5; digit > 0; digit--)
            {
                Assert.Equal(digit, scan.Countdown);
                Observe(angle, digit == 5 ? 13 : 10);
            }
            Assert.True(scan.IsBlinking);
            Assert.False(scan.HasShot(angle));
            Observe(-angle, 24, depth: false);
            Assert.True(scan.IsBlinking);
            Observe(-angle, 8, depth: false);
            Assert.True(scan.HasShot(angle));
            Assert.False(scan.IsBlinking);
        }
        Assert.True(scan.Complete);
        Assert.Equal(3, scan.Photos.Distinct().Count());
        Assert.Null(scan.Result!.Observations[3]);
        Assert.Empty(scan.Result.Indices); // Both original triangles span the missing vertex.
    }

    [Fact]
    public void TrackingLossBadPoseDistanceAndStaleDepthResetButOneNoisyFrameDoesNot()
    {
        Calibrate();
        Observe(0, 35);
        scan.LostTracking();
        Assert.Null(scan.Countdown);
        Observe(0, 20);
        Observe(0, pitch: 25);
        Assert.Null(scan.Countdown);
        Observe(0, 20);
        Observe(0, distanceMm: 281);
        Assert.Null(scan.Countdown);
        Observe(0, 20);
        Observe(0, 10, depth: false);
        Assert.Null(scan.Countdown);
        Observe(0, 20);
        Vector3?[] moving = [null, new(0, 0, 32), null, null];
        Observe(0, observations: moving);
        Assert.NotNull(scan.Countdown);
        time += 1;
        Observe(0, 16);
        Assert.Empty(scan.Photos);
        Observe(0, 82);
        Assert.True(scan.HasShot(0));
        Assert.Null(scan.ActiveRegion);
        Observe(30);
        Assert.Equal(DominoMask.Region.RightTurn, scan.ActiveRegion);
        var photo = Assert.Single(scan.Photos);
        anchor = Guid.NewGuid();
        Observe(-30);
        Assert.Empty(scan.Photos);
        Assert.False(scan.Calibrated);
        Assert.Equal(new Size(1, 1), photo.Size);
    }

    [Theory]
    [InlineData(DominoMask.Region.Nose)]
    [InlineData(DominoMask.Region.Coverage)]
    public void MeasuredTopologyUsesRepeatedInliersAndPrefersEachTemplesOwnPose(DominoMask.Region additional)
    {
        Calibrate();
        face.Regions[3] = additional;
        Vector3?[] samples = [new(-30, 0, 7), null, null, new(0, -30, 40)];
        Observe(0, 60, observations: samples);
        Assert.Empty(scan.Photos);
        samples[1] = face.Mesh[1];
        // Mutate the same buffer as ARKit does. Alternate inliers and inject a nose spike.
        for (int i = 0; i < 98; i++)
        {
            samples[3] = new(0, -30, i >= 20 && i < 25 ? 85 : i / 5 % 2 == 0 ? 40 : 42);
            Observe(0, observations: samples);
        }
        Assert.True(scan.HasShot(0));
        samples[3] = null;
        samples[2] = new(32, 0, 3);
        Observe(30, 98, observations: samples);
        samples[0] = new(-32, 0, 2);
        Observe(-30, 98, observations: samples);
        var result = Assert.IsType<FaceSurface>(scan.Result);
        Assert.InRange(result.Mesh[3].Z, 40.2f, 41.8f);
        Assert.Equal(samples[0], result.Observations[0]);
        Assert.Equal(samples[2], result.Observations[2]);
        Assert.Equal(result.Mesh[3], result.Observations[3]);
        Assert.Equal(face.Indices, result.Indices);
        Assert.NotEqual(face.Mesh[0], result.Mesh[0]);
        Assert.Equal(64, result.Ipd);
    }

    [Fact]
    public void SparseSamplesCannotTriggerAndLosingTrackingDuringFeedbackStillCompletes()
    {
        Calibrate();
        Array.Fill(face.Regions, DominoMask.Region.Front);
        Observe(0, 60);
        Assert.Null(scan.Countdown);
        Vector3?[] samples = [face.Mesh[0], face.Mesh[1], null, null];
        Observe(0, 66, observations: samples);
        Assert.True(scan.IsBlinking);
        scan.LostTracking(time + 3.1);
        Assert.True(scan.HasShot(0));
        Assert.Null(scan.DistanceCm);
        scan.Reset();
        Assert.False(scan.Calibrated);
        Assert.Empty(scan.Photos);
    }

    [Fact]
    public void BlinkAlternatesForThreeSecondsBeforeOKAndCancelClearsThePhoto()
    {
        Calibrate();
        while (!scan.IsBlinking && time < 8) Observe(0);
        Assert.True(scan.IsBlinking);
        double capturedAt = time;
        Assert.True(scan.BlinkLit);
        Assert.Null(scan.ActiveRegion);
        scan.LostTracking(capturedAt + 0.6);
        Assert.False(scan.BlinkLit);
        scan.LostTracking(capturedAt + 1.1);
        Assert.True(scan.BlinkLit);
        scan.LostTracking(capturedAt + 2.99);
        Assert.False(scan.HasShot(0));
        scan.LostTracking(capturedAt + 3.01);
        Assert.True(scan.HasShot(0));
        Assert.Contains("OK", scan.Prompt);
        var photo = Assert.Single(scan.Photos);
        scan.Reset();
        Assert.Equal(new Size(1, 1), photo.Size);
        Assert.Null(scan.Result);
    }

    [Fact]
    public void IsolatedDepthReadCannotFillAHoleInTheFinalTriangles()
    {
        Calibrate();
        Vector3?[] samples = [face.Mesh[0], face.Mesh[1], face.Mesh[2], face.Mesh[3]];
        Observe(0, observations: samples);
        samples[3] = null;
        Observe(0, 98, observations: samples);
        Observe(-30, 98, observations: samples);
        Observe(30, 98, observations: samples);
        Assert.True(scan.Complete);
        Assert.Null(scan.Result!.Observations[3]);
        Assert.Empty(scan.Result.Indices);
    }

    [Fact]
    public void GreenAngleAndRollingBestStartTheScanWithAnUnobservedNose()
    {
        Calibrate();
        Array.Fill(face.Regions, DominoMask.Region.Front);
        face.Regions[3] = DominoMask.Region.Nose;
        Observe(9);
        Assert.False(scan.AngleOk);
        Vector3?[] points = [face.Mesh[0], face.Mesh[1], face.Mesh[2], null];
        Observe(7, 12, observations: points);
        Assert.True(scan.AngleOk);
        Assert.Equal(1, scan.ScanQuality);
        Assert.NotNull(scan.Countdown);
        Assert.Contains("scanning", scan.Prompt);
        for (int i = 0; i < 53; i++)
        {
            points[0] = i % 4 == 0 ? null : face.Mesh[0];
            Observe(7, observations: points);
        }
        Assert.True(scan.IsBlinking);
    }

    [Fact]
    public void SteadinessIncludesMeasurementsOutsideTheActivePatch()
    {
        Calibrate();
        Vector3?[] points = [face.Mesh[0], face.Mesh[1], face.Mesh[2], face.Mesh[3]];
        Observe(0, observations: points);
        points[0] += new Vector3(0, 0, 12);
        points[2] += new Vector3(0, 0, 12);
        points[3] += new Vector3(0, 0, 12);
        Observe(0, 9, observations: points);
        Assert.True(scan.AngleOk);
        Assert.InRange(scan.ScanQuality, 0.24f, 0.26f);
        Assert.Null(scan.Countdown);
        Observe(14, observations: points);
        Assert.False(scan.AngleOk);
        Assert.Equal(0, scan.ScanQuality);
        var document = new SVGDocument { Content = new FaceScanGuide(scan), Size = (300, 166), FontUris = Xui.Core.Fonts.Inter.URIs };
        Assert.Contains("stroke=\"#5266DE\"", document.ToSVG());
    }

    [Fact]
    public void FiveSecondFallbackUsesEarlierUsableIntervalAndExpiresOldScores()
    {
        Calibrate();
        Array.Fill(face.Regions, DominoMask.Region.Front);
        // One of the two measured vertices moves, producing half agreement.
        var points = new Vector3?[] { face.Mesh[0], face.Mesh[1], null, null };
        Observe(0, observations: points);
        points[1] = face.Mesh[1] + new Vector3(0, 0, 10);
        Observe(0, 9, observations: points);
        Assert.InRange(scan.ScanQuality, 0.45f, 0.77f);
        points[1] = null;
        Observe(0, 38, observations: points);
        Assert.Null(scan.Countdown);
        Observe(0, 6, observations: points);
        Assert.NotNull(scan.Countdown);
        Observe(0, 23, observations: points);
        Assert.Equal(0, scan.ScanQuality);
        scan.LostTracking();
        Assert.Null(scan.Countdown);
    }

    [Theory]
    [InlineData(219, "Move farther")]
    [InlineData(220, "Good")]
    [InlineData(250, "Good")]
    [InlineData(280, "Good")]
    [InlineData(281, "Move closer")]
    public void DistanceLineShowsInclusiveGoodRange(int distanceMm, string expected)
    {
        Observe(0, distanceMm: distanceMm);
        Assert.Equal(distanceMm / 10f, scan.DistanceCm);
        var document = new SVGDocument { Content = new FaceScanGuide(scan), Size = (300, 144), FontUris = Xui.Core.Fonts.Inter.URIs };
        Assert.Contains(expected, document.ToSVG());
        scan.LostTracking();
        Assert.Contains("Finding face", document.ToSVG());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, -30)]
    [InlineData(2, 30)]
    [InlineData(2, -30)]
    [InlineData(3, 30)]
    public void DrawGuideBelowPortraitWithLiveRingAndCompletedTicks(int shots, int yaw)
    {
        Calibrate();
        if (shots >= 1) Observe(0, 98);
        if (shots >= 2) Observe(-yaw, 98);
        if (shots >= 3) Observe(30, 98);
        Observe(yaw, 34);
        var view = new VerticalStack();
        view.Add(shots == 3
            ? new FaceSurfaceView { Surface = scan.Result, MinimumHeight = 250 }
            : new FaceSurfaceView
            {
                CameraImage = FaceSurfaceTest.SyntheticCameraImage(yaw / 3),
                Surface = scan.ActiveRegion.HasValue ? FaceSurfaceTest.SyntheticSurface() : null,
                LiveRegion = scan.ActiveRegion
            });
        view.Add(new FaceScanGuide(scan));
        var size = new Size(240, shots == 3 ? 414 : 486);
        using var stream = new MemoryStream();
        using (var ctx = new SvgDrawingContext(size, stream, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
        {
            view.Measure(size, ctx);
            view.Arrange(new Rect((0, 0), size), ctx);
            view.Render(ctx);
        }
        stream.Position = 0;
        var svg = XDocument.Load(stream);
        var paths = svg.Descendants().Where(e => e.Name.LocalName == "path").ToArray();
        Assert.Equal(shots, paths.Count(e => (string?)e.Attribute("fill") == "#17814D"));
        Assert.Equal(3 - shots, paths.Count(e => (string?)e.Attribute("fill") == "#727B8D"));
        Assert.Equal(shots, paths.Count(e => (string?)e.Attribute("stroke") == "#FFFFFF"));
        if (shots == 2)
        {
            var sideX = yaw < 0 ? 99 : 45;
            Assert.Contains(paths, e => (string?)e.Attribute("fill") == "#17814D" &&
                ((string?)e.Attribute("d"))!.StartsWith($"M {sideX + 8} 364 "));
        }
        var rings = paths.Where(e => (string?)e.Attribute("stroke") == "#17814D");
        if (shots == 3) Assert.Empty(rings);
        else
        {
            var ring = Assert.Single(rings);
            int x = yaw == 0 ? 72 : yaw < 0 ? 45 : 99;
            int y = yaw == 0 ? 337 : 364;
            Assert.StartsWith($"M {x + 13} {y} ", (string?)ring.Attribute("d"));
        }
        Assert.Equal(shots == 3 ? 3 : 1, svg.Descendants().Count(e => e.Name.LocalName == "use"));
        var labels = svg.Descendants().Where(e => e.Name.LocalName == "text").Select(e => e.Value).ToArray();
        if (shots == 3)
            Assert.DoesNotContain("Distance", labels);
        else
        {
            Assert.Contains("3", labels);
            Assert.Contains(labels, t => t.Contains("Scan quality") && t.Contains("100"));
            Assert.Contains("Distance", labels);
            Assert.Contains(labels, t => t.Contains("Good"));
            // Front includes the bridge/nose. Each side shows exactly its two measured vertices.
            var dots = svg.Descendants().Where(e => e.Name.LocalName == "rect" &&
                (string?)e.Attribute("fill") == "#208B80" && (string?)e.Attribute("width") == "2").ToArray();
            Assert.Equal(shots == 0 ? 3 : 2, dots.Length);
            if (yaw != 0)
                Assert.All(dots, dot => Assert.Equal(yaw < 0, (double)dot.Attribute("x")! > 140));
        }
        if (shots == 1 && yaw == -30)
        {
            var document = new SVGDocument { Content = view, Size = size, FontUris = Xui.Core.Fonts.Inter.URIs };
            using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "FaceScanLeftAt25cm.png"));
            document.WritePng(png);
        }
        svg.Save(Path.Combine(AppContext.BaseDirectory, $"FaceGuide{shots}{(shots == 2 && yaw < 0 ? "RightFirst" : "")}.svg"));
    }
}
