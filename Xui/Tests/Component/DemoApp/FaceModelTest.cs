using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;
using Xui.ToolKit.UI.Design;

namespace Xui.Tests.DemoApp.Example;

public sealed class FaceModelTest
{
    private static readonly Vector3 Left = new(-32, 0, 0), Right = new(32, 0, 0);

    private static Vector3 Camera(FacePose pose)
    {
        float a = pose.Yaw * MathF.PI / 180, b = pose.Elevation * MathF.PI / 180;
        return pose.DistanceMm * new Vector3(MathF.Sin(a) * MathF.Cos(b), MathF.Sin(b), MathF.Cos(a) * MathF.Cos(b));
    }

    private static FaceFrame Frame(int i)
    {
        var head = Matrix4x4.CreateRotationY(.13f) * Matrix4x4.CreateTranslation(.01f, .02f, .03f);
        var camera = Matrix4x4.CreateTranslation(Camera(FacePose.Target(i / 5)) * .001f) * head;
        return new(1 + i * .04, 1 + i * .04 - .002, camera, head, Left, Right, 3, 2,
            [new(0, new(i, 2, 3), 0xFF112233), new(3, new(4, i, 6), 0), new(5, new(7, 8, i), 0xFF121314)]);
    }

    private static FaceModel Synthetic() => new(DateTimeOffset.UnixEpoch, Enumerable.Range(0, 15).Select(Frame).ToArray());

    [Fact]
    public void TapRequiresCorrectPoseAndEachBurstNeedsFiveDistinctFrames()
    {
        var sequence = new FaceSequence();
        for (int step = 0; step < 3; step++)
        {
            var target = FacePose.Target(step);
            var pose = FacePose.Measure(Camera(target), Left, Right, Matrix4x4.Identity);
            Assert.Equal(target.Yaw, pose.Yaw, 3);
            Assert.Equal(target.Elevation, pose.Elevation, 3);
            Assert.False(sequence.Start(pose with { Offset = Vector2.One }));
            Assert.False(sequence.Start(pose with { DistanceMm = 300 }));
            Assert.False(sequence.Start(pose with { Elevation = -pose.Elevation }));
            Assert.False(sequence.Start(FacePose.Target((step + 1) % 3)));
            Assert.True(sequence.Start(pose));
            sequence.Add(pose, Frame(5 * step));
            sequence.Add(pose, Frame(5 * step));
            Assert.Equal(1, sequence.Progress);
            sequence.Add(pose with { DistanceMm = 400 }, Frame(5 * step + 1));
            Assert.True(sequence.Armed);
            Assert.Equal(1, sequence.Progress);
            for (int i = 1; i < 5; i++)
            {
                Assert.False(sequence.Start(pose));
                sequence.Add(pose, Frame(5 * step + i));
            }
            Assert.False(sequence.Armed);
            Assert.Equal(step + 1, sequence.View);
        }
        Assert.True(sequence.Complete);
        Assert.Equal(15, sequence.Model.Frames.Select(f => f.DepthTimestamp).Distinct().Count());
        Assert.False(sequence.Start(FacePose.Target(0)));
    }

