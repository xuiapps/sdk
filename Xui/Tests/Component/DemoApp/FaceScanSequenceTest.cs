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
    private void Observe(float yaw, int frames = 1, bool depth = true, float pitch = 0, Vector3?[]? observations = null, float distanceMm = 350)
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

    [Theory]
    [InlineData(-30)]
    [InlineData(30)]
    public void FrontThenEitherSideRequiresSeparateSteadyDepthShots(int firstSide)
    {
        Observe(30, 5);
        Observe(0, 5, depth: false);
        Observe(12); // Leave the target between the depthless hold and the next attempt.
        Observe(0, 3);
        scan.LostTracking();
        Observe(0, 2);
        Assert.Empty(scan.Photos);
        Observe(0, 5, pitch: 25);
        Assert.Empty(scan.Photos);
        Observe(0, 5);
        Assert.Single(scan.Photos);
        Observe(-firstSide, 3);
        Observe(firstSide, 2);
        Assert.Single(scan.Photos);
        Observe(firstSide, 4);
        Assert.Equal(2, scan.Photos.Count);
        Assert.True(scan.HasShot(firstSide));
        Assert.False(scan.HasShot(-firstSide));
        Observe(firstSide, 6);
        Assert.Equal(2, scan.Photos.Count);
        Observe(-firstSide, 5);
        Assert.True(scan.Complete);
        Assert.Equal(3, scan.Photos.Distinct().Count());
        Assert.Equal(new Vector3?[] { face.Mesh[0], face.Mesh[1], face.Mesh[2], null }, scan.Result!.Observations);
        Observe(30, 8);
        Assert.Equal(3, scan.Photos.Count);
    }

    [Theory]
    [InlineData(DominoMask.Region.Nose)]
    [InlineData(DominoMask.Region.Coverage)]
    public void OnlyTheMarkedPoseRegionTimesTheShutterAndItsOwnShotWins(DominoMask.Region additionalRegion)
    {
        face.Regions[3] = additionalRegion;
        Vector3?[] samples = [new(-30, 0, 4), null, null, new(0, -30, 40)];
        Observe(0, 6, observations: samples);
        Assert.Empty(scan.Photos);
        samples[1] = face.Mesh[1];
        for (int i = 0; i < 5; i++)
        {
            samples[3] = new(0, -30, i % 2 == 0 ? 40 : 45);
            Observe(0, observations: samples);
        }
        Assert.Single(scan.Photos);
        Assert.Equal(samples[3], scan.Result!.Observations[3]);
        samples[3] = null;
        Observe(30, 6, observations: samples);
        Assert.Single(scan.Photos);
        for (int i = 0; i < 8; i++)
        {
            samples[2] = new(30, 0, i % 2 == 0 ? 2 : 8);
            Observe(30, observations: samples);
        }
        Assert.Single(scan.Photos);
        Observe(30, 5, observations: samples);
        Assert.True(scan.HasShot(30));
        samples[0] = face.Mesh[0];
        Observe(-30, 5, observations: samples);
        Assert.True(scan.Complete);
        Assert.Equal(face.Mesh[0], scan.Result.Observations[0]);
        Assert.Equal(new Vector3(0, -30, 40), scan.Result.Observations[3]);
    }

    [Fact]
    public void SparseSamplesAndColorOnlyFramesCannotReleaseTheShutter()
    {
        var regions = face.Regions;
        Array.Fill(regions, DominoMask.Region.Front);
        Observe(0, 7); // Only one of four marked vertices measured.
        Assert.Empty(scan.Photos);
        Vector3?[] samples = [face.Mesh[0], face.Mesh[1], null, null];
        Observe(0, 3, observations: samples);
        Observe(0, 4, depth: false);
        Observe(0, 1, observations: samples);
        Assert.Empty(scan.Photos);
        Observe(0, 2, observations: samples);
        Observe(0, 1, depth: false);
        Assert.Empty(scan.Photos);
        Observe(0, 1, observations: samples);
        Assert.Single(scan.Photos);
        Assert.Null(scan.Result!.Observations[3]);
    }

    [Fact]
    public void NewAnchorAndRestartDiscardPriorShotsAndAHoldCannotSpanAFrameGap()
    {
        Observe(0, 3);
        time += 1;
        Observe(0, 2);
        Assert.Empty(scan.Photos);
        Observe(0, 4);
        var firstPhoto = Assert.Single(scan.Photos);
        anchor = Guid.NewGuid();
        Observe(-30, 5);
        Assert.Empty(scan.Photos);
        Assert.Null(scan.Result);
        Assert.Equal(new Size(1, 1), firstPhoto.Size);
        Observe(0, 5);
        Assert.Single(scan.Photos);
        scan.Reset();
        Assert.Empty(scan.Photos);
        Assert.Null(scan.YawDegrees);
    }

    [Theory]
    [InlineData(-30, DominoMask.Region.LeftTurn)]
    [InlineData(30, DominoMask.Region.RightTurn)]
    public void LiveRegionFollowsTheClosestUncapturedSide(int first, DominoMask.Region expected)
    {
        Observe(0);
        Assert.Equal(DominoMask.Region.Front, scan.ActiveRegion);
        Observe(0, 5);
        Assert.Null(scan.ActiveRegion);
        Observe(first / 3);
        Assert.Null(scan.ActiveRegion);
        Observe(first);
        Assert.Equal(expected, scan.ActiveRegion);
        Observe(first, 5);
        Assert.Null(scan.ActiveRegion);
        Observe(-first);
        Assert.NotNull(scan.ActiveRegion);
        Assert.NotEqual(expected, scan.ActiveRegion);
        scan.LostTracking();
        Assert.Null(scan.ActiveRegion);
        Assert.Null(scan.DistanceCm);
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
        if (shots >= 1) Observe(0, 5);
        if (shots >= 2) Observe(-yaw, 5);
        if (shots >= 3) Observe(30, 5);
        Observe(yaw, distanceMm: 250);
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
        var size = new Size(240, shots == 3 ? 414 : 464);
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
            var sideX = yaw < 0 ? 147 : 93;
            Assert.Contains(paths, e => (string?)e.Attribute("fill") == "#17814D" &&
                ((string?)e.Attribute("d"))!.StartsWith($"M {sideX + 8} 364 "));
        }
        var rings = paths.Where(e => (string?)e.Attribute("stroke") == "#5266DE");
        if (shots == 3) Assert.Empty(rings);
        else
        {
            var ring = Assert.Single(rings);
            int x = yaw == 0 ? 120 : yaw < 0 ? 93 : 147;
            int y = yaw == 0 ? 337 : 364;
            Assert.StartsWith($"M {x + 13} {y} ", (string?)ring.Attribute("d"));
        }
        Assert.Equal(shots == 3 ? 3 : 1, svg.Descendants().Count(e => e.Name.LocalName == "use"));
        var labels = svg.Descendants().Where(e => e.Name.LocalName == "text").Select(e => e.Value).ToArray();
        if (shots == 3)
            Assert.DoesNotContain("Distance", labels);
        else
        {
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