    [Fact]
    public void ReplayModelFramesInMemory()
    {
        // An explicitly configured private fixture never enters the snapshot pipeline.
        var path = Environment.GetEnvironmentVariable("XUI_PRIVATE_FACE_MODEL");
        var model = string.IsNullOrEmpty(path) ? Synthetic() : FaceModelFile.Load(path);
        var viewer = new FaceFrameView(new SoftwareImagePipeline().CreateImage(), model.Frames[0]);
        var doc = new SVGDocument { Content = viewer, Size = (320, 320), FontUris = Xui.Core.Fonts.Inter.URIs };
        foreach (var frame in model.Frames)
        {
            viewer.Show(frame);
            var svg = doc.ToSVG();
            // Avoid assertions that include model data in a failure report.
            Assert.True(svg.Contains("<image ", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void PhoneDirectionsAndReviewLabelsUsePreviewSidesWithOriginalFrameOrder()
    {
        var front = new FacePose(0, 10, 200, default);
        var right = new FacePose(-30, -12.5f, 200, default);
        var left = new FacePose(30, -12.5f, 200, default);
        Assert.Equal("Front", FacePose.ViewName(0));
        Assert.Equal("Right", FacePose.ViewName(1));
        Assert.Equal("Left", FacePose.ViewName(2));
        Assert.True(right.Matches(1));
        Assert.True(left.Matches(2));
        Assert.Equal("Move the phone right", front.Guidance(1));
        Assert.Equal("Move the phone left", front.Guidance(2));
        Assert.Equal("Move the phone left", right.Guidance(0));
        Assert.Equal("Move the phone right", left.Guidance(0));
        Assert.Equal("Move the phone left", (right with { Yaw = -40 }).Guidance(1));
        Assert.Equal("Move the phone right", (left with { Yaw = 40 }).Guidance(2));
    }

    [Fact]
    public void SidePositionsUseTenToFifteenDegreesBelowToStart()
    {
        foreach (int side in new[] { 1, 2 })
        {
            var pose = FacePose.Target(side);
            Assert.True((pose with { Elevation = -10 }).Matches(side));
            Assert.True((pose with { Elevation = -15 }).Matches(side));
            Assert.False((pose with { Elevation = -8 }).Matches(side));
            Assert.False((pose with { Elevation = -17 }).Matches(side));
        }
    }

    [Fact]
    public void IntermittentDepthAndHandMotionEventuallyCompleteAllThreeBursts()
    {
        var sequence = new FaceSequence();
        var timing = new DepthFrameTiming();
        for (int view = 0; view < 3; view++)
        {
            var pose = FacePose.Target(view);
            var drift = pose with { Yaw = pose.Yaw + 8, Elevation = pose.Elevation + 5,
                DistanceMm = 234, Offset = new(.18f, -.16f) };
            Assert.False(sequence.Start(drift));
            Assert.True(sequence.Start(pose));
            for (int i = 0; i < 5; i++)
            {
                int index = view * 5 + i;
                double time = 1 + index * 4.5;
                var frame = Frame(index) with { Timestamp = time, DepthTimestamp = time };
                Assert.False(timing.TakeDepth(time - .4, 0, true));
                sequence.Add(pose, frame with { Samples = [] });
                sequence.Add(pose, frame with { DepthTimestamp = double.NaN });
                sequence.Add(FacePose.Target((view + 1) % 3), frame);
                Assert.True(sequence.Armed);
                Assert.Equal(i, sequence.Progress);
                Assert.True(timing.TakeDepth(time, time, true));
                sequence.Add(drift, frame);
                Assert.False(timing.TakeDepth(time + .1, time, true));
            }
            Assert.Equal(view + 1, sequence.View);
            Assert.False(sequence.Armed);
        }
        Assert.Equal(Enumerable.Range(0, 15).Select(i => 1 + i * 4.5), sequence.Model.Frames.Select(f => f.DepthTimestamp));
    }

    [Fact]
    public void PreviewFindsIsolatedReturnsIncludingTheLastPartialTile()
    {
        float[] depth = new float[13 * 8];
        depth[1 * 13 + 2] = .25f;
        depth[7 * 13 + 9] = 2.4f;
        for (int i = 0; i < 8; i++) depth[i * 13 + 10] = .5f; // stride padding
        var samples = FaceFrame.ReadDepth(depth, 10, 8, 13, new(10, 8), new(10, 10), new(5, 4), default,
            [], Matrix4x4.CreateTranslation(0, 0, .2f), preview: true);
        Assert.Equal(new[] { 12, 79 }, samples.Select(s => s.Pixel));
        Assert.True(samples[1].Position.Length() > 2000);
    }

    [Theory]
    [InlineData(1, -1, "Right")]
    [InlineData(2, 1, "Left")]
    public void SideEarBeyondTheOldMaskIsVisibleLiveAndAfterReload(int view, int sign, string side)
    {
        const int size = 241, mid = 120, focal = 160;
        var camera = Camera(FacePose.Target(view)) * .001f;
        var cameraToHead = Matrix4x4.CreateWorld(camera, -Vector3.Normalize(camera), Vector3.UnitY);
        var depth = new float[size * size];
        bool Ear(float x, float y) => MathF.Pow((x - 84) / 12, 2) + MathF.Pow((y - 9) / 22, 2) <= 1;
        for (int y = -mid; y <= mid; y++)
        for (int x = -mid; x <= mid; x++)
        {
            int i = (mid + y) * size + mid + x * sign;
            float face = 1 - MathF.Pow((x - 10) / 66f, 2) - MathF.Pow((y - 6) / 90f, 2);
            bool eye = MathF.Pow((Math.Abs(x + 6) - 25) / 10f, 2) + MathF.Pow(y / 5f, 2) < 1;
            if (face > 0 && !eye) depth[i] = .235f - .052f * MathF.Sqrt(face);
            if (Ear(x, y)) depth[i] = .25f;
        }
        int earPixel = (mid + 9) * size + mid + sign * 84;
        FaceSample[] Read(bool preview) => FaceFrame.ReadDepth(depth, size, size, size, new(size, size),
            new(focal, focal), new(mid, mid), default, [], cameraToHead, preview);
        var sparse = Read(true);
        var ear = Assert.Single(sparse, sample => sample.Pixel == earPixel);
        Assert.True(ear.Position.Length() > 110);
        Assert.True(Math.Abs(Vector3.Dot(ear.Position, Vector3.TransformNormal(Vector3.UnitX, cameraToHead))) > 117.5f);
        var full = Read(false);
        Assert.Equal(depth.Count(z => z > 0), full.Length);
        Assert.Contains(ear, full);
        for (int i = 0; i < full.Length; i++)
        {
            int x = (full[i].Pixel % size - mid) * sign, y = full[i].Pixel / size - mid;
            full[i] = full[i] with { Color = Ear(x, y) ? 0xFFFFB342u : 0xFF59C5D8u };
        }

        var model = Synthetic();
        int index = view * FaceModel.PerView;
        var frame = model.Frames[index] = model.Frames[index] with
        {
            CameraToWorld = cameraToHead, HeadToWorld = Matrix4x4.Identity, Width = size, Height = size, Samples = full
        };
        var sequence = new FaceSequence();
        for (int previous = 0; previous < view; previous++)
        {
            var pose = FacePose.Target(previous);
            Assert.True(sequence.Start(pose));
            for (int i = 0; i < 5; i++) sequence.Add(pose, Frame(previous * 5 + i));
        }
        var guide = new FaceGuide(new SoftwareImagePipeline().CreateImage(), sequence, _ => { });
        var doc = new SVGDocument { Content = guide, Size = (390, 680), FontUris = Xui.Core.Fonts.Inter.URIs };
        doc.ToSVG();
        int width = (int)guide.PreviewBounds.Width;
        Matrix4x4.Invert(cameraToHead, out var headToCamera);
        var projection = Matrix4x4.CreateScale(.001f) * headToCamera *
            Matrix4x4.CreatePerspectiveFieldOfView(2 * MathF.Atan(mid / (float)focal), 1, .01f, 10);
        guide.Show(frame with { Samples = sparse }, projection, Enumerable.Repeat(0xFF18364Bu, width * width).ToArray());
        string live = "FaceModelEarLive" + side;
        Assert.Contains("Ready", Render(doc, live));
        static int CountPixels(string name, int cx, int cy, int radius, byte red, byte green, byte blue)
        {
            using var png = File.OpenRead(Path.Combine(AppContext.BaseDirectory, name + ".png"));
            var rgba = PngDecoder.LoadRGBA(png, out var width, out var height);
            int count = 0;
            for (int y = Math.Max(0, cy - radius); y < Math.Min(height, cy + radius + 1); y++)
            for (int x = Math.Max(0, cx - radius); x < Math.Min(width, cx + radius + 1); x++)
            {
                int i = 4 * (y * width + x);
                if (rgba[i] == red && rgba[i + 1] == green && rgba[i + 2] == blue) count++;
            }
            return count;
        }
        int liveX = (int)guide.PreviewBounds.Center.X + sign * 84 * width / (2 * mid);
        int liveY = (int)guide.PreviewBounds.Center.Y + 9 * width / (2 * mid);
        Assert.True(CountPixels(live, liveX, liveY, 8, 255, 255, 255) > 4);
        var directory = Directory.CreateTempSubdirectory("xui-synthetic-");
        try
        {
            var saved = FaceModelFile.Load(FaceModelFile.Save(directory.FullName, model)).Frames[index];
            Assert.Equal(full, saved.Samples);
            var viewer = new FaceFrameView(new SoftwareImagePipeline().CreateImage(), saved);
            string review = "FaceModelEarReview" + side;
            Render(new SVGDocument { Content = viewer, Size = (320, 320) }, review);
            Assert.True(CountPixels(review, 160 + sign * 110, 160, 50, 255, 179, 66) > 500);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void FullResolutionKeepsEyeAndBackgroundSamplesWithoutPaddingOrInvalidDepth()
    {
        var points = FaceFrame.ReadDepth([.25f, float.NaN, 1, 9, 0, float.PositiveInfinity, .2f, 9],
            3, 2, 4, new(3, 2), new(250, 250), default, default, [], Matrix4x4.CreateTranslation(0, 0, .25f));
        Assert.Equal(new[] { 0, 2, 5 }, points.Select(p => p.Pixel));
        Assert.Equal(Vector3.Zero, points[0].Position);
        Assert.Equal(-750, points[1].Position.Z, 3);
    }

    [Fact]
    public void FilesPreserveEveryFrameAndRejectFutureVersionsAndTruncation()
    {
        var directory = Directory.CreateTempSubdirectory("xui-synthetic-");
        try
        {
            var model = Synthetic();
            var path = FaceModelFile.Save(directory.FullName, model);
            Assert.NotEqual(path, FaceModelFile.Save(directory.FullName, model));
            var copy = FaceModelFile.Load(path);
            Assert.Equal(model.Created, copy.Created);
            for (int i = 0; i < 15; i++)
            {
                var a = model.Frames[i]; var b = copy.Frames[i];
                Assert.Equal(a.Samples, b.Samples);
                Assert.Equal(a, b with { Samples = a.Samples });
                Assert.InRange(Vector3.Distance(b.CameraMm, Camera(FacePose.Target(i / 5))), 0, .001f);
            }
            byte[] data = File.ReadAllBytes(path);
            File.WriteAllBytes(path, data[..^1]);
            Assert.Throws<InvalidDataException>(() => FaceModelFile.Load(path));
            data[8] = 2;
            File.WriteAllBytes(path, data);
            Assert.Throws<InvalidDataException>(() => FaceModelFile.Load(path));
            model.Frames[1].Samples[0] = new(20, default, 0);
            Assert.Throws<InvalidDataException>(() => FaceModelFile.Save(directory.FullName, model));
            Assert.Empty(directory.GetFiles("*.tmp"));
        }
        finally { directory.Delete(true); }
    }

    private static string Render(SVGDocument doc, string name)
    {
        var svg = doc.ToSVG();
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, name + ".svg"), svg);
        using var output = File.Create(Path.Combine(AppContext.BaseDirectory, name + ".png"));
        doc.WritePng(output);
        return svg;
    }

    [Fact]
    public Task LibrarySavesOnlyOnRequestAndConfirmsDeletion() => LibraryInteraction(false);

    [Fact]
    public Task HeadsetPreviewAndExportRequireAnExplicitTap() => LibraryInteraction(true);

    private static async Task LibraryInteraction(bool headset)
    {
        var directory = Directory.CreateTempSubdirectory("xui-synthetic-");
        try
        {
            var posts = System.Threading.Channels.Channel.CreateUnbounded<Action>();
            string? exported = null;
            var library = new FaceLibrary(directory.FullName, () => { }, path => exported = path,
                action => posts.Writer.TryWrite(action));
            using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform())
                .AddSingleton<Xui.Core.DI.IDeviceInfo>(new TestDeviceInfo()).BuildServiceProvider();
            using var window = new Window(services) { DisplayArea = new(0, 0, 390, 680),
                Content = new Border { BackgroundColor = Colors.White, Content = new DesignSystemView(library) } };
            var doc = new SVGDocument { Content = window.RootView, Size = (390, 680), FontUris = Xui.Core.Fonts.Inter.URIs };
            void Tap(string id)
            {
                doc.ToSVG();
                View? Find(View parent)
                {
                    if (parent.Id == "FaceModels." + id) return parent;
                    for (int i = 0; i < parent.Count; i++)
                        if (Find(parent[i]) is { } child) return child;
                    return null;
                }
                var button = Find(library);
                Assert.True(button is not null, $"Missing {id}");
                var position = button.LocalToGlobal(button.Frame.Center);
                foreach (var phase in new[] { TouchPhase.Start, TouchPhase.End })
                {
                    var touch = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = position }]);
                    window.OnTouch(ref touch);
                }
            }
            async Task FinishIO()
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var apply = await posts.Reader.ReadAsync(timeout.Token);
                apply();
            }
            if (headset)
            {
                library.Review(HeadFit.Phantom.Create());
                Tap("Designheadset");
                await FinishIO();
                Assert.Contains("Export headset STL", Render(doc, "HeadsetDesigner"));
                Tap("Housingonly");
                Assert.Contains("Eye section", doc.ToSVG());
                Tap("Housingonly"); // same button, now cycles to the section
                Assert.Contains("Screen to flat lens back", Render(doc, "HeadsetSection"));
                Tap("Relief+0mm");
                await FinishIO();
                Assert.Contains("Relief +2 mm", doc.ToSVG());
                Assert.Null(exported);
                Assert.Empty(directory.GetFiles());
                Tap("ExportheadsetSTL");
                Assert.NotNull(exported);
                try
                {
                    Assert.Equal(".stl", Path.GetExtension(exported));
                    var bytes = File.ReadAllBytes(exported);
                    Assert.Equal(84L + 50L * BitConverter.ToUInt32(bytes,80), bytes.LongLength);
                }
                finally { File.Delete(exported); }
                Tap("Backtomodel");
                Assert.Contains("Save model", doc.ToSVG());
                return;
            }
            library.Home();
            Assert.Contains("Capture model", Render(doc, "FaceModelHome"));
            Tap("Loadmodel");
            Assert.Contains("No models saved", doc.ToSVG());
            library.Review(Synthetic());
            Assert.Contains("Save model", doc.ToSVG());
            Assert.Empty(directory.GetFiles());
            Tap("Next");
            Assert.Contains("frame 2 of 5", doc.ToSVG());
            Tap("Savemodel");
            await FinishIO();
            var file = Assert.Single(directory.GetFiles());
            Assert.Null(exported);
            Tap("ExporttoFiles");
            Assert.Equal(file.FullName, exported);
            Tap("Backtomodels");
            Tap("Load");
            await FinishIO();
            Assert.Contains("frame 1 of 5", doc.ToSVG());
            Tap("Previous");
            Assert.Contains("Left · frame 5 of 5", doc.ToSVG());
            for (int i = 0; i < 5; i++) Tap("Previous");
            Assert.Contains("Right · frame 5 of 5", doc.ToSVG());
            Tap("Backtomodels");
            Tap("Delete");
            Assert.Contains("Delete this model?", doc.ToSVG());
            Tap("Cancel");
            Assert.True(File.Exists(file.FullName));
            Tap("Delete");
            Tap("Deletemodel");
            Assert.False(File.Exists(file.FullName));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void GuideDisplaysWhiteDepthAndOnlyAcceptsATapOnGreen()
    {
        var sequence = new FaceSequence();
        var guide = new FaceGuide(new SoftwareImagePipeline().CreateImage(), sequence, p => sequence.Start(p));
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 680), Content = guide };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 680), FontUris = Xui.Core.Fonts.Inter.URIs };
        doc.ToSVG();
        var bounds = guide.PreviewBounds;
        Assert.Equal(bounds.Width, bounds.Height);
        Assert.Equal(668, (double)bounds.Bottom, 2);
        var target = FacePose.Target(0);
        var ideal = FaceGuide.GuideBounds(bounds, null, 0);
        Assert.Equal(200, target.DistanceMm);
        Assert.Equal(.265, (double)(ideal.Width / bounds.Width), 5);
        Assert.Equal(.335, (double)(ideal.Height / bounds.Height), 5);
        foreach (int sign in new[] { -1, 1 })
        {
            double previous = 0;
            foreach (int angle in new[] { 10, 20, 30, 40 })
            {
                var actual = FaceGuide.GuideBounds(bounds, target with { Elevation = target.Elevation + sign * angle }, 0);
                double travel = (double)(actual.Center.Y - ideal.Center.Y) * sign;
                Assert.True(travel > previous);
                Assert.True(actual.Top > bounds.Top && actual.Bottom < bounds.Bottom - 38);
                previous = travel;
            }
            Assert.True(previous > (double)bounds.Height * .18);
        }
        Assert.True(FaceGuide.GuideBounds(bounds, target with { DistanceMm = 190 }, 0).Width > ideal.Width);
        Assert.True(FaceGuide.GuideBounds(bounds, target with { DistanceMm = 310 }, 0).Width < ideal.Width);
        void Show(FacePose pose, float rollDegrees = 0)
        {
            int side = (int)bounds.Width;
            var background = Enumerable.Repeat(0xFF18364Bu, side * side).ToArray();
            var points = new List<Vector3>();
            for (int y = -92; y <= 92; y += 4)
            for (int x = -76; x <= 76; x += 4)
            {
                if (x * x / 5184f + y * y / 8464f > 1 || Math.Abs(y) < 6 && Math.Abs(Math.Abs(x) - 30) < 13) continue;
                points.Add(new(x, y, 0));
            }
            var cloud = new FaceFrame(1, 1, Matrix4x4.CreateTranslation(Camera(pose) * .001f),
                Matrix4x4.Identity, Left, Right, side, side, points.Select((p, i) => new FaceSample(i, p, 0)).ToArray());
            var projection = Matrix4x4.CreateScale(1 / (.55f * pose.DistanceMm)) *
                Matrix4x4.CreateRotationZ(rollDegrees * MathF.PI / 180);
            guide.Show(cloud, projection, background);
        }
        void Tap(View view)
        {
            foreach (var phase in new[] { TouchPhase.Start, TouchPhase.End })
            {
                var touch = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = view.LocalToGlobal(view.Frame.Center) }]);
                window.OnTouch(ref touch);
            }
        }
        Show(target with { DistanceMm = 335 });
        var far = Render(doc, "FaceModelFar");
        Assert.Contains("Move the phone closer", far);
        Assert.Contains("#58DEFF", far);
        Tap(guide);
        Assert.False(sequence.Armed);
        Show(target);
        var ready = Render(doc, "FaceModelReady");
        Assert.Contains("#35F390", ready);
        Assert.Contains("20 cm", ready);
        Assert.Contains("Ready", ready);
        Tap(guide);
        Assert.True(sequence.Armed);
        for (int i = 0; i < 3; i++) sequence.Add(target, Frame(i));
        guide.Show(null, default, new uint[(int)(bounds.Width * bounds.Height)]);
        var waiting = doc.ToSVG();
        Assert.Contains("Waiting for depth", waiting);
        Assert.Contains("3 of 5", waiting);
        Show(target with { DistanceMm = 290 });
        var correcting = doc.ToSVG();
        Assert.Contains("Move the phone closer", correcting);
        Assert.Contains("3 of 5", correcting);
        for (int i = 3; i < 5; i++) sequence.Add(target, Frame(i));
        for (int step = 1; step <= 2; step++)
        {
            bool left = step == 2;
            Show(target);
            var prompt = Render(doc, left ? "FaceModelLeft" : "FaceModelRight");
            Assert.Contains(left ? "Move the phone 30° left" : "Move the phone 30° right", prompt);
            Assert.Contains(left ? "Move the phone left" : "Move the phone right", prompt);
            var side = FacePose.Target(step);
            var roll = left ? GuideRoll.TopToLeft : GuideRoll.TopToRight;
            int sign = left ? 1 : -1;
            Show(side, sign * 90);
            Assert.Equal(roll, guide.Roll);
            Show(side, sign * 44);
            Assert.Equal(roll, guide.Roll);
            Show(side, 0);
            Assert.Equal(GuideRoll.Upright, guide.Roll);
            Show(side with { Elevation = side.Elevation + 12 }, sign * 90);
            var svg = Render(doc, left ? "FaceModelCameraLeft" : "FaceModelCameraRight");
            Assert.Contains(left ? "Turn 90° left · camera on the left" : "Turn 90° right · camera on the right", svg);
            Assert.Contains(left ? "30° L" : "30° R", svg);
            Assert.Contains("Lower the phone", svg);
            var goal = FaceGuide.GuideBounds(bounds, null, step, roll: guide.Roll);
            Assert.Equal(ideal.Height, goal.Width);
            Assert.Equal(ideal.Width, goal.Height);
            var elevated = FaceGuide.GuideBounds(bounds, guide.Pose, step, roll: guide.Roll);
            Assert.True((elevated.Center.X - goal.Center.X) * sign > 0);
            Assert.Equal((double)goal.Center.Y, (double)elevated.Center.Y, 3);
            var turned = FaceGuide.GuideBounds(bounds, side with { Yaw = side.Yaw + 15 }, step, roll: guide.Roll);
            Assert.True((turned.Center.Y - goal.Center.Y) * sign > 0);
            Assert.Equal((double)goal.Center.X, (double)turned.Center.X, 3);
            var offCenter = FaceGuide.GuideBounds(bounds, side with { Offset = new(.18f, 0) }, step, roll: guide.Roll);
            Assert.True(offCenter.Center.X > goal.Center.X);
            Assert.Equal(goal.Center.Y, offCenter.Center.Y);
            Show(side, sign * 90);
            Assert.Contains("Ready", doc.ToSVG());
            Tap(guide);
            Assert.True(sequence.Armed);
            for (int i = 0; i < 5; i++) sequence.Add(side, Frame(step * 5 + i));
        }
        Assert.True(sequence.Complete);
    }
}
