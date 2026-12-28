using LensPlane = Xui.Apps.DemoApp.Pages.FaceScan.LensPlane;
using System.Numerics;
using Xunit.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Pages.FaceMask3;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;

namespace Xui.Tests.DemoApp.Example;

public sealed class FaceMaskTest(ITestOutputHelper log)
{
    private static string Render(SVGDocument doc, string name)
    {
        string svg = doc.ToSVG();
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, name + ".svg"), svg);
        using var output = File.Create(Path.Combine(AppContext.BaseDirectory, name + ".png"));
        doc.WritePng(output);
        return svg;
    }

    [Fact]
    public void TapThroughUprightBursts()
    {
        var sequence = MaskGuide.NewSequence();
        var guide = new MaskGuide(new SoftwareImagePipeline().CreateImage(), sequence, p => sequence.Start(p));
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 680), Content = guide };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 680), FontUris = Xui.Core.Fonts.Inter.URIs };
        doc.ToSVG();
        var rect = guide.PreviewBounds;
        Assert.Equal(rect.Width, rect.Height);
        Assert.Equal(12, (double)rect.Top);
        int size = (int)rect.Width;
        var pixels = Enumerable.Repeat(0xFF344C61u, size * size).ToArray();
        var dots = new List<FaceSample>();
        for (int y = -80; y <= 80; y += 4)
        for (int x = -68; x <= 68; x += 4)
            if (x * x / 4624f + y * y / 6400f < 1)
                dots.Add(new(dots.Count, new(x, y, 0), 0));

        void Tap()
        {
            foreach (var phase in new[] { TouchPhase.Start, TouchPhase.End })
            {
                var touch = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = guide.LocalToGlobal(rect.Center) }]);
                window.OnTouch(ref touch);
            }
        }

        int time = 0;
        FaceFrame Show(float yaw, float pitch, float distance)
        {
            float a = yaw * MathF.PI / 180, b = -pitch * MathF.PI / 180;
            var camera = distance / 1000 * new Vector3(-MathF.Sin(a) * MathF.Cos(b), MathF.Sin(b), MathF.Cos(a) * MathF.Cos(b));
            var frame = new FaceFrame(++time, time, Matrix4x4.CreateTranslation(camera), Matrix4x4.Identity,
                new(32, 0, 0), new(-32, 0, 0), size, size, dots.ToArray());
            guide.Show(frame, Matrix4x4.CreateScale(2 / distance), pixels);
            return frame;
        }

        foreach (int d in new[] { 180, 250 }) Assert.True(sequence.Matches(new(0, -10, d, default)));
        Assert.False(sequence.Matches(new(0, 5, 205, default)));
        Show(0, 10, 179);
        var near = Render(doc, "MaskNear");
        Assert.Contains("move away from camera", near);
        // The two shafts run from the center outward for "away".
        Assert.Contains("M 147.05 195 L 121.05 195", near);
        Assert.Contains("M 242.95 195 L 268.95 195", near);
        Tap();
        Assert.False(sequence.Armed);
        Show(0, 10, 251);
        var far = Render(doc, "MaskFar");
        Assert.Contains("move closer to camera", far);
        Assert.Contains("M 121.05 195 L 147.05 195", far);
        Assert.Contains("M 268.95 195 L 242.95 195", far);
        Tap();
        Assert.False(sequence.Armed);
        // A red patch and its white depth return on the source's left must
        // both stay on the left, outside the central aiming ellipse.
        for (int y = size / 2 - 14; y <= size / 2 + 14; y++)
            pixels.AsSpan(y * size + 38, 29).Fill(0xFFFF6040u);
        dots.Add(new(dots.Count, new(-73, 0, 0), 0));
        foreach (var (yaw, pitch, name) in new[] { (0, 10, "Up"), (0, 10, "Closed"), (0, -15, "Down"), (-32, 10, "Left"), (32, 10, "Right") })
        {
            Show(yaw == 0 ? 32 : -yaw, pitch, 205);
            Tap();
            Assert.False(sequence.Armed);
            var shot = Show(yaw, pitch, 205);
            string svg = Render(doc, "Mask" + name);
            Assert.Contains(pitch < 0 ? "15° down" : "10° up", svg);
            Assert.Contains("#35F390", svg);
            Assert.Contains("Ready", svg);
            Tap();
            Assert.True(sequence.Armed);
            if (name == "Up")
            {
                Assert.False(sequence.EyesReady(1, .9f, .9f));
                Assert.True(sequence.EyesReady(2, .1f, .1f));
            }
            if (name == "Closed")
            {
                Assert.Contains("tap, then close your eyes", svg);
                Assert.Contains("until the buzz", Render(doc, "MaskLidsArmed"));
                Assert.True(sequence.CapturingLids);
                Assert.False(sequence.EyesReady(3, .9f, .1f));
                Assert.False(sequence.EyesReady(4, .9f, .9f));
                Assert.False(sequence.EyesReady(4.1, .1f, .1f));
                Assert.False(sequence.EyesReady(5, .9f, .9f));
                Assert.True(sequence.EyesReady(5.25, .9f, .9f));
            }
            var pose = guide.Pose!.Value;
            sequence.Add(pose, shot);
            sequence.Add(pose, shot);
            sequence.Add(pose, shot with { Samples = [], DepthTimestamp = ++time });
            sequence.Add(pose with { DistanceMm = 300 }, shot with { DepthTimestamp = ++time });
            Assert.Equal(1, sequence.Progress);
            for (int j = 1; j < 5; j++) sequence.Add(pose, shot with { DepthTimestamp = ++time });
            Assert.False(sequence.Armed);
        }
        Assert.Equal(25, sequence.Model.Frames.Length);
        var rgba = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "MaskUp.png"), out int width, out _);
        int Pixel(int x) => 4 * (195 * width + x);
        Assert.Equal(new byte[] { 255, 255, 255 }, rgba[Pixel(64)..(Pixel(64) + 3)]);
        Assert.Equal(new byte[] { 255, 96, 64 }, rgba[Pixel(59)..(Pixel(59) + 3)]);
        Assert.Equal(new byte[] { 52, 76, 97 }, rgba[Pixel(325)..(Pixel(325) + 3)]);
        Assert.Equal(-73f, sequence.Model.Frames[0].Samples[^1].Position.X);
    }

    [Fact]
    public void ScreenGuideFollowsTiltedLensesAndReservesOneCameraEnd()
    {
        var rotation = Quaternion.CreateFromYawPitchRoll(.17f, .22f, 0);
        var lens = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(1, 2, 20),
            Vector3.Transform(Vector3.UnitX, rotation), Vector3.Transform(Vector3.UnitY, rotation),
            Vector3.Transform(Vector3.UnitZ, rotation));
        foreach (var phone in new[] { ScreenGuide.ProMax, ScreenGuide.Pro })
        {
            var guide = new ScreenGuide(lens, phone);
            Assert.Equal(2, guide.Openings.Length);
            foreach (var point in guide.Outside.Concat(guide.Openings.SelectMany(p => p)))
                Assert.Equal(50, Vector3.Dot(point - lens.Origin, lens.Normal), 3);
            var rim = guide.Outside.Select(lens.Project).ToArray();
            Assert.Equal(phone == ScreenGuide.ProMax ? 148.1f : 134.5f, rim.Max(p => p.X) - rim.Min(p => p.X), 1);
            Assert.Equal(phone == ScreenGuide.ProMax ? 72.9f : 66.6f, rim.Max(p => p.Y) - rim.Min(p => p.Y), 1);
            Assert.Equal(0, rim.Where(p => Math.Abs(p.X) < .001f).Min(p => p.Y) - rim.Min(p => p.Y), 3);
            var left = guide.Openings[0].Select(lens.Project).ToArray();
            var right = guide.Openings[1].Select(lens.Project).ToArray();
            Assert.Equal(2, right.Min(p => p.X) - left.Max(p => p.X), 3);
            Assert.Equal(3, rim.Max(p => p.X) - right.Max(p => p.X), 3);
            Assert.Equal(3, rim.Max(p => p.Y) - right.Max(p => p.Y), 3);
            Assert.Equal(3, right.Min(p => p.Y) - rim.Min(p => p.Y), 3);
            for (int i = 0; i <= guide.WebStart / 2; i++)
            {
                var lower = right[guide.WebStart - i];
                Assert.InRange(Vector2.Distance(right[i], new(lower.X, -lower.Y)), 0, .001f);
            }
            // Both fillets must meet the straight divider vertically.
            // A square top corner or a notch at the nose fails this test.
            foreach (int i in new[] { 0, guide.WebStart })
            {
                var incoming = Vector2.Normalize(right[i] - right[(i + right.Length - 1) % right.Length]);
                var outgoing = Vector2.Normalize(right[i + 1] - right[i]);
                Assert.True(Vector2.Dot(incoming, outgoing) > .998f);
                Assert.Equal(1, right[i].X, 3);
            }
            Assert.Equal(phone.Height / 2 - 3 - 29, right[0].Y, 3);
            Assert.Equal(-phone.Height / 2 + 3 + 29, right[guide.WebStart].Y, 3);
            foreach (var point in right)
                Assert.True(rim.Min(outer => Vector2.Distance(outer, point)) >= 2.99f);
            for (int i = 0; i < right.Length; i++)
                Assert.InRange(Vector2.Distance(right[i], new(-left[i].X, left[i].Y)), 0, .001f);
        }
    }

    private static void AssertWhiteQuads(string name, int top, int bottom)
    {
        var pixels = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, name + ".png"), out int width, out _);
        int white = 0, warm = 0;
        for (int y = top; y < bottom; y++)
        for (int x = width / 2 - 95; x < width / 2 + 95; x++)
        {
            int p = 4 * (y * width + x);
            if (pixels[p] > 220 && pixels[p + 1] > 200 && pixels[p + 2] > 190) white++;
            if (pixels[p] - pixels[p + 2] > 50) warm++;
        }
        Assert.InRange(white, 200, 5000);
        Assert.True(warm > 5000);
    }

    private static void AssertGraphite(string name)
    {
        var pixels = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, name + ".png"), out _, out _);
        int graphite = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int red = pixels[i];
            if (red is >= 40 and <= 100 && pixels[i + 1] - red is >= 1 and <= 6 &&
                pixels[i + 2] - red is >= 4 and <= 14) graphite++;
        }
        Assert.True(graphite > 5000, $"{name} contained only {graphite} graphite pixels.");
    }

    [Fact]
    public void MaskToneHandlesHueWrapAndMissingSamples()
    {
        static Vector3 Rgb(int hue)
        {
            var c = new Xui.ToolKit.UI.Design.Oklch(.65f, .12f, hue).ToColor();
            return 255 * new Vector3((float)c.Red, (float)c.Green, (float)c.Blue);
        }
        Assert.InRange(Vector3.Distance(MaskTone.Average([Rgb(359), Rgb(1)]), Rgb(0)), 0, 1);
        var skin = new Vector3(118, 79, 63);
        Assert.InRange(Vector3.Distance(MaskTone.Average([skin, skin, skin, new(245)]), skin), 0, 5);
        var fallback = MaskTone.Average([]);
        Assert.Equal(fallback.X, fallback.Y);
        Assert.Equal(fallback.Y, fallback.Z);
    }

    [Fact]
    public void LensIgnoresSightlineObstructionsThatStayBehindItsPlane()
    {
        Assert.Equal(31.95f, MaskLenses.Envelope(33.05f, 1, 0), 3);
        Assert.Equal(33.05f, MaskLenses.Envelope(33.05f, -1, 0), 3);
        Assert.Equal(30, MaskLenses.Envelope(33.05f, 0, 1), 3);
        var mesh = new HeadSurface();
        mesh.Nodes[0] = new(new(-5, 14, -3), default, 1, 1, 0, 0);
        mesh.Nodes[1] = new(new(5, 14, -3), default, 1, 1, 0, 0);
        mesh.Nodes[2] = new(new(0, 21, -3), default, 1, 1, 0, 0);
        mesh.Faces.Add(new(0, 1, 2));
        var limits = MaskLenses.MeasureLimits(new SurfaceProfile(mesh), default, Vector3.UnitX,
            Vector3.UnitY, 33, null, default);
        Assert.All(limits.Hits, hit => Assert.Null(hit));
        Assert.Equal(30, limits.Hard[0], 4);
    }

    [Fact]
    public void LensSplineClearsAnObstacleBetweenKnots()
    {
        // A narrow triangle at 3.75 degrees falls between two clear diagnostic
        // spokes. It crosses the plane inside the lens, far from its perimeter.
        var face = new HeadSurface();
        static Vector3 Direction(float angle) => new(MathF.Sin(angle), MathF.Cos(angle), 0);
        var point = 21 * Direction(MathF.PI / MaskLenses.Rays);
        face.Nodes[0] = new(point - Vector3.UnitZ, default, 1, 1, 0, 0);
        face.Nodes[1] = new(point + Vector3.UnitZ, default, 1, 1, 0, 0);
        face.Nodes[2] = new(point + .1f * Vector3.UnitX, default, 1, 1, 0, 0);
        face.Faces.Add(new(0, 1, 2));
        var profile = new SurfaceProfile(face);
        foreach (float angle in new[] { 0f, MathF.Tau / MaskLenses.Rays })
            Assert.Equal(30, MaskLenses.ClearRadius(profile, default, Direction(angle), 30, 0));
        MaskLenses.Bounds Limits(Vector3 center = default) =>
            MaskLenses.MeasureLimits(profile, center, Vector3.UnitX, Vector3.UnitY, 33, null, default);
        Vector3[] Fit(MaskLenses.Bounds limits) =>
            MaskLenses.FitOutline(default, Vector3.UnitX, Vector3.UnitY, limits, MaskLenses.Stiffness.Default);
        var limits = Limits();
        Assert.Null(limits.Hits[0]);
        Assert.NotNull(limits.Hits[4]);
        var edge = Fit(limits);
        Assert.InRange(edge[MaskLenses.Steps / (2 * MaskLenses.Rays)].Length(), 15, 20);
        Assert.Empty(Fit(Limits(point)));
        Assert.InRange(edge[0].Length(), 16, 21);
        Assert.InRange(edge[MaskLenses.Steps / 2].Length(), 29, 30.001f);
        // No corner, including at the seam above the eye.
        for (int i = 0; i < edge.Length; i++)
        {
            var a = edge[i] - edge[(i + edge.Length - 1) % edge.Length];
            var b = edge[(i + 1) % edge.Length] - edge[i];
            Assert.True(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)) > .99f);
        }
    }

    [Fact]
    public void LidBurstCorrectsRecessedEyesWithoutChangingIpdOrColor()
    {
        Assert.Equal(1, LidPatch.Weight(7.5f));
        Assert.Equal(.5f, LidPatch.Weight(10));
        Assert.Equal(0, LidPatch.Weight(12.5f));
        var phantom = HeadFit.Phantom.Create();
        var front = phantom.Frames.Take(5);
        // Tracked eye centers are behind the actual ones. Give the two lids
        // different depths and a distinct color to detect any cross-contamination.
        var frames = front.Concat(front).Concat(phantom.Frames).Select((f, index) =>
        {
            bool closed = index is >= 5 and < 10;
            return f with
            {
                LeftEye = new(32, 0, -16), RightEye = new(-32, 0, -16),
                CameraToWorld = index < 10 ? Matrix4x4.CreateTranslation(0, -.035f, .20f) : f.CameraToWorld,
                Timestamp = index + 1, DepthTimestamp = index + 1,
                Samples = f.Samples.Select(sample =>
                {
                    var p = sample.Position;
                    float r = new Vector2(Math.Abs(p.X) - 32, p.Y).Length();
                    if (closed) p.Z = float.Lerp(p.Z, p.X > 0 ? 6 : 4, LidPatch.Weight(r));
                    return sample with { Position = p, Color = closed ? 0xFFFF0000u : r < 6 ? 0xFF305090u : 0xFFE2A076u };
                }).ToArray()
            };
        }).ToArray();
        var surface = RegisteredFrame.FuseBursts(phantom with { Frames = frames }, default);
        var plan = new MaskContours(surface);
        var scan = new MaskFitting(plan, default);
        var lenses = scan.Lenses;
        foreach (int side in new[] { -1, 1 })
        {
            float expectedZ = side > 0 ? 8 : 6;
            var eye = surface.EyeCenter(side);
            Assert.Equal(32 * side, eye.X);
            Assert.Equal(0, eye.Y);
            Assert.InRange(eye.Z, expectedZ - .5f, expectedZ + .5f);
            var iris = plan.Profile.Over(eye.X, 0)!;
            Assert.InRange(iris.Point.Z - eye.Z, 10.7f, 11.3f);
            Assert.Equal(48f, surface.Colors![iris.Face.A].X, 2);
            Assert.True((surface.Nodes[iris.Face.A].Views & 2) != 0);
            Assert.Equal(0, surface.Nodes[plan.Profile.Over(eye.X, 16)!.Face.A].Views & 2);
            Assert.True(Vector3.Dot(lenses.Plane.Origin - iris.Point, lenses.Plane.Normal) > 10);
            // The synthetic lids differ by 2 mm. The plane must rotate
            // with their baseline so the 45 degree rings have equal radii.
            var field = scan.Fields[side < 0 ? 0 : 1];
            var pupil = eye + 11 * lenses.Plane.Normal;
            float relief = Vector3.Dot(lenses.Plane.Origin - pupil, lenses.Plane.Normal);
            Assert.Equal(12, relief, 4);
            Assert.InRange(Vector3.Distance(field.Center, scan.Rims[side < 0 ? 0 : 1].Center), 0, .0001f);
            Assert.InRange(Vector3.Distance(field.Center, pupil + relief * lenses.Plane.Normal), 0, .0001f);
            Assert.Equal(relief, Vector3.Distance(field.Rings[8][0], field.Center), 4);
        }
        var a = surface.EyeCenter(-1) + 11 * lenses.Plane.Normal;
        var b = surface.EyeCenter(1) + 11 * lenses.Plane.Normal;
        Assert.InRange(Vector3.Distance(Vector3.Normalize(b - a), lenses.Plane.Across), 0, .00001f);
        Assert.True(lenses.Plane.Normal.X < 0);
        Assert.Equal(-10, MathF.Asin(lenses.Plane.Normal.Y) * 180 / MathF.PI, 3);
        Assert.Equal(Vector3.Distance(a, b), Vector3.Distance(scan.Rims[0].Center, scan.Rims[1].Center), 4);
        for (int i = 0; i < MaskLenses.Steps; i++)
        {
            var first = Vector3.Normalize(scan.Fields[0].Overlap[i] - a);
            var second = Vector3.Normalize(scan.Fields[1].Overlap[i] - b);
            Assert.InRange(Vector3.Distance(first, second), 0, .00001f);
        }
        Assert.Equal(0, surface.Nodes[HeadSurface.Id(0, 0)].Views & 2);
        Assert.Equal(64, 2 * surface.EyeHalfSpan);
        Assert.Equal(23, Vector3.Dot(lenses.Plane.Origin - surface.EyeMidDepth * Vector3.UnitZ, lenses.Plane.Normal), 3);
        Assert.Throws<InvalidDataException>(() => new LidPatch(new HeadSurface(), Matrix4x4.Identity).CenterDepth(32));

        var viewer = new MaskReview(new SoftwareImagePipeline().CreateImage(), plan);
        viewer.Reveal(scan, null);
        viewer.Advance(2.5f, null);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 480, 480), Content = viewer };
        var doc = new SVGDocument { Content = window.RootView, Size = (480, 480), FontUris = Xui.Core.Fonts.Inter.URIs };
        var lines = Render(doc, "MaskLidCorrection");
        Assert.Equal(4, lines.AsSpan().Count("stroke=\"#25ED76\""));
    }

    [Fact]
    public async Task GuidedMirrorUsesOneEyeExposureAndShowsTheFinishedMesh()
    {
        var source = HeadFit.Phantom.Create();
        var frames = source.Frames.Take(5).Concat(source.Frames).Select((f, index) =>
        {
            // Distinct colors in each chin-up exposure. Other views have a
            // different iris color, which should never enter the eye blend.
            var camera = index < 5 ? Matrix4x4.CreateTranslation(0, -.035f, .20f) : f.CameraToWorld;
            return f with
            {
                Timestamp = index + 1, DepthTimestamp = index + 1, CameraToWorld = camera,
                Samples = f.Samples.Select(p =>
                {
                    float d = new Vector2(Math.Abs(p.Position.X) - 32, p.Position.Y).Length();
                    uint rgb = d < 19 ? (index < 5 ? 0xFF305090u + (uint)(index * 14) : 0xFFEF5030u)
                        : p.Position.Y > 35 ? 0xFF5595CBu : 0xFFE2A076u;
                    return p with { Color = rgb };
                }).ToArray()
            };
        }).ToArray();
        var model = source with { Frames = frames };
        var snapshots = new List<HeadSurface>();
        float last = 0;
        var surface = RegisteredFrame.FuseBursts(model, default, (fraction, partial) =>
        {
            Assert.True(fraction > last && fraction < 1);
            last = fraction;
            if (partial is not null) snapshots.Add(partial);
        });
        Assert.Same(surface, snapshots[^1]);
        Assert.True(snapshots[0].Active.Length < surface.Active.Length);
        Assert.Contains(surface.Active, i => surface.Nodes[i].Views == 15);
        var eyes = surface.Active.Where(i => surface.EyeDistance(surface.Nodes[i].Point) < 14)
            .Select(i => surface.Colors![i]).Where(c => c.W > 0).ToArray();
        Assert.True(eyes.Length > 300);
        Assert.All(eyes, c => Assert.Equal(48f, c.X, 2));
        Assert.Single(eyes.Select(c => MathF.Round(c.Z)).Distinct());
        Assert.Contains(surface.Active, i => surface.Colors![i].X > 200 && surface.EyeDistance(surface.Nodes[i].Point) > 25);

        bool tapped = false;
        var image = new SoftwareImagePipeline().CreateImage();
        var reveal = new MaskReveal(image, () => tapped = true);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform())
            .AddSingleton<Xui.Core.DI.IDeviceInfo>(new TestDeviceInfo()).BuildServiceProvider();
        var body = new Border { Content = reveal };
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 680), Content = body };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 680), FontUris = Xui.Core.Fonts.Inter.URIs };
        reveal.Update(.2f, snapshots[1]);
        reveal.Advance(1, null);
        var initial = Render(doc, "MaskDigitizeEyes");
        Assert.Contains("20%", initial);
        reveal.Clicked!();
        Assert.False(tapped);
        reveal.Update(.6f, snapshots[3]);
        reveal.Advance(1, null);
        var middle = Render(doc, "MaskDigitize");
        Assert.Contains("60%", middle);
        Assert.Contains("Building your scan", middle);
        reveal.Advance(.05f, Matrix4x4.CreateRotationY(.35f) * Matrix4x4.CreateScale(.01f, .01f, -.001f));
        Assert.NotEqual(middle, Render(doc, "MaskMirror"));
        reveal.Update(1, surface);
        reveal.Advance(1, null);
        var captured = Render(doc, "MaskCaptured");
        Assert.Contains("Next", captured);
        string squircle = captured[captured.IndexOf("<path d=", StringComparison.Ordinal)..captured.IndexOf(" clip-rule", StringComparison.Ordinal)];
        reveal.Clicked!();
        Assert.True(tapped);

        var milestones = new List<float>();
        var scan = MaskFitting.Prepare(surface, default, milestones.Add);
        Assert.Equal(new[] { .96f, .97f, .98f, .99f }, milestones);
        var plan = scan.Plan;
        Assert.True(plan.Complete);
        bool restarted = false;
        var plane = scan.Lenses.Plane;
        Assert.Equal(23, plane.Origin.Length(), 3);
        Assert.Equal(-10, MathF.Asin(plane.Normal.Y) * 180 / MathF.PI, 3);
        for (int eye = 0; eye < 2; eye++)
        {
            int sign = eye == 0 ? -1 : 1;
            var lens = scan.Lenses.Eyes[eye];
            Assert.Equal(MaskLenses.Steps, lens.Limits.Hits.Length);
            Assert.Contains(lens.Limits.Hits, p => p.HasValue);
            foreach (var sample in lens.Limits.Hits)
            {
                if (sample is not { } skin) continue;
                Assert.Null(plan.Profile.Closest(skin, .999f));
                Assert.NotNull(plan.Profile.Closest(skin, 1.021f));
            }
            CheckLensClearance(plan, scan.Lenses, eye);
            Assert.InRange(sign * lens.Outline[MaskLenses.Steps / 4].X, 63, 65.001f);
        }
        foreach (int percent in new[] { 25, 50, 75, 100 })
        {
            var refined = scan.Finish.At(percent);
            for (int eye = 0; eye < 2; eye++)
            {
                var lens = scan.Lenses.Eyes[eye];
                for (int i = 0; i < MaskLenses.Steps; i++)
                {
                    var point = refined[eye].Outline[i];
                    float radius = Vector3.Distance(point, lens.Center);
                    Assert.InRange(radius, 0, lens.Limits.Hard[i] + .001f);
                    if (radius > Vector3.Distance(lens.Outline[i], lens.Center) + .001f)
                        Assert.Null(plan.Profile.Closest(point, 1.999f));
                    int neighbor = (i + 1) % MaskLenses.Steps;
                    var mid = (point + refined[eye].Outline[neighbor]) * .5f;
                    Assert.Null(plan.Profile.Closest(mid, .999f));
                    if (Vector3.Distance(mid, lens.Center) >
                        Vector3.Distance((lens.Outline[i] + lens.Outline[neighbor]) * .5f, lens.Center) + .001f)
                        Assert.Null(plan.Profile.Closest(mid, 1.999f));
                }
            }
        }
        bool stopped = false;
        var stages = new MaskStages(image, scan, () => restarted = true, reveal.Projection, () => stopped = true);
        body.Content = new Border { BackgroundColor = Xui.Core.Canvas.Colors.White,
            Content = new Xui.ToolKit.UI.Design.DesignSystemView(stages) };
        var viewer = Assert.IsType<MaskReview>(stages[0]);
        stages.Advance(1, null);
        var sections = Render(doc, "MaskSections");
        Assert.Contains("Tracing face contours", sections);
        Assert.Contains("40%", sections);
        var next = Assert.IsType<MaskFooter>(stages[1][0]);
        Assert.Null(next.Clicked);
        Assert.Contains(squircle, sections);
        Assert.DoesNotContain("#3FEAD6", sections);
        Assert.DoesNotContain("Drag to rotate", sections);
        stages.Advance(.5f, null);
        var ridge = Render(doc, "MaskBridgeTrace");
        Assert.NotEqual(sections, ridge);
        Assert.DoesNotContain("#FAA8FF", ridge);
        stages.Advance(.5f, null);
        Assert.Contains("#FAA8FF", Render(doc, "MaskRimTrace"));
        Assert.True(viewer.Revealing);
        stages.Advance(.5f, null);
        var lines = Render(doc, "MaskContoursReady");
        Assert.Equal(51, scan.FaceClearance.Length);
        Assert.Contains("stroke=\"#B0B7C1\"", lines);
        Assert.Contains("screen plane", lines);
        Assert.All(viewer.Screen!.Outside, p =>
            Assert.Equal(50, Vector3.Dot(p - plane.Origin, plane.Normal), 3));
        Assert.NotEmpty(scan.FaceClearance[0]);
        Assert.Contains(scan.FaceClearance[1..], level => level.Length > 0);
        Assert.Contains("stroke-width=\"0.45\"", lines);
        Assert.Contains("stroke-width=\"0.85\"", lines);
        Assert.DoesNotContain("stroke-width=\"0.45\"", ridge);
        Assert.Contains("#3FEAD6", lines);
        Assert.Contains("#FAA8FF", lines);
        Assert.False(viewer.Revealing);
        Assert.DoesNotContain("#207AFF", lines);
        Assert.DoesNotContain("#FF414B", lines);
        Assert.DoesNotContain("fill=\"#25ED76\"", lines);
        Assert.Equal(4, lines.AsSpan().Count("stroke=\"#25ED76\""));
        viewer.ShowLensDiagnostics = true;
        viewer.InvalidateRender();
        var debug = doc.ToSVG();
        Assert.DoesNotContain("#207AFF", debug);
        Assert.Equal(2, debug.AsSpan().Count("stroke=\"#FFCE62\""));
        var hits = scan.Lenses.Eyes.SelectMany(l => l.Limits.Hits);
        Assert.Equal(hits.Count(h => h.HasValue), debug.AsSpan().Count("fill=\"#FF414B\""));
        Assert.Equal(16, debug.AsSpan().Count("fill=\"#25ED76\""));
        viewer.ShowLensDiagnostics = false;
        var front = Matrix4x4.CreateScale(.01f, .01f, -.001f);
        stages.Advance(.1f, front);
        var contours = Render(doc, "MaskLensFront");
        Assert.NotEqual(lines, contours);
        Assert.Equal(2, contours.AsSpan().Count("stroke=\"#1675FF\""));
        Assert.Equal(2, contours.AsSpan().Count("stroke=\"#49B6FF\""));
        Assert.Equal(2, contours.AsSpan().Count("fill=\"#49B6FF\""));
        Assert.Contains("stroke=\"#FF2020\"", lines);
        Assert.True(MaskReveal.Project(new(-73, 0, 0), front).X < MaskReveal.Side / 2);
        Assert.True(MaskReveal.Project(new(-73, 0, 0), null).X < MaskReveal.Side / 2);
        Assert.DoesNotContain("Symmetry", lines);
        Assert.Equal(scan.Finish.At(100)[0].Outline, viewer.Rims[0].Outline);
        Assert.Contains("Next · Fit mask", lines);
        Assert.DoesNotContain("Scan again", lines);
        next.Clicked!();
        var pending = Assert.IsAssignableFrom<Task<TempleMesh>>(stages.Pending);
        Assert.Contains("Building the mesh", doc.ToSVG());
        var fittingGlass = Assert.IsType<MaskOptics>(viewer.Optics);
        Assert.Null(fittingGlass.Loft);
        var result = await pending;
        // A fast worker must not skip the live correction preview. Drive its
        // display clock independently of the speed of the test machine.
        stages.Advance(.1f, null);
        Assert.Contains("Relaxing the mesh", Render(doc, "MaskRelaxing"));
        var initialCover = Assert.IsType<NoseCover>(viewer.Cover);
        for (int i = 0; i < 7; i++) stages.Advance(.1f, null);
        var fitting = Render(doc, "MaskFitting");
        Assert.Contains("Fitting the mask", fitting);
        Assert.NotSame(initialCover, Assert.IsType<NoseCover>(viewer.Cover));
        Assert.Same(fittingGlass, viewer.Optics);
        AssertWhiteQuads("MaskFitting", 90, 280);
        Assert.Contains(squircle, fitting);
        for (int i = 0; i < 6; i++) stages.Advance(.1f, null);
        Assert.Contains("Smoothing the mask", doc.ToSVG());
        Assert.NotNull(viewer.Cover);
        for (int i = 0; i < 10 && stages.Pending != null; i++) stages.Advance(.1f, null);
        Assert.Null(stages.Pending);
        Assert.False(restarted);
        var final = Render(doc, "MaskFinished");
        Assert.Contains("Your fitted mask", final);
        Assert.Null(viewer.Screen);
        Assert.DoesNotContain("#B0B7C1", final);
        AssertWhiteQuads("MaskFinished", 90, 280);
        Assert.Contains(squircle, final);
        Assert.DoesNotContain("Edit mask", final);
        Assert.Contains("Next · Build headset", final);
        Assert.Same(fittingGlass, viewer.Optics);
        Assert.DoesNotContain("Mask only", final);
        Assert.DoesNotContain("Relax quads", final);
        Assert.DoesNotContain("#FAA8FF", final);
        stages.Advance(.1f, reveal.Projection);
        Assert.NotEqual(final, Render(doc, "MaskFinishedTurn"));
        var curves = scan.Curves!;
        var raw = new TempleMesh(plan, new MaskBands(plan, curves, plan.Spine!.Fit(curves)));
        var solver = new MaskRefinement(raw, plan.Profile, curves);
        Assert.Equal(solver.Smooth(solver.Fit(solver.Relax(3)), .75f).Points, result.Points);
        next.Clicked!();
        Assert.False(restarted);
        Assert.DoesNotContain("Symmetry", doc.ToSVG());
        Assert.Same(viewer.Rims, viewer.Optics!.Eyes);
        Assert.Equal(scan.Finish.At(100)[1].Outline, viewer.Optics!.Eyes[1].Outline);
        var optics = Assert.IsType<MaskOptics>(viewer.Optics);
        CheckOptics(scan.Lenses, optics, scan.Rims);
        Assert.Same(Assert.IsType<LensLoft>(scan.Loft), optics.Loft);
        CheckLoftCrossings(scan.Loft!);
        stages.Advance(.1f, front);
        Assert.All(optics.Eyes, lens => Assert.Null(lens.Probe));
        var module = Render(doc, "MaskOpticsFront");
        AssertGraphite("MaskOpticsFront");
        Assert.Contains("Headset assembly", module);
        Assert.DoesNotContain("#1675FF", module);
        Assert.DoesNotContain("#49B6FF", module);
        var pupils = plane.Normal * MaskLenses.EyeRadius;
        var fields = LensField.Build(plane, optics.Eyes, plan.Surface.EyeCenter(-1) + pupils,
            plan.Surface.EyeCenter(1) + pupils);
        Assert.Equal(2, fields.Length);
        for (int eye = 0; eye < fields.Length; eye++)
        {
            var field = fields[eye];
            Assert.Equal(field.Overlap, scan.Fields[eye].Overlap);
            Assert.Equal(MaskLenses.Steps, field.Overlap.Length);
            var pupil = plan.Surface.EyeCenter(eye * 2 - 1) + pupils;
            Assert.InRange(Vector3.Distance(field.Center, plane.ToHead(plane.Project(pupil))), 0, .001f);
            Assert.True(field.Rings.Length >= 6);
            for (int i = 0; i < field.Rings.Length; i++)
            {
                var ray = Vector3.Normalize(field.Rings[i][0] - pupil);
                float angle = MathF.Acos(Vector3.Dot(ray, plane.Normal)) * 180 / MathF.PI;
                Assert.InRange(Math.Abs(angle - (i + 1) * 5), 0, .001f);
            }
        }
        foreach (var lens in optics.Eyes)
        {
            Assert.False(lens.WallContacts.IsValueCreated);
            Assert.False(lens.OffsetSections.IsValueCreated);
        }
        viewer.ShowLensDiagnostics = true;
        viewer.InvalidateRender();
        var diagnostics = doc.ToSVG();
        foreach (var mark in new[] { "stroke-width=\"1.25\"", "#F41D35", "#FF414B", "#43CCFF", "stroke-width=\"2.8\"" })
        {
            Assert.DoesNotContain(mark, module);
            Assert.Contains(mark, diagnostics);
        }
        viewer.ShowLensDiagnostics = false;
        viewer.InvalidateRender();
        var dip = plan.NoseDip!.Value;
        Assert.InRange(Vector3.Distance(plane.ToHead(plane.Project(dip)), optics.ProjectDip(dip)), 0, .001f);
        foreach (var lens in optics.Eyes)
        {
            Assert.True(lens.WallContacts.IsValueCreated);
            Assert.True(lens.OffsetSections.IsValueCreated);
            Assert.All(lens.Sections, section => Assert.NotEmpty(section));
            Assert.Equal(lens.Outline.Length, lens.Contacts.Length);
            Assert.Contains(lens.Contacts, c => c is { AtLimit: false });
            Assert.Contains(lens.Contacts, c => c is null);
            foreach (var hit in lens.Contacts.OfType<MaskLenses.Contact>())
            {
                Assert.NotNull(plan.Profile.Closest(hit.Skin, .001f));
                Assert.InRange(hit.Gap, 0, MaskLenses.NearLimit);
            }
        }
        Assert.Contains("Inspect model", module);
        Assert.Contains(squircle, module);
        foreach (int side in new[] { -1, 1 })
        {
            stages.Advance(.1f, Matrix4x4.CreateRotationY(side * MathF.PI / 9) * front);
            var name = side < 0 ? "MaskLeft20" : "MaskRight20";
            Assert.NotEqual(module, Render(doc, name));
            // Both synthetic irises should still be blue through the glass.
            var rgba = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, name + ".png"), out int width, out _);
            foreach (int x in new[] { 137, 253 })
            {
                int p = 4 * (198 * width + x);
                Assert.True(rgba[p + 2] > rgba[p] + 60);
            }
        }
        stages.Advance(.1f, Matrix4x4.CreateRotationY(.85f) * front);
        Assert.NotEqual(module, Render(doc, "MaskOpticsTurn"));
        Assert.DoesNotContain("Gaze", module);
        Assert.DoesNotContain("Nose stiffness", module);
        Assert.DoesNotContain("Brow stiffness", module);
        Assert.Equal(10, scan.Lenses.Gaze);
        Assert.Equal(new MaskLenses.Stiffness(15, 200), scan.Lenses.Weights);
        Assert.Same(next, stages[1][0]);
        Assert.False(stopped);
        next.Clicked!();
        Assert.True(stopped);
        Assert.False(restarted);
        var housing = Assert.IsType<HeadsetShell>(viewer.Shell);
        CheckLoftCrossings(scan.Loft!, housing.Body);
        var solid = Render(doc, "MaskHousing");
        AssertGraphite("MaskHousing");
        Assert.DoesNotContain("#FFAB43", solid);
        SelectScreen(2);
        Assert.Null(viewer.Shell);
        var inspection = Render(doc, "MaskInspection");
        AssertGraphite("MaskInspection");
        Assert.Contains("Drag to rotate", inspection);
        Assert.Contains("Show shell", inspection);
        Assert.Same(optics, viewer.Optics);
        Assert.Contains("17 Pro Max", inspection);
        Assert.Contains("#FFAB43", inspection);
        Assert.Equal(2, inspection.AsSpan().Count("stroke=\"#FFE581\""));
        void SelectScreen(int index)
        {
            var option = stages[1][0][index];
            foreach (var phase in new[] { TouchPhase.Start, TouchPhase.End })
            {
                var touch = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = option.LocalToGlobal(option.Frame.Center) }]);
                window.OnTouch(ref touch);
            }
        }
        var maxGuide = Assert.IsType<ScreenGuide>(viewer.Screen);
        SelectScreen(1);
        var proGuide = Assert.IsType<ScreenGuide>(viewer.Screen);
        Assert.True(proGuide.Outside.Max(p => p.X) < maxGuide.Outside.Max(p => p.X));
        Assert.NotEqual(inspection, Render(doc, "MaskInspectionPro"));
        SelectScreen(2);
        Assert.Null(viewer.Screen);
        Assert.DoesNotContain("#FFAB43", Render(doc, "MaskInspectionHidden"));
        SelectScreen(0);
        Assert.NotNull(viewer.Shell);
        SelectScreen(2);
        Assert.Equal(maxGuide.Outside, viewer.Screen!.Outside);
        void Touch(TouchPhase phase, int x, int id = 1)
        {
            var touch = new TouchEventRef([new Touch { Index = id, Phase = phase, Position = new(x, 180) }]);
            window.OnTouch(ref touch);
        }
        Touch(TouchPhase.Start, 20);
        Touch(TouchPhase.Move, 147);
        Assert.Contains("#FFAB43", Render(doc, "MaskInspectionProfile"));
        Touch(TouchPhase.End, 147);
        SelectScreen(2);
        SelectScreen(2);
        Assert.NotNull(viewer.Shell);
        Assert.DoesNotContain("#FFAB43", Render(doc, "MaskHousingProfile"));
        AssertGraphite("MaskHousingProfile");
        SelectScreen(2);
        Touch(TouchPhase.Start, 147);
        Touch(TouchPhase.Move, 365);
        var frame = TimeSpan.FromSeconds(1.0 / 60);
        viewer.Animate(TimeSpan.Zero, frame);
        Touch(TouchPhase.End, 365);
        var yaw = viewer.Yaw;
        Assert.InRange((double)yaw, 160, 180);
        viewer.Animate(frame, frame * 2);
        Assert.True(viewer.Yaw > yaw);
        Assert.NotEqual(inspection, Render(doc, "MaskInspectionBack"));
        Touch(TouchPhase.Start, 150);
        Touch(TouchPhase.Start, 230, 2);
        Touch(TouchPhase.Move, 310, 2);
        Touch(TouchPhase.End, 310, 2);
        Touch(TouchPhase.End, 150);
        Assert.Equal(2, (double)viewer.Zoom);
        yaw = viewer.Yaw;
        viewer.Animate(frame * 2, frame * 3);
        Assert.Equal(yaw, viewer.Yaw);
        Render(doc, "MaskInspectionZoom");
        next.Clicked!();
        Assert.NotNull(viewer.Shell);
        next.Clicked!();
        Assert.True(viewer.Finished);
        Assert.Contains("Scan again", Render(doc, "MaskFinishedZoom"));
        next.Clicked!();
        Assert.True(restarted);
        using var cancel = new CancellationTokenSource();
        int received = 0;
        Assert.Throws<OperationCanceledException>(() => solver.Relax(3, _ =>
        {
            received++;
            cancel.Cancel();
        }, cancel.Token));
        Assert.Equal(1, received);
    }

    [Fact]
    public void LensFittingRetainsClearanceAcrossGazeAndStiffnessSettings()
    {
        var plan = MaskContours.Build(HeadFit.Phantom.Create());
        var five = new MaskLenses(plan, default, 5);
        var fifteen = new MaskLenses(plan, default, 15);
        Assert.NotEqual(five.Eyes[0].Limits.Hard, fifteen.Eyes[0].Limits.Hard);
        var stiff = new MaskLenses(fifteen, new(200, 200), default);
        var soft = new MaskLenses(fifteen, new(15, 0), default);
        foreach (var lenses in new[] { five, fifteen, stiff, soft })
        {
            CheckOptics(lenses, new MaskOptics(lenses));
            for (int i = 0; i < 2; i++) CheckLensClearance(plan, lenses, i);
        }
        for (int i = 0; i < 2; i++)
        {
            Assert.Same(fifteen.Eyes[i].Limits, stiff.Eyes[i].Limits);
            Assert.Same(fifteen.Eyes[i].Limits, soft.Eyes[i].Limits);
            Assert.NotEqual(fifteen.Eyes[i].Outline, stiff.Eyes[i].Outline);
            Assert.True(BrowBend(fifteen.Eyes[i]) < BrowBend(soft.Eyes[i]));
            Assert.True(BrowBend(fifteen.Eyes[i], includeJoin: true) < BrowBend(soft.Eyes[i], includeJoin: true));
        }
    }

    [Fact]
    public async Task LensProbeRollsOnTheSharedPlaneAndShowsContacts()
    {
        // Raise the synthetic bridge so the dip is within 6 mm of the lens plane.
        var model = HeadFit.Phantom.Create();
        foreach (var frame in model.Frames)
        for (int i = 0; i < frame.Samples.Length; i++)
        {
            var sample = frame.Samples[i];
            var p = sample.Position;
            float lift = 5 * MathF.Exp(-p.X * p.X / 150 - (p.Y - 5) * (p.Y - 5) / 300);
            frame.Samples[i] = sample with { Position = p + lift * Vector3.UnitZ, Color = 0xFFE2A076u };
        }
        var plan = MaskContours.Build(model);
        var scan = new MaskFitting(plan, default);
        var lenses = scan.Lenses;
        var optics = new MaskOptics(lenses);
        var dip = plan.NoseDip!.Value;
        Assert.True(Vector3.Distance(dip, optics.ProjectDip(dip)) < 6);
        foreach (var lens in lenses.Eyes)
        {
            var fan = Assert.IsType<LensProbe.Fan>(lens.Limits.Brow);
            Assert.InRange(fan.Used, 3, 8);
            foreach (var hit in fan.Hits)
            {
                Assert.NotNull(plan.Profile.Closest(hit.Skin, .001f));
                Assert.True(plan.Surface.EyeDistance(hit.Skin) > 16);
                Assert.InRange(Vector3.Distance(optics.ProjectDip(hit.Skin), hit.Projected), 0, .001f);
            }
            var ball = Assert.IsType<LensProbe>(lens.Probe);
            Assert.Equal(lens.Center - 4 * lenses.Plane.Normal, ball.Path[0]);
            Assert.NotEmpty(ball.Contacts);
            foreach (var center in ball.Path)
            {
                Assert.InRange(Math.Abs(Vector3.Dot(center - lenses.Plane.Origin, lenses.Plane.Normal) + 4), 0, .001f);
                Assert.Null(plan.Profile.Closest(center, 3.998f));
            }
            foreach (var contact in ball.Contacts)
            {
                Assert.NotNull(plan.Profile.Closest(contact, .001f));
                Assert.InRange(Vector3.Distance(contact, ball.Path[^1]), 3.999f, 4.031f);
            }
        }

        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        var viewer = new MaskReview(new SoftwareImagePipeline().CreateImage(), plan);
        viewer.Reveal(scan, Matrix4x4.CreateScale(.014f, .014f, -.001f));
        viewer.Show(mesh: await scan.Start(), face: MaskReview.FaceDisplay.Overlay);
        viewer.ShowOptics(optics);
        using var window = new Window(services) { DisplayArea = new(0, 0, 520, 520), Content = viewer };
        var doc = new SVGDocument { Content = window.RootView, Size = (520, 520), FontUris = Xui.Core.Fonts.Inter.URIs };
        var clean = Render(doc, "MaskLensClean");
        foreach (var mark in new[] { "#FFBD27", "#36FCCC", "#43CCFF", "#FF414B", "#F41D35", "stroke-width=\"1.25\"" })
            Assert.DoesNotContain(mark, clean);
        viewer.ShowLensDiagnostics = true;
        viewer.Advance(.3f, null);
        var rolling = Render(doc, "MaskProbeRolling");
        Assert.Contains("#FFBD27", rolling);
        Assert.DoesNotContain("#36FCCC", rolling);
        Assert.DoesNotContain("#43CCFF", rolling);
        viewer.Advance(.7f, null);
        var settled = Render(doc, "MaskProbeSettled");
        Assert.Contains("#43CCFF", settled);
        Assert.Contains("#36FCCC", settled);
        Assert.Contains("#FFBD27", settled);
    }

    [Fact]
    public void LensProbeUsesTheOutwardRunAndRejectsNoseOnlyHits()
    {
        static LensProbe.Hit H(float x, float y) => new(new(x, y, 18), new(x, y, 23));
        LensProbe.Hit[] hits = [H(-15, 2), H(-17, 7), H(-20, 10), H(-18, 11),
            H(-16, 12), H(-14, 13), H(-12, 14), H(-10, 23), H(-9, 29)];
        var origin = new Vector3(0, 0, 23);
        var fit = LensProbe.Fit(hits, origin, Vector3.UnitX, Vector3.UnitY);
        Assert.Equal(2, fit.First);
        Assert.Equal(5, fit.Used);
        Assert.Equal(.5f, fit.Slope, 4);
        Assert.Equal(hits[2].Projected, fit.A);
        Assert.Equal(hits[6].Projected, fit.B);
        var nose = LensProbe.Fit(hits[..3], origin, Vector3.UnitX, Vector3.UnitY);
        Assert.Equal(0, nose.Used);
        Assert.Equal(0, nose.Slope);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void LensProbeFindsTheBrowSlopeAndStopsAtTheFirstGap(int side)
    {
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(0, 0, 23),
            Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        var outward = side * Vector3.UnitX;
        var origin = plane.Origin + 32 * outward;
        var mesh = new HeadSurface();
        void Brow(int index, float from, float to)
        {
            Vector3 P(float x, float z) => origin + x * outward + new Vector3(0, 20 + .25f * x, z);
            mesh.Nodes[index] = new(P(from, -7), default, 1, 1, 0, 0);
            mesh.Nodes[index + 1] = new(P(from, -1), default, 1, 1, 0, 0);
            mesh.Nodes[index + 2] = new(P(to, -1), default, 1, 1, 0, 0);
            mesh.Nodes[index + 3] = new(P(to, -7), default, 1, 1, 0, 0);
            mesh.Faces.Add(new(index, index + 1, index + 2));
            mesh.Faces.Add(new(index, index + 2, index + 3));
        }
        Brow(0, -30, -5);
        Brow(4, 10, 25);
        var face = new SurfaceProfile(mesh);
        var seed = origin - 24 * outward + 12 * plane.Up;
        var fan = Assert.IsType<LensProbe.Fan>(LensProbe.Sweep(face, plane, origin, outward, 32, seed, default));
        Assert.InRange(fan.Used, 3, 8);
        Assert.True(fan.Used < fan.Hits.Length);
        Assert.Equal(.25f, fan.Slope, 3);
        foreach (var hit in fan.Hits)
        {
            Assert.True(Vector3.Dot(hit.Skin - origin, outward) <= -4.999f);
            Assert.Equal(19, hit.Skin.Z, 3);
            Assert.Equal(23, hit.Projected.Z, 3);
            Assert.Equal(plane.Project(hit.Skin), plane.Project(hit.Projected));
        }

        var hard = Enumerable.Repeat(35f, MaskLenses.Steps).ToArray();
        var hits = new Vector3?[MaskLenses.Steps];
        var level = new MaskLenses.Bounds(hard, hits, new(-32, 12), 32);
        var guided = new MaskLenses.Bounds(hard, hits, new(-32, 12), 32, fan);
        Assert.True(guided.Fit[0] > level.Fit[0]);
        Assert.Equal(level.Fit[MaskLenses.Steps / 2], guided.Fit[MaskLenses.Steps / 2]);
        Assert.All(guided.Fit, r => Assert.True(r <= 35));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1.8f, 1)]
    [InlineData(8, 0)]
    public void LensProbeRefinesTheJoinWithoutRotatingTheBroadTangent(float setback, float expectedRadius)
    {
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(0, 0, 23),
            Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        var contacts = Enumerable.Range(0, 8).Select(i =>
            new LensProbe.Hit(default, plane.Origin + new Vector3(-18 + 2 * i, 11 + .5f * i, 0))).ToArray();
        var fan = LensProbe.Fit(contacts, plane.Origin, plane.Across, plane.Up);
        var ray = Vector2.Normalize(fan.Join);
        var wall = plane.Origin + new Vector3(fan.Join + 3 * ray, -setback);
        var across = new Vector3(-ray.Y, ray.X, 0);
        var mesh = new HeadSurface();
        mesh.Nodes[0] = new(wall - 5 * across, default, 1, 1, 0, 0);
        mesh.Nodes[1] = new(wall + 5 * across, default, 1, 1, 0, 0);
        mesh.Nodes[2] = new(wall - 4 * plane.Normal, default, 1, 1, 0, 0);
        mesh.Faces.Add(new(0, 1, 2));
        var face = new SurfaceProfile(mesh);
        var refined = LensProbe.RefineJoin(fan, face, plane, plane.Origin, plane.Across, 32, default);
        Assert.Equal(fan.Slope, refined.Slope);
        Assert.Equal(fan.Anchor, refined.Anchor);
        if (expectedRadius == 0) Assert.Same(fan, refined);
        else
        {
            var p = plane.ToHead(refined.Join) - (setback == 0 ? 0 : expectedRadius) * plane.Normal;
            Assert.InRange(Vector3.Distance(p, wall), expectedRadius, expectedRadius + .031f);
            Assert.True(refined.Join.Length() > fan.Join.Length() + 1);
        }
    }

    [Fact]
    public void LensProbeSlidesAlongTheNoseUntilTheBrowStopsIt()
    {
        var face = new HeadSurface();
        void Wall(int i, Vector3 a, Vector3 b, Vector3 c)
        {
            face.Nodes[i] = new(a, default, 1, 1, 0, 0);
            face.Nodes[i + 1] = new(b, default, 1, 1, 0, 0);
            face.Nodes[i + 2] = new(c, default, 1, 1, 0, 0);
            face.Faces.Add(new(i, i + 1, i + 2));
        }
        Wall(0, new(5, -20, 10), new(5, 40, 10), new(5, 10, 36));
        Wall(3, new(-10, 12, 10), new(40, 12, 10), new(15, 12, 36));
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(0, 0, 23),
            Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        Vector3 start = new(20, 0, 23);
        var field = new LensClearance(face, plane, default);
        Assert.InRange(field.BrowHeight(start)!.Value, 9.49f, 9.51f);
        LensProbe? Probe(float z) => LensProbe.Roll(face, plane, start, new(0, 10, z), default);
        Assert.Null(Probe(17));
        Assert.Null(Probe(29));
        var ball = Assert.IsType<LensProbe>(Probe(17.01f));
        Assert.Equal(4, LensProbe.Radius);
        Assert.Equal(start - 4 * plane.Normal, ball.Path[0]);
        Assert.Contains(ball.Path, p => p.X <= 9.001f && p.Y < 7);
        Assert.All(ball.Path, p =>
        {
            Assert.True(p.X >= 8.999f && p.Y <= 8.001f);
            Assert.Equal(19, p.Z, 4);
        });
        Assert.InRange(Vector3.Distance(ball.Path[^1], new(9, 8, 19)), 0, .002f);
        Assert.Equal(2, ball.Contacts.Length);
        Assert.All(ball.Contacts, p => Assert.Equal(4, Vector3.Distance(p, ball.Path[^1]), 3));
    }

    [Fact]
    public void LensProbeIgnoresEyeSurfaceAndDoesNotInventContacts()
    {
        var mesh = new HeadSurface();
        mesh.Nodes[0] = new(new(3, -3, 10), default, 1, 1, 0, 0);
        mesh.Nodes[1] = new(new(3, 3, 10), default, 1, 1, 0, 0);
        mesh.Nodes[2] = new(new(3, 0, 14), default, 1, 1, 0, 0);
        mesh.Faces.Add(new(0, 1, 2));
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(0, 0, 12),
            Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        var probe = LensProbe.Roll(mesh, plane, new(14, 0, 12), new(0, 0, 14), default);
        Assert.NotNull(probe);
        Assert.Equal(plane.Origin - 4 * plane.Normal, probe.Path[^1]);
        Assert.Empty(probe.Contacts);
    }

    [Fact]
    public void LensClearanceOnSkinSlicesBothSidesOfTheInfiniteTiltedPlane()
    {
        var (sin, cos) = MathF.SinCos(.2f);
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(1, 2, 20),
            Vector3.UnitX, new(0, cos, sin), new(0, -sin, cos));
        var mesh = new HeadSurface();
        // One triangle beyond the temple crosses the entire signed range.
        Vector3 P(float x, float height) => plane.ToHead(new(x, 5)) + height * plane.Normal;
        mesh.Nodes[0] = new(P(70, -51), default, 1, 1, 0, 0);
        mesh.Nodes[1] = new(P(90, -51), default, 1, 1, 0, 0);
        mesh.Nodes[2] = new(P(80, 51), default, 1, 1, 0, 0);
        mesh.Faces.Add(new(0, 1, 2));
        var lines = LensClearance.OnFace(mesh, plane, default);
        Assert.Equal(51, lines.Length);
        var zero = Assert.Single(lines[0]);
        Assert.Equal(10, Vector3.Distance(zero.A, zero.B), 4);
        for (int mm = 0; mm <= 50; mm++)
        {
            var heights = lines[mm].SelectMany(s => new[] { s.A, s.B })
                .Select(p => Vector3.Dot(p - plane.Origin, plane.Normal)).ToArray();
            Assert.Equal(mm <= 30 ? -mm : mm, heights.Min(), 4);
            Assert.Equal(mm, heights.Max(), 4);
            Assert.All(heights, height => Assert.Equal(mm, Math.Abs(height), 4));
        }
    }

    [Fact]
    public void LensSectionsMeasureNormalDistanceAndStopAtTheFittedBoundary()
    {
        // Tilt the lens and the synthetic skin together. In lens coordinates
        // skin z = .75x - 10, so the gap on the plane is (10 - .75x)/1.25.
        var (sin, cos) = MathF.SinCos(.2f);
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(1, 2, 20),
            Vector3.UnitX, new(0, cos, sin), new(0, -sin, cos));
        var face = new HeadSurface();
        void Add(int i, float x, float y) => face.Nodes[i] = new(
            plane.ToHead(new(x, y)) + (.75f * x - 10) * plane.Normal, default, 1, 1, 0, 0);
        Add(0, -25, -25); Add(1, 25, -25); Add(2, 25, 25); Add(3, -25, 25);
        face.Faces.Add(new(0, 1, 2)); face.Faces.Add(new(0, 2, 3));
        Vector3[] outline = [plane.ToHead(new(-10, -8)), plane.ToHead(new(10, -8)),
            plane.ToHead(new(10, 8)), plane.ToHead(new(-10, 8))];
        var field = new LensClearance(face, plane, default);
        var sections = field.Trace(plane.Origin, outline, default);
        Assert.Equal(4, sections.Length);
        for (int level = 0; level < 4; level++)
        {
            float x = (10 - 1.25f * (level + 1) * 3) / .75f;
            var points = sections[level].SelectMany(s => new[] { s.A, s.B }).ToArray();
            Assert.NotEmpty(points);
            foreach (var p in points)
            {
                var uv = plane.Project(p);
                Assert.InRange(Math.Abs(uv.X - x), 0, .001f);
                Assert.InRange(Math.Abs(uv.Y), 0, 8.001f);
                Assert.InRange(Vector3.Distance(plane.ToHead(uv), p), 0, .001f);
            }
            Assert.Equal(-8, points.Min(p => plane.Project(p).Y), 3);
            Assert.Equal(8, points.Max(p => plane.Project(p).Y), 3);
        }

        // A smaller lens misses the outermost two cuts entirely.
        var small = outline.Select(p => Vector3.Lerp(plane.Origin, p, .5f)).ToArray();
        var clipped = field.Trace(plane.Origin, small, default);
        Assert.Empty(clipped[0]);
        Assert.Empty(clipped[3]);
        Assert.All(new LensClearance(new HeadSurface(), plane, default).Trace(plane.Origin, outline, default),
            section => Assert.Empty(section));
    }

    [Fact]
    public void LensContactsUseTheMeasuredSkinAcrossTheWallAndSkipDistantOrMissingData()
    {
        var face = new HeadSurface();
        // This small vertical triangle is closest halfway through the lens.
        face.Nodes[0] = new(new(0, -1, .9f), default, 1, 1, 0, 0);
        face.Nodes[1] = new(new(0,  1, .9f), default, 1, 1, 0, 0);
        face.Nodes[2] = new(new(0,  0, 1.1f), default, 1, 1, 0, 0);
        face.Faces.Add(new(0, 1, 2));
        Vector3[] rim = [new(1, 0, 0), new(1, .2f, 0), new(3, 0, 0), new(6, 0, 0)];
        var contacts = MaskLenses.MeasureContacts(new SurfaceProfile(face), rim, Vector3.UnitZ, default);
        Assert.True(contacts[0]!.Value.AtLimit);
        Assert.Equal(new Vector3(0, 0, 1), contacts[0]!.Value.Skin);
        Assert.True(contacts[1]!.Value.AtLimit);
        Assert.False(contacts[2]!.Value.AtLimit);
        Assert.Equal(3, contacts[2]!.Value.Gap, 4);
        Assert.Null(contacts[3]);
        Assert.All(MaskLenses.MeasureContacts(new SurfaceProfile(new HeadSurface()), rim, Vector3.UnitZ, default),
            c => Assert.Null(c));
    }

    [Fact]
    public void LensStiffnessBlendsAboveTheDipAndLeavesTheTemporalRimAlone()
    {
        var weights = MaskLenses.Stiffness.Default;
        const float degree = MathF.PI / 180;
        float Weight(float angle) => weights.Weight(-20, 10, angle * degree, -60 * degree);
        Assert.Equal(0, Weight(-60), 4);
        Assert.Equal(0, Weight(-75), 4);
        Assert.Equal(0, Weight(-45), 4);
        Assert.Equal(1.5f, Weight(-37.5f), 4);
        Assert.Equal(3, Weight(-30), 4);
        Assert.Equal(0, Weight(300), 4);
        Assert.Equal(.225f, weights.Weight(-20, -12, -95 * degree, -60 * degree), 4);
        Assert.Equal(1.5f, weights.Weight(27, 16, 1, null), 4);
    }

    [Fact]
    public void LensGridSkipsOnlyClearSpaceAndPreservesTheExactStops()
    {
        var plan = ColoredPhantom();
        var lenses = new MaskLenses(plan, default);
        var plane = lenses.Plane;
        for (int eye = 0; eye < 2; eye++)
        {
            var lens = lenses.Eyes[eye];
            var outward = eye == 0 ? -plane.Across : plane.Across;
            var exact = MaskLenses.MeasureLimits(plan.Profile, lens.Center, outward,
                plane.Up, plan.Surface.EyeHalfSpan, plan.NoseDip, default);
            Assert.Equal(exact.Hard, lens.Limits.Hard);
            Assert.Equal(exact.Hits, lens.Limits.Hits);
        }
    }

    [Fact]
    public void LensProgressCountsSectorsAndDirectChecksForBothEyes()
    {
        var plan = ColoredPhantom();
        int checks = 4 * MaskLenses.Steps;
        int completed = 0;
        var level = new MaskLenses(plan, default, 0, progress: fraction =>
        {
            completed++;
            Assert.Equal((float)completed / checks, fraction);
        });
        Assert.Equal(checks, completed);
        Assert.Equal(Vector3.UnitZ, level.Plane.Normal);

        using var cancel = new CancellationTokenSource();
        int reported = 0;
        Assert.Throws<OperationCanceledException>(() => new MaskLenses(plan, cancel.Token, 15, progress: fraction =>
        {
            if (++reported == checks / 4) cancel.Cancel();
        }));
        Assert.Equal(checks / 4, reported);
    }

    [Fact]
    public void LensRecoversRoomAboveTheNoseWithoutCuttingThroughIt()
    {
        // A nasal protrusion limits the lower arc and recedes toward the brow.
        var face = new HeadSurface();
        face.Nodes[0] = new(new(-24, -10, -1), default, 1, 1, 0, 0);
        face.Nodes[1] = new(new(-24, -10, 1), default, 1, 1, 0, 0);
        face.Nodes[2] = new(new(-24, 3, 0), default, 1, 1, 0, 0);
        face.Faces.Add(new(0, 1, 2));
        var profile = new SurfaceProfile(face);
        var limits = MaskLenses.MeasureLimits(profile, default, Vector3.UnitX, Vector3.UnitY, 33, null, default);
        var edge = MaskLenses.FitOutline(default, Vector3.UnitX, Vector3.UnitY, limits, MaskLenses.Stiffness.Default);
        const int stride = MaskLenses.Steps / MaskLenses.Rays;
        Assert.InRange(-edge[36 * stride].X, 20, 23);
        // Recover radial room without requiring the brow to bulge back
        // toward the centerline after the nose has limited the lens.
        Assert.True(edge[40 * stride].Length() > edge[36 * stride].Length() + 1);
        for (int i = 0; i < edge.Length; i++)
        {
            Assert.True(edge[i].X >= -33.001f);
            Assert.True(edge[i].Length() <= limits.Hard[i] + .001f);
            Assert.Null(profile.Closest(edge[i], .999f));
        }
    }

    [Fact]
    public void LensBrowRegistersTheMeasuredTurnAtThreeMillimeters()
    {
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(0, 0, 23),
            Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        var origin = plane.Origin + 32 * plane.Across;
        var sections = Enumerable.Range(0, 31).Select(_ => Array.Empty<MaskContours.Segment>()).ToArray();
        Vector3 P(float x, float y, int mm) => origin + x * plane.Across + y * plane.Up - mm * plane.Normal;
        BrowContour? Find() => BrowContour.Find(sections, plane, origin, plane.Across, 32);

        sections[3] = [new(P(-25, -2, 3), P(-25, 10, 3))];
        sections[7] = [new(P(-22, -3, 7), P(-22, 30, 7))];
        Assert.Null(Find()); // The nose wall alone cannot supply the brow tangent.
        foreach (int mm in new[] { 6, 8, 7 })
        {
            sections[mm] = [
                new(P(-8, -3, -mm), P(-8, 20, -mm)), // Ignore the front side of the plane.
                new(P(-22, -3, mm), P(-22, 8, mm)),
                new(P(-22, 8, mm), P(-20, 11, mm)),
                new(P(-20, 11, mm), P(-14, 13, mm)),
                new(P(-14, 13, mm), P(-4, 15, mm))];
            var guide = Assert.IsType<BrowContour>(Find());
            Assert.Equal(mm, guide.Level);
            Assert.Equal(new Vector2(-25, 0), guide.Points[0]);
            Assert.True(guide.Points[^1].X > -20);
            var hard = Enumerable.Repeat(30f, MaskLenses.Steps).ToArray();
            var eye = new MaskLenses.Bounds(hard, new Vector3?[hard.Length], new(-32, 14), 32, Contour: guide);
            var bounds = MaskLenses.TurnBrow(eye, _ => null);
            Assert.Equal(guide.Points[^2].Y, bounds.Turn!.Value.Join.Y);
            Assert.Equal(hard[3 * MaskLenses.Steps / 4], bounds.Fit[3 * MaskLenses.Steps / 4], 3);
            Assert.Equal(hard[MaskLenses.Steps / 12], bounds.Fit[MaskLenses.Steps / 12]);
            Assert.Equal(hard[96..288], bounds.Fit[96..288]);
        }
        sections[3] = [];
        Assert.Null(Find());
    }

    [Fact]
    public void LensNoseWallsAndBrowJoinsFitIndependently()
    {
        const int n = MaskLenses.Steps, nasal = 3 * n / 4;
        MaskLenses.Bounds Wall(float offset)
        {
            var hard = new float[n];
            for (int i = 0; i < n; i++)
            {
                var (x, y) = MathF.SinCos(i * MathF.Tau / n);
                hard[i] = MaskLenses.Envelope(32, x, y);
                if (x < 0) hard[i] = Math.Min(hard[i], offset / -x);
            }
            return new(hard, new Vector3?[n], new(-32, 16), 32);
        }

        MaskLenses.Bounds[] eyes = [MaskLenses.TurnBrow(Wall(22), _ => 14), MaskLenses.TurnBrow(Wall(26), _ => 17)];
        var pair = MaskLenses.Fit(eyes, MaskLenses.Stiffness.Default);
        var view = new BrowPreview(pair);
        var svg = Render(new SVGDocument { Content = view, Size = (840, 240) }, "MaskBrowJoin");
        Assert.Equal(2, svg.AsSpan().Count("stroke=\"#25ED76\""));
        var turn = eyes[0].Turn!.Value;
        Assert.InRange(Vector2.Distance(new(-17, 14), turn.Join), 0, .001f);
        Assert.InRange(Vector2.Distance(new(-21, 17), eyes[1].Turn!.Value.Join), 0, .001f);
        for (int eye = 0; eye < 2; eye++)
        {
            for (int i = nasal; i <= nasal + 16; i++)
                Assert.InRange(eyes[eye].Hard[i] - pair[eye][i], -.001f, .25f);
            for (int i = 0; i < n; i++)
                Assert.InRange(pair[eye][i], 0, eyes[eye].Hard[i] + .001f);
        }
    }

    [Fact]
    public void LensFieldsTransferTheSameViewDirectionAcrossDifferentEyeDepths()
    {
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(0, 0, 12), Vector3.UnitX,
            Vector3.UnitY, Vector3.UnitZ);
        var left = LensField.FromPupil(plane, new(-32, 0, 0));
        var right = LensField.FromPupil(plane, new(32, 0, 2));
        Assert.Equal(12, left.Relief);
        Assert.Equal(10, right.Relief);
        Assert.Equal(12 / MathF.Sqrt(3), left.Radius(30), 4);
        Assert.Equal(10, right.Radius(45), 4);
        var target = right.Transfer(left, new(-20, 6, 12));
        Assert.Equal(new Vector3(42, 5, 12), target);
        Assert.Equal(new Vector3(-20, 6, 12), left.Transfer(right, target));
    }

    [Fact]
    public void LensFieldsShareDirectionsWhenOneFinishedRimOrEyeDepthChanges()
    {
        var plane = new Xui.Apps.DemoApp.Pages.FaceScan.LensPlane(new(0, 0, 12), Vector3.UnitX,
            Vector3.UnitY, Vector3.UnitZ);
        Vector3 a = new(-32, 0, 2), b = new(32, 0, 0);
        MaskLenses.Lens Square(float x, float half)
        {
            Vector3 center = new(x, 0, 12);
            Vector3 u = Vector3.UnitX * half, v = Vector3.UnitY * half;
            return new(center, new([], [], null, 32),
                [center - u - v, center + u - v, center + u + v, center - u + v],
                null, new(() => []), new(() => []));
        }
        var fit = LensField.Build(plane, [Square(-32, 20), Square(32, 12)], a, b);
        var final = LensField.Build(plane, [Square(-32, 20), Square(32, 18)], a, b);
        Assert.Equal(10, fit[0].Overlap[0].Y, 4);
        Assert.Equal(15, final[0].Overlap[0].Y, 4);
        Assert.Equal(18, final[1].Overlap[0].Y, 4);
        for (int i = 0; i < MaskLenses.Steps; i++)
        {
            var first = Vector3.Normalize(final[0].Overlap[i] - a);
            var second = Vector3.Normalize(final[1].Overlap[i] - b);
            Assert.InRange(Vector3.Distance(first, second), 0, .00001f);
        }
    }

    [Fact]
    public void LensRefinementProtectsStereoOverlapAndSharesTheOuterSilhouette()
    {
        const int n = MaskLenses.Steps;
        MaskLenses.Lens Eye(int side, bool slope = false)
        {
            var hard = new float[n];
            for (int i = 0; i < n; i++)
            {
                var (x, y) = MathF.SinCos(i * MathF.Tau / n);
                hard[i] = MaskLenses.Envelope(32, x, y);
                if (x < 0) hard[i] = Math.Min(hard[i], (side < 0 ? 23 : 25) / -x);
                if (slope && x < 0 && y < 0) hard[i] = Math.Min(hard[i], (side < 0 ? 21 : 18) / (-x - .45f * y));
                if (!slope && side > 0 && y < 0) hard[i] -= 2.5f * MathF.Exp(-25 * x * x);
            }
            var bounds = MaskLenses.TurnBrow(new(hard, new Vector3?[n], new(-32, 12), 32), _ => side < 0 ? 11 : 15);
            var center = 32 * side * Vector3.UnitX;
            var edge = MaskLenses.FitOutline(center, side * Vector3.UnitX, Vector3.UnitY, bounds, MaskLenses.Stiffness.Default);
            return new(center, bounds, edge, null, new(() => []), new(() => []));
        }
        MaskLenses.Lens[] pair = [Eye(-1), Eye(1)];
        var face = new HeadSurface();
        LensField[] fields = [new(pair[0].Center, 12), new(pair[1].Center, 12)];
        var empty = new SurfaceProfile(face);
        var delta = LensRefinement.Calculate(pair, empty, fields, default);
        Vector3 At(int eye, int i) => pair[eye].Outline[i] + delta[eye][i];
        float Difference(int i) => Math.Abs(Vector3.Distance(At(0, i), pair[0].Center) -
            Vector3.Distance(At(1, i), pair[1].Center));
        // Integrate shared solid angle in steradians. The fixture has centered
        // pupils and equal relief, so opposite rays have mirrored indices.
        float[][] radii = pair.Select(lens => lens.Outline.Select(p => Vector3.Distance(p, lens.Center)).ToArray()).ToArray();
        var design = LensRefinement.Design(pair, radii, empty, default);
        static double Overlap(Func<int, int, float> radius, int first = 0, int end = n)
        {
            double area = 0;
            for (int i = first; i < end; i++)
            {
                double r = Math.Min(radius(0, i), radius(1, (n - i) % n));
                area += 1 - 12 / Math.Sqrt(144 + r * r);
            }
            return area * Math.Tau / n;
        }
        var original = Overlap((eye, i) => radii[eye][i]);
        var mirrored = Overlap((eye, i) => design[i]);
        var refined = Overlap((eye, i) => Vector3.Distance(At(eye, i), pair[eye].Center));
        log.WriteLine($"Geometric stereo overlap in sr. Fit {original:F5}, mirrored {mirrored:F5}, refined {refined:F5}");
        // A 60° sector centered on straight down isolates the opening toward the feet.
        const int low = n / 2 - n / 12, high = n / 2 + n / 12;
        var downFit = Overlap((eye, i) => radii[eye][i], low, high);
        var downRefined = Overlap((eye, i) => Vector3.Distance(At(eye, i), pair[eye].Center), low, high);
        log.WriteLine($"Downward overlap in sr. Fit {downFit:F6}, refined {downRefined:F6}");
        Assert.True(downRefined > .974 * downFit);

        // A sloping nose made the old master round off the inner corner and
        // put the low point about 10 mm toward the temple on each side.
        MaskLenses.Lens[] sloped = [Eye(-1, true), Eye(1, true)];
        var shaped = LensRefinement.Calculate(sloped, empty, fields, default);
        var slopeSvg = Render(new SVGDocument { Content = new LensComparison(sloped, shaped), Size = (840, 420) }, "MaskLensSlope");
        Assert.Equal(2, slopeSvg.AsSpan().Count("stroke=\"#25ED76\""));
        float Radius(int eye, int i) => Vector3.Distance(sloped[eye].Outline[i] + shaped[eye][i], sloped[eye].Center);
        double slopeFit = Overlap((eye, i) => Vector3.Distance(sloped[eye].Outline[i], sloped[eye].Center), low, high);
        double slopeRefined = Overlap(Radius, low, high);
        log.WriteLine($"Slope downward fit {slopeFit:F6}, refined {slopeRefined:F6}");
        Assert.True(slopeRefined > .99 * slopeFit);
        for (int eye = 0; eye < 2; eye++)
        {
            Vector3 Rim(int i) => sloped[eye].Outline[i] + shaped[eye][i];
            var bottom = Enumerable.Range(n / 4, n / 2).Select(Rim).MinBy(p => p.Y);
            Assert.True(Math.Abs(bottom.X) <= Math.Abs(sloped[eye].Center.X) + 4);
            Assert.True(Rim(n * 3 / 8).Y > bottom.Y + 3);
            for (int i = n / 4; i <= 3 * n / 4; i++)
                Assert.InRange(Radius(eye, i), 0, sloped[eye].Limits.Hard[i] + .001f);
        }

        var preview = new LensComparison(pair, delta);
        var svg = Render(new SVGDocument { Content = preview, Size = (840, 420) }, "MaskLensComparison");
        Assert.Equal(2, svg.AsSpan().Count("stroke=\"#25ED76\""));
        var comb = Render(new SVGDocument { Content = new LensComparison(pair, delta, true), Size = (840, 860) }, "MaskLensComb");
        Assert.Equal(4, comb.AsSpan().Count("stroke=\"#FFCE62\""));
        // Matching just the two bottom radii used to copy the dent. Check
        // the inward curvature across the entire under-eye sweep instead.
        static float Dent(Vector3[] edge) => Enumerable.Range(164, 49)
            .Max(i => LensRefinement.CombTip(edge, i).Y - edge[i].Y);
        float initialDent = Dent(pair[1].Outline);
        Assert.True(initialDent > 3);
        for (int eye = 0; eye < 2; eye++)
        {
            var finished = Enumerable.Range(0, n).Select(i => At(eye, i)).ToArray();
            Assert.True(Dent(finished) < .5f * initialDent);
            for (int i = 0; i < n; i++)
            {
                if (i >= n / 8 && i <= 3 * n / 8) Assert.InRange(Difference(i), 0, .001f);
                if (i >= n / 4 && i <= 3 * n / 4)
                    Assert.True(Vector3.Dot(pair[eye].Outline[i] - pair[eye].Center, delta[eye][i]) <= .001f);
                Assert.InRange(Vector3.Distance(At(eye, i), pair[eye].Center), 0, pair[eye].Limits.Hard[i] + .001f);
            }
        }
        Assert.InRange(delta[1][3 * n / 4].Length(), 0, .1f);
        Assert.True(mirrored < original);
        Assert.True(refined > mirrored + .75 * (original - mirrored));
        // A deeper opposite pupil makes its angular opening smaller. The
        // same bridge can then move toward the master without clipping stereo.
        var deeper = LensRefinement.Calculate(pair, empty, [fields[0] with { Relief = 20 }, fields[1]], default);
        Assert.True(deeper[1][3 * n / 4].Length() > delta[1][3 * n / 4].Length() + .5f);
        // A brow triangle close to one rim must prevent outward movement.
        int peak = Enumerable.Range(3 * n / 4, n / 4).MaxBy(i =>
            Vector3.Dot(delta[0][i], pair[0].Outline[i] - pair[0].Center));
        var point = pair[0].Outline[peak] - 1.5f * Vector3.UnitZ;
        face.Nodes[0] = new(point - Vector3.UnitX, default, 1, 1, 0, 0);
        face.Nodes[1] = new(point + Vector3.UnitX, default, 1, 1, 0, 0);
        face.Nodes[2] = new(point + Vector3.UnitY, default, 1, 1, 0, 0);
        face.Faces.Add(new(0, 1, 2));
        var profile = new SurfaceProfile(face);
        var clear = pair[0] with
        {
            Center = pair[1].Center, Outline = pair[0].Outline.Select(p => new Vector3(-p.X, p.Y, p.Z)).ToArray()
        };
        var constrained = LensRefinement.Calculate([pair[0], clear], profile, fields, default);
        Assert.True(Vector3.Dot(constrained[0][peak], pair[0].Outline[peak] - pair[0].Center) <= .001f);
        for (int i = 3 * n / 4; i < n; i++)
        {
            if (Vector3.Dot(constrained[0][i], pair[0].Outline[i] - pair[0].Center) <= .001f) continue;
            for (int j = 0; j <= 10; j++)
                Assert.Null(profile.Closest(pair[0].Outline[i] + j * .1f * constrained[0][i], 1.999f));
        }
    }

    private sealed class LensComparison(MaskLenses.Lens[] pair, Vector3[][] delta, bool comb = false) : View
    {
        protected override void RenderCore(Xui.Core.Canvas.IContext ctx)
        {
            ctx.SetFill(new Xui.Core.Canvas.Color(0x0F1E2EFF));
            ctx.FillRect(Frame);
            for (int pass = 0; pass <= 1; pass++)
            for (int eye = 0; eye < 2; eye++)
            {
                var rim = pair[eye].Outline.Select((p, i) => p + pass * delta[eye][i]).ToArray();
                Xui.Core.Math2D.Point At(Vector3 p) => new(420 + 5.6f * p.X, 215 + (comb ? pass * 430 : 0) - 5.6f * p.Y);
                if (comb)
                {
                    ctx.BeginPath();
                    for (int i = 0; i < rim.Length; i += 4)
                    {
                        ctx.MoveTo(At(rim[i]));
                        ctx.LineTo(At(LensRefinement.CombTip(rim, i)));
                    }
                    ctx.SetStroke(new Xui.Core.Canvas.Color(0xFFCE62FF));
                    ctx.LineWidth = 1;
                    ctx.Stroke();
                }
                ctx.BeginPath();
                for (int i = 0; i < rim.Length; i++)
                {
                    var point = At(rim[i]);
                    if (i == 0) ctx.MoveTo(point); else ctx.LineTo(point);
                }
                ctx.ClosePath();
                ctx.SetStroke(new Xui.Core.Canvas.Color(pass == 0 ? 0xFFA859FFu : 0x25ED76FFu));
                ctx.LineWidth = !comb && pass == 0 ? 5 : 2;
                ctx.Stroke();
            }
        }
    }

    private sealed class BrowPreview(float[][] pair) : View
    {
        protected override void RenderCore(Xui.Core.Canvas.IContext ctx)
        {
            ctx.SetFill(new Xui.Core.Canvas.Color(0x0F1E2EFF));
            ctx.FillRect(new(0, 0, 840, 240));
            for (int eye = 0; eye < 2; eye++)
            {
                var rim = pair[eye];
                int sign = eye == 0 ? -1 : 1;
                ctx.BeginPath();
                for (int i = -rim.Length / 4 - 8; i <= rim.Length / 4; i++)
                {
                    float r = rim[(i + rim.Length) % rim.Length];
                    var (x, y) = MathF.SinCos(i * MathF.Tau / rim.Length);
                    var p = new Xui.Core.Math2D.Point(420 + sign * 6 * (32 + x * r), 208 - 6 * y * r);
                    if (i == -rim.Length / 4 - 8) ctx.MoveTo(p); else ctx.LineTo(p);
                }
                ctx.SetStroke(new Xui.Core.Canvas.Color(0x25ED76FF));
                ctx.LineWidth = 3;
                ctx.Stroke();
            }
        }
    }

    [Fact]
    public void LensBaseFitNeverSharesBrowOrNoseConstraints()
    {
        var hard = Enumerable.Repeat(30f, MaskLenses.Steps).ToArray();
        var other = (float[])hard.Clone();
        other[330] = 17;
        Array.Fill(other, 19, 224, 31);
        var hits = new Vector3?[hard.Length];
        MaskLenses.Bounds[] eyes = [new(hard, hits, new(-32, 14), 32), new(other, hits, new(-32, 16), 32)];
        var pair = MaskLenses.Fit(eyes, MaskLenses.Stiffness.Default);
        Assert.True(pair[0][240] > pair[1][240] + 5);
        Assert.True(pair[0][330] > pair[1][330] + 1);
        for (int eye = 0; eye < 2; eye++)
            Assert.Equal(MaskLenses.Fit([eyes[eye]], MaskLenses.Stiffness.Default)[0], pair[eye]);
        for (int i = 0; i < MaskLenses.Steps; i++)
        {
            for (int eye = 0; eye < 2; eye++)
                Assert.InRange(pair[eye][i], 0, eyes[eye].Fit[i] + .001f);
        }
    }

    [Fact]
    public void LensBrowFollowsContactHeightRoundsTheTempleAndFallsBackOnSparseHits()
    {
        const int n = MaskLenses.Steps;
        var hard = Enumerable.Repeat(50f, n).ToArray();
        var hits = new Vector3?[n];
        var dip = new Vector2(-33, 17);
        MaskLenses.Bounds Guide(float height, int count)
        {
            var points = Enumerable.Range(0, count).Select(i =>
                new LensProbe.Hit(default, new(-20 + 2 * i, height + .6f * i, 0))).ToArray();
            return new(hard, hits, dip, 33, LensProbe.Fit(points, default, Vector3.UnitX, Vector3.UnitY));
        }

        var fallback = new MaskLenses.Bounds(hard, hits, dip, 33);
        Assert.Equal(fallback.Fit, Guide(10, 3).Fit);
        var arch = Guide(10, 8);
        var raised = Guide(14, 8);
        Assert.InRange(arch.Fit[0], 20, 26);
        Assert.True(raised.Fit[0] > arch.Fit[0]);
        Assert.True(arch.Fit[0] < fallback.Fit[0]);

        Vector2 At(int i)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / n);
            return new Vector2(sin, cos) * arch.Fit[i];
        }
        // A nasal ray used to hit the horizontal extension at y = 11.
        // Its new limit is below the anchor and follows the contact height.
        int inner = n * 3 / 4 + 16;
        Assert.InRange(At(inner).Y, 1, 10.99f);
        Assert.True(raised.Fit[inner] > arch.Fit[inner]);
        var outline = MaskLenses.FitOutline(default, Vector3.UnitX, Vector3.UnitY, arch, MaskLenses.Stiffness.Default);
        Assert.All(Enumerable.Range(0, n), i => Assert.True(outline[i].Length() <= arch.Fit[i] + .001f));
        var crest = Enumerable.Range(0, n / 4).Select(At).MaxBy(p => p.Y);
        Assert.InRange(crest.X, 13.9f, 14.9f);
        Assert.InRange(crest.Y, 26.1f, 26.3f);
        Assert.InRange(At(n / 4 - 1).X, 31.95f, 32);
        for (int i = n / 4; i <= n * 3 / 4; i++)
            Assert.Equal(hard[i], arch.Fit[i]);
    }

    [Fact]
    public void LensBrowStartsAtTheProjectedDipAndRejoinsTheSquircleBeforeFitting()
    {
        const int n = MaskLenses.Steps;
        var empty = new SurfaceProfile(new HeadSurface());
        var dip = new Vector3(0, 15, 17);
        MaskLenses.Bounds Measure(int side, Vector3? anchor) => MaskLenses.MeasureLimits(empty,
            new Vector3(side * 33, 0, 23), side * Vector3.UnitX, Vector3.UnitY, 33, anchor, default);
        var bounds = Measure(1, dip);
        Assert.Equal(new Vector2(-33, 15), bounds.Dip);
        Assert.Equal(bounds.Fit, Measure(-1, dip).Fit);
        Assert.Equal(bounds.Hard, Measure(1, null).Fit);
        Assert.All(bounds.Hits, hit => Assert.Null(hit));
        Assert.Equal(30, bounds.Hard[0], 4);
        Assert.InRange(bounds.Fit[0], 24, 27);
        Assert.True(Measure(1, dip + 3 * Vector3.UnitY).Fit[0] > bounds.Fit[0]);
        // A ray just above the dip has only just left the horizontal handle.
        int inner = n - 67;
        float height = bounds.Fit[inner] * MathF.Cos(inner * MathF.Tau / n);
        Assert.InRange(height, 15, 15.1f);
        for (int i = n / 12; i <= n * 3 / 4; i++) Assert.Equal(bounds.Hard[i], bounds.Fit[i]);

        var edge = MaskLenses.FitOutline(default, Vector3.UnitX, Vector3.UnitY, bounds, MaskLenses.Stiffness.Default);
        Assert.Equal(n, edge.Length);
        for (int i = 0; i < n; i++)
            Assert.InRange(edge[i].Length(), 0, bounds.Fit[i] + .001f);
    }

    [Fact]
    public void LensSplineUsesMeasuredLimitsWithoutChangingDirectHits()
    {
        const int n = MaskLenses.Steps;
        var radii = Enumerable.Repeat(30f, n).ToArray();
        var hits = new Vector3?[n];
        // An isolated brow hit stays at the measured location even when
        // the stiffness setting pulls the fitted outline farther inward.
        radii[0] = 23;
        hits[0] = new Vector3(0, 23, 0);
        var bounds = new MaskLenses.Bounds(radii, hits, new(-33, 6), 33);
        var edge = MaskLenses.FitOutline(default, Vector3.UnitX, Vector3.UnitY, bounds, MaskLenses.Stiffness.Default);
        Assert.Equal(n, edge.Length);
        Assert.Equal(new Vector3(0, 23, 0), Assert.Single(hits, hit => hit.HasValue));
        for (int i = 0; i < n; i++)
        {
            Assert.Equal(i == 0 ? 23f : 30f, radii[i]);
            Assert.InRange(edge[i].Length(), 0, radii[i] + .001f);
        }
    }

    [Fact]
    public void LensMaskBackFacesAreBlackAndCannotCoverTheNearEye()
    {
        var raster = new SurfaceRaster();
        var pixels = Enumerable.Repeat((byte)96, 8 * 8 * 4).ToArray();
        var skin = new float[64];
        var depth = new float[64];
        const int eye = 2 * 8 + 2, exposed = eye + 1;
        skin[eye] = 3;
        Vector3[] points = [new(0, 0, 2), new(8, 0, 2), new(0, 8, 2)];
        void Draw(int b, int c) => raster.DrawSurface(points, [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
            [new(0, b, c)], Matrix4x4.Identity, p => p, 8, 8, pixels, depth, new(210, 150, 100), .65f, skin);
        Draw(1, 2);
        Assert.Equal(96, pixels[eye * 4]);
        Assert.Equal(0, depth[eye]);
        Assert.Equal(2, depth[exposed]);
        Assert.All(pixels[(exposed * 4)..(exposed * 4 + 3)], channel => Assert.Equal(0, channel));
        Draw(2, 1);
        Assert.True(pixels[eye * 4 + 2] > 150);
    }

    [Fact]
    public void LensGlassCompositesOnceAndPreservesOpaqueDepth()
    {
        var raster = new SurfaceRaster();
        var pixels = new byte[8 * 8 * 4];
        float[] depth = new float[8 * 8];
        depth[1] = 3;
        var before = depth.ToArray();
        Vector3[] points = [new(0, 0, 2), new(8, 0, 2), new(0, 8, 2)];
        raster.DrawGlass(points, [new(0, 1, 2), new(2, 1, 0)], [], p => p, 8, 8, pixels, depth);
        Assert.Equal(before, depth);
        Assert.Equal(0, pixels[4]);
        Assert.Equal(54, pixels[(2 * 8 + 2) * 4]);
        Assert.Equal(0, pixels[(7 * 8 + 7) * 4]);
    }

    [Fact]
    public async Task LensLoftJoinsBothFittedOpeningsWithContinuousSeats()
    {
        Assert.Equal(1, LensLoft.Gap(1, 10));
        Assert.Equal(2, LensLoft.Gap(2, 10));
        Assert.Equal(1.5f, LensLoft.Gap(10, 1));
        Assert.Equal(2, LensLoft.Gap(10, 2));
        Assert.Equal(5, LensLoft.Gap(10, 10));
        var back = LensLoft.Departure(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, new(5, 0, -.2f), 1);
        Assert.True(back.Z >= 1);
        foreach (var (degrees, expected) in new[] { (45, 1f), (60, 1f), (75, .84375f), (90, .5f),
                     (105, .15625f), (120, 0f), (150, 0f) })
        {
            float angle = degrees * MathF.PI / 180;
            var straight = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * 5;
            float weight = LensLoft.Extrusion(Vector3.UnitX, straight);
            Assert.Equal(expected, weight, 5);
            var step = LensLoft.EndStrip(straight, Vector3.UnitZ, weight, 2);
            Assert.InRange(Math.Abs(float.Lerp(5, 2, expected) - step.Length()), 0, .0001f);
            if (degrees <= 60) Assert.InRange(Vector3.Distance(step, 2 * Vector3.UnitZ), 0, .001f);
            if (degrees >= 120) Assert.InRange(Vector3.Distance(step, straight), 0, .001f);
        }
        var plan = MaskContours.Build(HeadFit.Phantom.Create());
        var scan = new MaskFitting(plan, default);
        var fitted = await scan.Start();
        // Keep the seat and fillet covered independently of the four-row preview.
        var loft = new LensLoft(fitted, plan, scan.Lenses.Plane, scan.Rims, default);
        var points = loft.Points;
        Assert.Equal(loft.Faces.Count, loft.Outlines.Count);
        Assert.Equal(2, loft.Seats.Count);
        var boundary = new HashSet<(Vector3, Vector3)>();
        void Edge(Vector3 a, Vector3 b)
        {
            if (!boundary.Remove((b, a))) Assert.True(boundary.Add((a, b)));
        }
        foreach (var (a, b, c) in loft.Faces)
        {
            Assert.True(Vector3.Cross(points[b] - points[a], points[c] - points[a]).LengthSquared() > 1e-12f);
            Edge(points[a], points[b]);
            Edge(points[b], points[c]);
            Edge(points[c], points[a]);
        }
        for (int eye = 0; eye < 2; eye++)
        {
            int side = eye == 0 ? -1 : 1;
            var loop = fitted.Openings[side];
            for (int i = 0; i < loop.Count; i++)
            {
                int index = loop[i].Rim;
                var a = loft.Mask.Points[index];
                int root = loft.Returns[eye].Start.Value - LensLoft.Fillet * loop.Count;
                Assert.Equal(loft.Mask.Normals[index], loft.Normals[root + i]);
                var b = loft.Mask.Points[loop[(i + 1) % loop.Count].Rim];
                Assert.InRange(Vector3.Distance(a, fitted.Points[index]), .001f, 2.501f);
                Assert.True(boundary.Remove(side > 0 ? (a, b) : (b, a)));
            }
            var seat = loft.Seats[eye];
            const int n = MaskLenses.Steps;
            var lens = scan.Rims[eye];
            // Sample the loft after the rounded seam, including the
            // departure ring. Compare against both independent sheets.
            var band = loft.Mask.Points;
            var span = loft.Returns[eye];
            // The inner brow used to kink by over 80 degrees in one
            // step between the fillet and the first wall row.
            for (int i = MaskBands.BrowRow; i <= MaskBands.BrowRow + 7; i++)
            {
                var turn = points[span.Start.Value + i];
                var before = points[span.Start.Value - loop.Count + i];
                var after = points[span.Start.Value + loop.Count + 3 * i];
                Assert.True(Vector3.Dot(Vector3.Normalize(turn - before), Vector3.Normalize(after - turn)) >
                    MathF.Cos(20 * MathF.PI / 180));
            }
            // From the brow through the temple to the cheek each
            // primary section lies in a plane through the gaze ray.
            for (int i = MaskBands.CheekRow; i <= MaskBands.BrowRow; i++)
            {
                var turn = points[span.Start.Value + i];
                var radial = turn - lens.Center;
                var normal = Vector3.Normalize(Vector3.Cross(scan.Lenses.Plane.Normal, radial));
                for (int j = 0; j < LensLoft.Rows - 1; j++)
                {
                    var p = points[span.Start.Value + loop.Count + 3 * (j * loop.Count + i)];
                    Assert.InRange(Math.Abs(Vector3.Dot(p - lens.Center, normal)), 0, .001f);
                }
            }
            foreach (var point in points[span])
            {
                float pink = float.MaxValue;
                for (int k = 0; k < loop.Count; k++)
                {
                    var r = fitted.Points[loop[k].Rim];
                    var e = fitted.Points[loop[(k + 1) % loop.Count].Rim] - r;
                    var closest = r + e * Math.Clamp(Vector3.Dot(point - r, e) / e.LengthSquared(), 0, 1);
                    pink = Math.Min(pink, Vector3.Distance(point, closest));
                }
                float green = lens.Outline.Min(q => Vector3.Distance(point, q));
                float expected = LensLoft.Gap(pink, green);
                if (plan.Profile.Closest(point, 5) is { } skin)
                    Assert.True(Vector3.Distance(point, skin) >= Math.Max(1, expected - .35f));
                foreach (var (a, b, c, d) in loft.Mask.Quads)
                {
                    var first = SurfaceProfile.ClosestOnTriangle(point, band[a], band[b], band[c]);
                    var second = SurfaceProfile.ClosestOnTriangle(point, band[c], band[d], band[a]);
                    Assert.True(Vector3.Distance(point, first) >= 1 && Vector3.Distance(point, second) >= 1);
                }
            }
            var rim = lens.Outline.ToHashSet();
            for (int j = 0; j < n; j++)
            {
                var a = points[seat.LoftEnd + j];
                Assert.True(rim.Remove(a));
                var front = points[seat.WallEnd + j];
                Assert.Equal(a, points[seat.WallStart + j]);
                Assert.Equal(front, points[seat.LipStart + j]);
                var wall = loft.Normals[seat.WallStart + j];
                var plane = scan.Lenses.Plane.Normal;
                Assert.Equal(wall, loft.Normals[seat.WallEnd + j]);
                Assert.InRange(Math.Abs(Vector3.Dot(wall, plane)), 0, .00001f);
                Assert.True(Vector3.Dot(wall, a - lens.Center) > 0);
                Assert.Equal(plane, loft.Normals[seat.LipStart + j]);
                Assert.Equal(plane, loft.Normals[seat.LipEnd + j]);
                Assert.InRange(Vector3.Distance(front - a, scan.Lenses.Plane.Normal * 2), 0, .001f);
                var lip = points[seat.LipEnd + j];
                Assert.InRange(Vector3.Distance(front, lip), .499f, 2.001f);
                Assert.True(Vector3.Dot(lip - front, lens.Center - a) > 0);
                var next = points[seat.LipEnd + (j + 1) % n];
                Assert.True(boundary.Remove(side > 0 ? (next, lip) : (lip, next)));
            }
        }
        CheckLoftCrossings(loft);
        Assert.Empty(boundary);

        // In oblique light both corners of the retaining lip are visible.
        var temple = scan.Rims[0].Outline[MaskLenses.Steps / 4];
        var detail = Matrix4x4.CreateTranslation(-temple) * Matrix4x4.CreateRotationY(.8f) *
            Matrix4x4.CreateScale(.08f, .08f, -.001f);
        var viewer = new MaskReview(new SoftwareImagePipeline().CreateImage(), plan);
        viewer.Reveal(scan, detail);
        viewer.Show(mesh: fitted, face: MaskReview.FaceDisplay.Overlay, cover: scan.Cover);
        viewer.ShowOptics(new MaskOptics(scan.Lenses, scan.Rims, loft));
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 320, 320), Content = viewer };
        var doc = new SVGDocument { Content = window.RootView, Size = (320, 320), FontUris = Xui.Core.Fonts.Inter.URIs };
        Render(doc, "MaskSeatLit");
        var pixels = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "MaskSeatLit.png"), out int width, out _);
        int Level(int x) => pixels[4 * (160 * width + x)];
        // The back corner is centered. The front corner projects about
        // 18 pixels to its right. Check for a step, not a shaded ramp.
        Assert.Contains(Enumerable.Range(157, 7), x => Level(x) - Level(x + 1) >= 2);
        Assert.Contains(Enumerable.Range(175, 7), x => Level(x + 1) - Level(x) >= .05f * Level(x));
        Assert.Equal(Level(181), Level(194));

        var finished = Assert.IsType<LensLoft>(scan.Loft);
        viewer.ShowOptics(new MaskOptics(scan.Lenses, scan.Rims, finished));
        viewer.Advance(.1f, Matrix4x4.CreateScale(.011f, .011f, -.001f));
        Render(doc, "MaskLoftAngles");
        viewer.Advance(.1f, Matrix4x4.CreateRotationY(.75f) * Matrix4x4.CreateScale(.011f, .011f, -.001f));
        Render(doc, "MaskLoftTurn");
        var turnPixels = Read("MaskLoftTurn");
        int blue = 0, white = 0;
        for (int i = 0; i < turnPixels.Length; i += 4)
        {
            if (turnPixels[i + 2] > 175 && turnPixels[i + 1] < 100 && turnPixels[i] < 110) blue++;
            if (turnPixels[i] > 225 && turnPixels[i + 1] > 225 && turnPixels[i + 2] > 225) white++;
        }
        Assert.True(blue > 15 && white > 120, $"Assembly strip has {blue} blue and {white} white pixels.");
        CheckLoftClearance(finished);
        Assert.NotSame(fitted, finished.Mask);
        Assert.Empty(finished.Seats);
        Assert.Empty(finished.Returns);
        Assert.Equal(2, finished.Grids.Count);
        Assert.Equal(finished.Grids.Sum(g => 2 * (1 + g.Rows) * g.Rim.Length), finished.Faces.Count);
        Assert.Equal(finished.Faces.Count, finished.Outlines.Count);
        for (int eye = 0; eye < 2; eye++)
        {
            var grid = finished.Grids[eye];
            var root = fitted.Openings[2 * eye - 1].Select(pair => fitted.Points[pair.Rim]).ToArray();
            int n = root.Length;
            Assert.Equal(n, grid.Rim.Distinct().Count());
            Assert.Equal(n, grid.Rim.Length);
            Assert.All(grid.Rim, p => Assert.Contains(p, scan.Rims[eye].Outline));
            var length = root.Zip(grid.Rim, Vector3.Distance).ToArray();
            int k = Array.IndexOf(length, length.Max());
            float Width(Vector3[] ring) => Vector3.Distance(ring[k], ring[(k + 1) % n]) +
                Vector3.Distance(ring[k], ring[(k + n - 1) % n]);
            float columnWidth = (Width(root) + Width(grid.Rim)) / 4;
            Assert.Equal(4, grid.Rows);
            float skew = 0;
            for (int i = 0; i < n; i++)
            {
                var axis = Vector3.Normalize(grid.Rim[i] - root[i]);
                foreach (int j in new[] { (i + 1) % n, (i + n - 1) % n })
                {
                    skew += Math.Abs(Vector3.Dot(axis, Vector3.Normalize(root[j] - root[i])));
                    skew += Math.Abs(Vector3.Dot(axis, Vector3.Normalize(grid.Rim[j] - grid.Rim[i])));
                }
            }
            skew /= 4 * n;
            log.WriteLine($"Eye {eye} has {n} columns, {grid.Rows} rows, longest span {length[k]:F2} mm, " +
                $"local width {columnWidth:F2} mm and mean absolute corner cosine {skew:F3}.");
            Assert.InRange(skew, 0, .4f);
            var loop = fitted.Openings[2 * eye - 1];
            int displaced = 0, mobile = 0, fixedTurns = 0;
            int templeIndex = Array.IndexOf(root, root.MaxBy(p => (2 * eye - 1) * p.X));
            for (int i = 0; i < n; i++)
            {
                int start = grid.Start + i, edge = loop[i].Rim;
                var join = finished.Points[start];
                int column = grid.LoftStart + i;
                var departure = finished.Points[column];
                float bandWidth = Vector3.Distance(join, departure);
                var maskRay = fitted.Points[loop[i].Band] - root[i];
                var loftRay = grid.Rim[i] - root[i];
                var weight = LensLoft.Extrusion(maskRay, loftRay);
                Assert.Equal(weight, finished.MaskWeights[edge]);
                Assert.Equal(weight, finished.LoftWeights[start]);
                Assert.Equal(weight, finished.LoftWeights[column]);
                Assert.Equal(-1, finished.LoftWeights[column + n]);
                Assert.Equal(-1, finished.LoftWeights[column + 2 * n]);
                int glass = column + grid.Rows * n;
                float lensWeight = finished.LoftWeights[glass];
                Assert.InRange(lensWeight, 0, 1);
                Assert.Equal(lensWeight, finished.LoftWeights[glass - n]);
                if (i == templeIndex) Assert.Equal(0, lensWeight);
                if (weight == 1)
                {
                    fixedTurns++;
                    Assert.InRange(bandWidth, 1.999f, 2.01f);
                    Assert.InRange(Vector3.Distance(Vector3.Normalize(departure - root[i]), fitted.Normals[edge]), 0, .01f);
                }
                else if (Vector3.Cross(departure - root[i], Vector3.Normalize(loftRay)).Length() > .05f) mobile++;
                if (i == templeIndex) Assert.Equal(0, weight);
                Assert.Null(plan.Profile.Closest(departure, .999f));
                Assert.Equal(root[i], join);
                Assert.Equal(finished.Mask.Points[edge], join);
                Assert.Equal(finished.Mask.Normals[edge], finished.Normals[start]);
                Assert.Equal(grid.Rim[i], finished.Points[column + grid.Rows * n]);
                var axis = Vector3.Normalize(grid.Rim[i] - departure);
                for (int row = 1; row <= grid.Rows; row++)
                {
                    int index = column + row * n;
                    var point = finished.Points[index];
                    Assert.True(Vector3.Dot(point - finished.Points[index - n], axis) > 0,
                        $"Reversed column {i}, row {row} in eye {eye}");
                    if (row == grid.Rows) continue;
                    var straight = Vector3.Lerp(departure, grid.Rim[i], row / (float)grid.Rows);
                    if (Vector3.Distance(point, straight) > .1f) displaced++;
                    Assert.Null(plan.Profile.Closest(point, .999f));
                }
            }
            Assert.True(mobile > n / 3);
            Assert.True(fixedTurns > 0);
            Assert.True(displaced > n);
        }
        CheckLoftCrossings(finished);
        viewer.Inspect();
        foreach (var phone in new[] { ScreenGuide.ProMax, ScreenGuide.Pro })
        {
            var housing = new HeadsetShell(viewer.Optics!, new ScreenGuide(scan.Lenses.Plane, phone), plan, scan.Cover!);
            var body = housing.Body;
            CheckClosedHousing(housing, scan);
            int suggested = scan.Cover!.SuggestedDistance(scan.Lenses.Plane);
            Assert.InRange(suggested, 5, 45);
            var shorter = new HeadsetShell(viewer.Optics!, new ScreenGuide(scan.Lenses.Plane, phone, suggested), plan, scan.Cover);
            CheckClosedHousing(shorter, scan, suggested);
            CheckLoftCrossings(finished, shorter.Body);
            viewer.SelectScreen(phone, true);
            Assert.NotNull(viewer.Shell);
            Render(doc, "MaskShell" + phone.LongPixels);
            CheckLoftCrossings(finished, body);
            CheckRecess(housing, scan.Lenses.Plane, finished.Mask);
        }
        viewer.SelectScreen(ScreenGuide.ProMax, true);
        Touch(TouchPhase.Start, 45, 125);
        Touch(TouchPhase.Move, 150, 178);
        Touch(TouchPhase.End, 150, 178);
        Render(doc, "MaskShellTurn");
        AssertGraphite("MaskShellTurn");
        Touch(TouchPhase.Start, 150, 178);
        Touch(TouchPhase.Move, 45, 4);
        Render(doc, "MaskShellNose");
        AssertGraphite("MaskShellNose");
        Touch(TouchPhase.Move, 210, 78);
        Render(doc, "MaskShellBelow");
        Touch(TouchPhase.Move, 277, 170);
        Render(doc, "MaskShellRear");
        Touch(TouchPhase.Move, 45, 125);
        Touch(TouchPhase.End, 45, 125);
        viewer.SelectScreen(null);
        void Touch(TouchPhase phase, int x, int y, int id = 1)
        {
            var touch = new TouchEventRef([new Touch { Index = id, Phase = phase, Position = new(x, y) }]);
            window.OnTouch(ref touch);
        }
        Touch(TouchPhase.Start, 155, 160);
        Touch(TouchPhase.Start, 195, 160, 2);
        Touch(TouchPhase.Move, 235, 160, 2);
        Touch(TouchPhase.End, 235, 160, 2);
        Touch(TouchPhase.Move, 194, 235);
        Touch(TouchPhase.End, 194, 235);
        Assert.Equal(2, (double)viewer.Zoom);
        viewer.ShowLoftEdges = false;
        var shaded = Render(doc, "MaskLoftBrow");
        AssertGraphite("MaskLoftBrow");
        viewer.ShowLoftEdges = true;
        Assert.NotEqual(shaded, Render(doc, "MaskLoftWire"));
        byte[] Read(string name) => PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, name + ".png"), out _, out _);
        var plain = Read("MaskLoftBrow");
        var wire = Read("MaskLoftWire");
        int brightened = 0;
        for (int i = 0; i < wire.Length; i += 4)
            if (wire[i] > plain[i] + 30 && wire[i + 1] > plain[i + 1] + 30 && wire[i + 2] > plain[i + 2] + 30)
                brightened++;
        Assert.True(brightened > 500);
        Touch(TouchPhase.Start, 20, 200);
        Touch(TouchPhase.Move, 238, 120);
        Touch(TouchPhase.End, 238, 120);
        Render(doc, "MaskLoftInside");
        var inside = Read("MaskLoftInside");
        Assert.Contains(Enumerable.Range(0, inside.Length / 4),
            i => inside[i * 4 + 2] > 170 && inside[i * 4 + 1] < 100 && inside[i * 4] < 110);
    }

    [Fact]
    public async Task LensLoftMarksOnlyTheNoseBeyondTheScreenAllowance()
    {
        var scan = new MaskFitting(MaskContours.Build(HeadFit.Phantom.Create()), default);
        var stages = new MaskStages(new SoftwareImagePipeline().CreateImage(), scan, () => { }, null, () => { });
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform())
            .AddSingleton<Xui.Core.DI.IDeviceInfo>(new TestDeviceInfo()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 750),
            Content = new Xui.ToolKit.UI.Design.DesignSystemView(stages) };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 750), FontUris = Xui.Core.Fonts.Inter.URIs };
        stages.Advance(3, null);
        var next = Assert.IsType<MaskFooter>(stages[1][0]);
        next.Clicked!();
        var fitted = await stages.Pending!;
        for (int i = 0; i < 30 && stages.Pending != null; i++) stages.Advance(.1f, null);
        var viewer = Assert.IsType<MaskReview>(stages[0]);
        var patch = Assert.IsType<NoseCover>(viewer.Cover);
        var plane = scan.Lenses.Plane;
        Assert.Same(patch, patch.ForDisplay(fitted, plane));

        // Extend just the synthetic tip, preserving the shared mask seam.
        float Depth(Vector3 p) => Vector3.Dot(p - plane.Origin, plane.Normal);
        float shift = 53 - Depth(patch.Points[patch.Center[^1]]);
        foreach (var (side, columns) in patch.Columns)
        for (int j = side < 0 ? 0 : 1; j < 4; j++)
        {
            var col = columns[j];
            for (int k = 1; k < col.Length; k++)
                patch.Points[col[k]] += shift * (1 - j / 4f) * k / (col.Length - 1) * plane.Normal;
        }
        next.Clicked!();
        var limited = Assert.IsType<NoseCover>(viewer.Cover);
        Assert.True(limited.Shortfall > 3);
        Assert.Equal(55, patch.SuggestedDistance(plane));
        Assert.Equal(53, Depth(patch.Points[patch.Center[^1]]), 3);
        for (int i = 0; i < limited.Points.Length; i++)
        {
            Assert.Equal(Math.Min(49, Depth(patch.Points[i])), Depth(limited.Points[i]), 3);
            Assert.InRange(Vector2.Distance(plane.Project(patch.Points[i]), plane.Project(limited.Points[i])), 0, .001f);
        }
        Assert.Contains("more screen clearance", Render(doc, "MaskAssemblyLimit"));
        next.Clicked!();
        Assert.Contains("more screen clearance", Render(doc, "MaskShellLimit"));
        var shell = Assert.IsType<HeadsetShell>(viewer.Shell);
        CheckLoftCrossings(scan.Loft!, shell.Body);
        var toggle = (Xui.ToolKit.UI.Widgets.Button)stages[1][0][2];
        toggle.Clicked!();
        toggle.Clicked!();
        Render(doc, "MaskTipLimit");
        toggle.Clicked!();
        var pixels = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "MaskTipLimit.png"), out int width, out _);
        Assert.Contains(Enumerable.Range(0, width * 390),
            i => pixels[i * 4] > 220 && pixels[i * 4 + 1] < 60 && pixels[i * 4 + 2] < 60);
        void Choose(int i) => ((Xui.ToolKit.UI.Widgets.Button)stages[1][1][i]).Clicked!();
        Choose(1);
        Assert.Equal(55, viewer.Screen!.Distance);
        Assert.Same(patch, viewer.Cover);
        Assert.DoesNotContain("more screen clearance", Render(doc, "MaskNoseFit"));
        CheckLoftCrossings(scan.Loft!, viewer.Shell!.Body);
        Choose(0);
        Assert.True(viewer.Cover!.Shortfall > 3);
        Choose(1);
        next.Clicked!();
        Assert.True(viewer.Finished);
        Assert.Contains("Finished headset", Render(doc, "HeadsetFinished"));
        foreach (var phase in new[] { TouchPhase.Start, TouchPhase.Move, TouchPhase.End })
        {
            var touch = new TouchEventRef([new Touch { Index = 1, Phase = phase,
                Position = phase == TouchPhase.Start ? new(80, 120) : new(172, 180) }]);
            window.OnTouch(ref touch);
        }
        Render(doc, "HeadsetFinishedTurn");
        var finish = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "HeadsetFinishedTurn.png"), out width, out _);
        Assert.DoesNotContain(Enumerable.Range(0, width * 390), i =>
            finish[4 * i] > 210 || finish[4 * i + 1] > 210 || finish[4 * i + 2] > 210);
    }

    private static void CheckRecess(HeadsetShell shell, LensPlane plane, TempleMesh mask)
    {
        var p = shell.Body.Points;
        var bevel = shell.Body.Faces[shell.Bevels[1]];
        // On the positive half the first edge runs from the cover to
        // the wider shoulder, then the box continues towards the phone.
        var start = bevel[0];
        var step = p[start.B] - p[start.A];
        Assert.Equal(2, step.Length(), 3);
        Assert.True(Vector3.Dot(step, plane.Up) > 1.5f);
        Assert.True(Vector3.Dot(step, plane.Normal) > 0);
        var shoulder = bevel.Where((_, i) => i % 2 == 0).Select(t => p[t.B]).ToArray();
        float width = shoulder.Max(v => plane.Project(v).X);
        var upper = shoulder.Where(v => plane.Project(v).Y >= 0).ToArray();
        var crown = upper.MinBy(v => Math.Abs(plane.Project(v).X - .4f * width));
        Assert.InRange(Vector3.Dot(p[start.B] - crown, plane.Normal), 1.5f, 6);
        for (int i = 1; i < upper.Length; i++)
            Assert.True(Vector3.Dot(upper[i - 1] - upper[i], plane.Normal) > 0);
        // Follow the rolled edge from the fitted crown to the wall.
        // Every intermediate ring lies on the same 6 x 3 mm ellipse,
        // with only the final ring split for a sharp shading transition.
        var roll = shell.Body.Faces[shell.Rolls[1]];
        int stride = 2 * (mask.Perimeter[1].Count - 1);
        var origin = p[roll[0].A];
        var normal = Vector3.Normalize(mask.Normals[mask.Perimeter[1][^1]]);
        var outward = Vector3.Normalize(Vector3.Cross(normal, plane.Across));
        Assert.All(shell.Normals, n => Assert.True(float.IsFinite(n.LengthSquared())));
        for (int i = 0; i < roll.Count; i += stride)
        {
            var point = p[roll[i].B];
            float x = Vector3.Dot(point - origin, outward) / 3;
            float y = Vector3.Dot(point - origin, normal) / 1.5f - 1;
            Assert.Equal(1, x * x + y * y, 4);
            if (i + stride < roll.Count)
                Assert.Equal(2, shell.Points.Count(v => v == point));
        }
        var join = p[roll[^stride].B];
        var center = origin + 1.5f * normal;
        var wall = p[start.A] - center;
        Assert.True(Vector3.Dot(join - center, normal) > 0);
        Assert.Equal(0, Vector3.Dot(Vector3.Cross(join - center, Vector3.Normalize(wall)), plane.Across), 3);
        Assert.True(NormalSpread(join) > .2f);
        Assert.True(NormalSpread(p[bevel[0].A]) > .2f);
        Assert.True(NormalSpread(p[bevel[0].B]) > .2f);
        float NormalSpread(Vector3 point)
        {
            var normals = shell.Normals.Where((_, i) => shell.Points[i] == point).ToArray();
            Assert.True(normals.Length >= 2);
            return normals.Max(n => Vector3.Distance(n, normals[0]));
        }

        var temple = shoulder.MaxBy(v => plane.Project(v).X);
        Assert.Equal(28, Vector3.Dot(p[start.B] - temple, plane.Normal), 3);
    }

    private static void CheckClosedHousing(HeadsetShell shell, MaskFitting scan, int distance = 50)
    {
        var plane = scan.Lenses.Plane;
        float Depth(Vector3 p) => Vector3.Dot(p - plane.Origin, plane.Normal);
        var body = shell.Body;
        body.Verify();
        Assert.Equal(-2, body.Points.Count - body.Faces.Count / 2);
        var patch = Assert.IsType<NoseCover>(scan.Cover).ForDisplay(scan.Loft!.Mask, plane, distance);
        Assert.All(patch.Points, p => Assert.Contains(p, body.Points));
        Assert.All(patch.Points, p => Assert.True(Depth(p) <= distance - .9999f));
        Assert.All(body.Points, p => Assert.True(Depth(p) <= distance + .0001f));
        var frame = body.Faces.Where(t => new[] { t.A, t.B, t.C }.All(i => Math.Abs(Depth(body.Points[i]) - distance) < .0001f)).ToArray();
        Assert.True(frame.Length > 200);
        foreach (var (a,b,c) in frame)
            Assert.True(Vector3.Dot(plane.Normal, Vector3.Cross(body.Points[b] - body.Points[a], body.Points[c] - body.Points[a])) > 0, $"Frame reversal {plane.Project(body.Points[a])} {plane.Project(body.Points[b])} {plane.Project(body.Points[c])}");
    }

    private static void CheckLoftClearance(LensLoft loft)
    {
        var p = loft.Mask.Points;
        var q = loft.Points;
        // The first strip shares the contact edge. Test the return starting
        // at its far edge, including the interiors of the rendered triangles.
        foreach (var grid in loft.Grids)
        {
            int n = grid.Rim.Length;
            int end = grid.LoftStart + (grid.Rows + 1) * n;
            foreach (var (i, j, k) in loft.Faces)
            {
                if (Math.Min(i, Math.Min(j, k)) < grid.LoftStart || Math.Max(i, Math.Max(j, k)) >= end) continue;
                Check(q[i]);
                Check((q[i] + q[j]) / 2);
                Check((q[j] + q[k]) / 2);
                Check((q[k] + q[i]) / 2);
                Check((q[i] + q[j] + q[k]) / 3);
            }
        }

        void Check(Vector3 point)
        {
            foreach (var (a, b, c, d) in loft.Mask.Quads)
            {
                Assert.True(Vector3.DistanceSquared(point, SurfaceProfile.ClosestOnTriangle(point, p[a], p[b], p[c])) >= .9999f);
                Assert.True(Vector3.DistanceSquared(point, SurfaceProfile.ClosestOnTriangle(point, p[c], p[d], p[a])) >= .9999f);
            }
        }
    }

    // Catch a wall returning through the mask, a neighboring loft span
    // or the lens collar. Disregard touches along shared triangle edges.
    private static void CheckLoftCrossings(LensLoft loft, HeadsetMesh? shell = null)
    {
        var triangles = new List<(Vector3 A, Vector3 B, Vector3 C, Vector3 Min, Vector3 Max)>();
        void Add(Vector3 a, Vector3 b, Vector3 c) =>
            triangles.Add((a, b, c, Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c))));
        if (shell != null)
        {
            foreach (var (a, b, c) in shell.Faces) Add(shell.Points[a], shell.Points[b], shell.Points[c]);
        }
        else
        {
            var p = loft.Points;
            foreach (var (a, b, c) in loft.Faces) Add(p[a], p[b], p[c]);
            p = loft.Mask.Points;
            foreach (var (a, b, c, d) in loft.Mask.Quads)
            {
                Add(p[a], p[b], p[c]);
                Add(p[c], p[d], p[a]);
            }
        }
        triangles.Sort((a, b) => a.Min.X.CompareTo(b.Min.X));
        for (int i = 0; i < triangles.Count; i++)
        {
            var a = triangles[i];
            for (int j = i + 1; j < triangles.Count && triangles[j].Min.X <= a.Max.X; j++)
            {
                var b = triangles[j];
                if (b.Min.Y > a.Max.Y || b.Max.Y < a.Min.Y || b.Min.Z > a.Max.Z || b.Max.Z < a.Min.Z) continue;
                if (Crosses(a.A, a.B, a.C, b.A, b.B, b.C) || Crosses(b.A, b.B, b.C, a.A, a.B, a.C))
                    Assert.Fail($"Loft crossing near {a.A} {a.B} {a.C} and {b.A} {b.B} {b.C}.");
            }
        }

        static bool Crosses(Vector3 a, Vector3 b, Vector3 c, Vector3 x, Vector3 y, Vector3 z)
        {
            var normal = Vector3.Cross(b - a, c - a);
            bool Pierces(Vector3 u, Vector3 v)
            {
                var d = v - u;
                var denom = Vector3.Dot(d, normal);
                if (Math.Abs(denom) < 1e-6f || u == a || u == b || u == c || v == a || v == b || v == c) return false;
                float t = Vector3.Dot(a - u, normal) / denom;
                if (t <= .0001f || t >= .9999f) return false;
                var q = u + t * d;
                float min = .0001f * normal.LengthSquared();
                return Vector3.Dot(Vector3.Cross(b - a, q - a), normal) > min &&
                    Vector3.Dot(Vector3.Cross(c - b, q - b), normal) > min &&
                    Vector3.Dot(Vector3.Cross(a - c, q - c), normal) > min;
            }
            return Pierces(x, y) || Pierces(y, z) || Pierces(z, x);
        }
    }

    private static void CheckOptics(MaskLenses lenses, MaskOptics optics, MaskLenses.Lens[]? rims = null)
    {
        int offset = 0, eye = 0, segments = 0;
        foreach (var lens in rims ?? lenses.Eyes)
        {
            var outline = optics.Loft?.Grids.Count == 2 ? optics.Loft.Grids[eye].Rim.Reverse().ToArray() : lens.Outline;
            eye++;
            segments += outline.Length;
            int count = outline.Length + 1;
            var back = optics.Glass[offset..(offset + count)];
            Assert.Equal(lens.Center, back[0]);
            Assert.Equal(outline, back[1..]);
            for (int i = 0; i < count; i++)
                Assert.InRange(Vector3.Distance(optics.Glass[offset + count + i] - back[i], 2 * lenses.Plane.Normal), 0, .001f);
            offset += 2 * count;
        }
        // Only the two lens solids. No vertices or triangles run back to the mask.
        Assert.Equal(offset, optics.Glass.Length);
        Assert.Equal(2 * segments, optics.Caps.Count);
        Assert.Equal(2 * segments, optics.Edges.Count);
        var edges = new HashSet<(int, int)>();
        foreach (var (a, b, c) in optics.Caps.Concat(optics.Edges))
        {
            Assert.True(edges.Add((a, b)));
            Assert.True(edges.Add((b, c)));
            Assert.True(edges.Add((c, a)));
        }
        Assert.All(edges, e => Assert.Contains((e.Item2, e.Item1), edges));
    }

    // Check both the slider-controlled bend and the total bend from the
    // nasal horizontal to twelve o'clock. Starting 22.5° above horizontal
    // cuts through the free join and misses its peak near the dip.
    private static float BrowBend(MaskLenses.Lens lens, bool includeJoin = false)
    {
        var dip = lens.Limits.Dip!.Value;
        float dipAngle = MathF.Atan2(dip.X, dip.Y);
        float Radius(int i) => Vector3.Distance(lens.Outline[i % MaskLenses.Steps], lens.Center);
        float sum = 0;
        for (int i = MaskLenses.Steps * 3 / 4; i < MaskLenses.Steps; i++)
        {
            float angle = i * MathF.Tau / MaskLenses.Steps;
            var (x, y) = MathF.SinCos(angle);
            float cap = lens.Limits.Fit[i];
            float Weight(int brow) => new MaskLenses.Stiffness(15, brow).Weight(
                x * cap, y * cap - dip.Y, angle, dipAngle);
            float bend = Radius(i - 1) - 2 * Radius(i) + Radius(i + 1);
            sum += (includeJoin ? 1 : Weight(200) - Weight(0)) * bend * bend;
        }
        return sum;
    }

    private static void CheckLensClearance(MaskContours plan, MaskLenses lenses, int eye)
    {
        int sign = eye == 0 ? -1 : 1;
        var lens = lenses.Eyes[eye];
        var plane = lenses.Plane;
        Assert.Equal(MaskLenses.Steps, lens.Outline.Length);
        var origin = plan.Surface.EyeCenter(sign) + (MaskLenses.EyeRadius + MaskLenses.Relief) * plane.Normal;
        Assert.InRange(Vector3.Distance(origin, lens.Center), 0, .0001f);
        for (int i = 0; i < lens.Outline.Length; i++)
        {
            var point = lens.Outline[i];
            float radius = Vector3.Distance(origin, point);
            Assert.True(lens.Limits.Fit[i] <= lens.Limits.Hard[i]);
            Assert.True(radius <= lens.Limits.Fit[i] + .001f);
            var p = plane.Project(point);
            Assert.InRange(sign * p.X, -.001f, 65.001f);
            Assert.InRange(Math.Abs(p.Y), 0, 30.001f);
            Assert.InRange(Vector3.Distance(plane.ToHead(p), point), 0, .001f);
            Assert.Null(plan.Profile.Closest(point, .999f));
            var mid = (point + lens.Outline[(i + 1) % lens.Outline.Length]) * .5f;
            for (int j = 1; j <= 10; j++)
                Assert.Null(plan.Profile.Closest(Vector3.Lerp(origin, mid, j * .1f), .999f));
        }
    }

    [Fact]
    public async Task LensLoftTurnsBackAtProminentBrows()
    {
        foreach (var (degrees, expected) in new[] { (75, 1f), (90, 1f), (105, .5f), (120, 0f), (140, 0f) })
        {
            float angle = degrees * MathF.PI / 180;
            var straight = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * 4;
            float weight = LensLoft.Extrusion(Vector3.UnitX, straight, 90);
            Assert.Equal(expected, weight, 5);
            var step = LensLoft.EndStrip(straight, Vector3.UnitZ, weight, 1);
            Assert.Equal(float.Lerp(4, 1, expected), step.Length(), 4);
            if (degrees <= 90) Assert.InRange(Vector3.Distance(step, Vector3.UnitZ), 0, .001f);
            if (degrees >= 120) Assert.InRange(Vector3.Distance(step, straight), 0, .001f);
        }
        // Recess both eyes to put the inner brow ahead of the lens plane.
        var model = HeadFit.Phantom.Create();
        for (int i = 0; i < model.Frames.Length; i++)
            model.Frames[i] = model.Frames[i] with { LeftEye = new(32, 0, -10), RightEye = new(-32, 0, -10) };
        var plan = MaskContours.Build(model);
        var scan = new MaskFitting(plan, default);
        var fitted = await scan.Start();
        var loft = Assert.IsType<LensLoft>(scan.Loft);
        var viewer = new MaskReview(new SoftwareImagePipeline().CreateImage(), plan);
        viewer.Reveal(scan, Matrix4x4.CreateRotationY(.75f) * Matrix4x4.CreateScale(.011f, .011f, -.001f));
        viewer.Show(mesh: fitted, face: MaskReview.FaceDisplay.Overlay, cover: scan.Cover);
        viewer.ShowOptics(new MaskOptics(scan.Lenses, scan.Rims, loft));
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 360, 360), Content = viewer };
        var doc = new SVGDocument { Content = window.RootView, Size = (360, 360), FontUris = Xui.Core.Fonts.Inter.URIs };
        Render(doc, "MaskLoftFold");
        for (int eye = 0; eye < 2; eye++)
        {
            var grid = loft.Grids[eye];
            int side = 2 * eye - 1, n = grid.Rim.Length;
            int first = grid.LoftStart + grid.Rows * n;
            var indices = Enumerable.Range(0, n);
            int temple = indices.MaxBy(i => side * grid.Rim[i].X);
            Assert.Equal(0, loft.LoftWeights[first + temple]);
            Assert.Contains(indices, i => grid.Rim[i].Y > 0 && loft.LoftWeights[first + i] == 1);
            Assert.Contains(indices, i => loft.LoftWeights[first + i] is > 0 and < 1);
            // Where clearance permits, the last strip extends the rim
            // outward in the lens plane, perpendicular to the seat wall.
            Assert.Contains(indices, i =>
            {
                var step = loft.Points[first + i - n] - grid.Rim[i];
                return loft.LoftWeights[first + i] == 1 && Math.Abs(step.Length() - 1) < .001f &&
                    Math.Abs(Vector3.Dot(step, scan.Lenses.Plane.Normal)) < .001f &&
                    Vector3.Dot(step, grid.Rim[i] - scan.Rims[eye].Center) > 0;
            });
        }
        var housing = new HeadsetShell(viewer.Optics!, new ScreenGuide(scan.Lenses.Plane, ScreenGuide.ProMax), plan, scan.Cover!);
        CheckLoftCrossings(loft, housing.Body);
        CheckLoftClearance(loft);
        CheckLoftCrossings(loft);
    }

    [Fact]
    public async Task NoseCoverFollowsTipAndLeavesBreathingEdgeOpen()
    {
        var plan = MaskContours.Build(HeadFit.Phantom.Create());
        var scan = new MaskFitting(plan, default);
        var fitted = await scan.Start();
        var viewer = new MaskReview(new SoftwareImagePipeline().CreateImage(), plan);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 480, 480), Content = viewer };
        var doc = new SVGDocument { Content = window.RootView, Size = (480, 480), FontUris = Xui.Core.Fonts.Inter.URIs };
        viewer.Reveal(scan, Matrix4x4.CreateScale(.011f, .011f, -.001f));
        viewer.Advance(3, null);
        var outline = Render(doc, "MaskScreenPlane");
        Assert.Contains("#B0B7C1", outline);
        viewer.Show(mesh: fitted, face: MaskReview.FaceDisplay.Overlay, cover: scan.Cover);
        var tip = plan.Profile.Marks["NoseTip"].Point;
        void Closeup(string name, float yaw, float pitch)
        {
            viewer.Advance(.1f, Matrix4x4.CreateTranslation(-tip + new Vector3(0, -9, 12)) *
                Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch) *
                Matrix4x4.CreateScale(.024f, .024f, -.001f));
            Render(doc, name);
        }
        Closeup("MaskCover", 0, 0);
        // The ridge continues all the way to the open lower edge.
        var pixels = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "MaskCover.png"), out int width, out _);
        int white = 0;
        for (int y = 300; y < 350; y++)
        for (int x = width / 2 - 40; x < width / 2 + 40; x++)
        {
            int at = 4 * (y * width + x);
            if (pixels[at] > 185 && pixels[at + 1] > 185 && pixels[at + 2] > 185) white++;
        }
        Assert.True(white > 45);
        viewer.ShowOptics(new MaskOptics(scan.Lenses, scan.Rims, scan.Loft));
        Closeup("MaskCoverTurn", .68f, -.3f);
        Closeup("MaskCoverSide", 1.3f, 0);
        viewer.Advance(.1f, Matrix4x4.CreateTranslation(-tip + new Vector3(0, 0, 26)) *
            Matrix4x4.CreateRotationY(1.3f) * Matrix4x4.CreateScale(.033f, .033f, -.001f));
        Render(doc, "MaskCoverFan");
        CheckCover(plan, fitted, scan);
        var cover = scan.Cover!;
        foreach (var wing in cover.Columns.Values)
        foreach (var column in wing.Skip(1).Take(4))
        {
            var first = cover.Points[column[1]] - cover.Points[column[0]];
            var last = cover.Points[column[^1]] - cover.Points[column[^2]];
            Assert.True(Math.Abs(last.Z / last.Y) < Math.Abs(first.Z / first.Y));
        }
    }

    private static void CheckCover(MaskContours plan, TempleMesh fitted, MaskFitting scan)
    {
        var cover = Assert.IsType<NoseCover>(scan.Cover);
        var tip = plan.Profile.Marks["NoseTip"].Point;
        var p = cover.Points;
        var frames = new List<MaskFitting.Step>();
        while (scan.TryRead(out var frame))
        {
            foreach (var (side, wing) in frame.Cover.Columns)
            for (int j = 0; j < wing.Length; j++)
                Assert.Equal(frame.Mesh.Points[frame.Mesh.Perimeter[side][j]], frame.Cover.Points[wing[j][0]]);
            foreach (var (a, b, c) in frame.Cover.Faces)
            {
                var v = frame.Cover.Points;
                var mid = (v[a] + v[b] + v[c]) / 3;
                var ray = new Vector3(.6f * Math.Sign(mid.X - tip.X), 0, .8f);
                Assert.True(Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), ray) > 0,
                    $"Folded triangle {a}, {b}, {c} at {frame.Progress}.");
            }
            frames.Add(frame);
        }
        Assert.Equal(18, frames.Count);
        foreach (var stage in frames.GroupBy(f => f.Caption))
        {
            var start = stage.First().Cover;
            var finish = stage.Last().Cover;
            int interior = start.Columns[1][2][2];
            Assert.NotEqual(start.Points[interior], finish.Points[interior]);
        }
        Assert.Equal(tip, p[cover.Center[cover.TipRow]]);
        var end = p[cover.Center[^1]];
        Assert.Equal(tip.Z, end.Z);
        Assert.True(end.Y < tip.Y);
        Assert.Equal(48, cover.Outlines.Count(e => e == SurfaceRaster.Edges.Quad));
        Assert.Equal(72, cover.Outlines.Count(e => e != SurfaceRaster.Edges.Quad));
        var neighbors = p.Select(_ => new HashSet<int>()).ToArray();
        var boundary = new HashSet<(Vector3, Vector3)>();
        void Edge(Vector3 a, Vector3 b)
        {
            if (!boundary.Remove((b, a))) Assert.True(boundary.Add((a, b)));
        }
        var gaps = new List<float>();
        foreach (var (a, b, c) in cover.Faces)
        {
            neighbors[a].UnionWith([b, c]);
            neighbors[b].UnionWith([a, c]);
            neighbors[c].UnionWith([a, b]);
            var n = Vector3.Cross(p[b] - p[a], p[c] - p[a]);
            Assert.True(n.LengthSquared() > .001f);
            var mid = (p[a] + p[b] + p[c]) / 3;
            var ray = Vector3.Normalize(new Vector3(.75f * Math.Sign(mid.X - tip.X), 0, 1));
            Assert.True(Vector3.Dot(n, ray) > 0);
            if (plan.Profile.ProjectAlong(mid, ray) is { } skin)
            {
                Assert.True(skin.Z - mid.Z <= .5f);
                // Below the tip the intentional extension clears the nostrils.
                if (mid.Y >= tip.Y) gaps.Add(Math.Abs(Vector3.Dot(mid - skin, ray)));
            }
            Edge(p[a], p[b]); Edge(p[b], p[c]); Edge(p[c], p[a]);
        }
        Assert.NotEmpty(gaps);
        Assert.InRange(gaps.Average(), 0, .5f);
        Assert.InRange(gaps.Max(), 0, 2f);
        foreach (int side in new[] { -1, 1 })
        {
            var seam = fitted.Perimeter[side];
            var columns = cover.Columns[side];
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 7, 7 }, columns.Reverse().Select(c => c.Length));
            // Every apex has exactly two consecutive neighbors toward the ridge.
            for (int j = MaskBands.CheekRow; j > 2; j--)
            for (int k = 0; k < columns[j].Length; k++)
            {
                var links = neighbors[columns[j][k]];
                Assert.Equal(columns[j - 1][k..(k + 2)], columns[j - 1].Where(links.Contains));
            }
            foreach (var column in columns.Skip(1))
            for (int k = 1; k < column.Length; k++)
            {
                Assert.True(p[column[k]].Y < p[column[k - 1]].Y);
                Assert.True(p[column[k]].Z >= p[column[k - 1]].Z - .001f);
            }
            var rim = columns.Select(c => c[^1]).ToArray();
            Assert.All(rim, i => Assert.InRange(Math.Abs(p[i].Y - end.Y), 0, .1f));
            for (int j = 0; j < MaskBands.CheekRow; j++)
            {
                var a = fitted.Points[seam[j]];
                var b = fitted.Points[seam[j + 1]];
                Assert.True(boundary.Remove(side > 0 ? (b, a) : (a, b)));
                Assert.True(boundary.Remove(side > 0 ? (p[rim[j]], p[rim[j + 1]]) : (p[rim[j + 1]], p[rim[j]])));
            }
        }
        Assert.Empty(boundary);
    }

    [Fact]
    public async Task PrivateShellReplay()
    {
        if (Environment.GetEnvironmentVariable("XUI_PRIVATE_FACE_MODEL") is not { Length: > 0 } file) return;
        var plan = MaskContours.Build(FaceModelFile.Load(file));
        var scan = new MaskFitting(plan, default);
        var fitted = await scan.Start();
        CheckCover(plan, fitted, scan);
        var loft = Assert.IsType<LensLoft>(scan.Loft);
        CheckLoftClearance(loft);
        var optics = new MaskOptics(scan.Lenses, scan.Rims, loft);
        foreach (var phone in new[] { ScreenGuide.ProMax, ScreenGuide.Pro })
        {
            var shell = new HeadsetShell(optics, new ScreenGuide(scan.Lenses.Plane, phone), plan, scan.Cover!);
            CheckLoftCrossings(loft, shell.Body);
            CheckClosedHousing(shell, scan);
        }
    }

    [Fact]
    public void PrivateMaskReplay()
    {
        if (Environment.GetEnvironmentVariable("XUI_PRIVATE_FACE_MODEL") is not { Length: > 0 } file) return;
        var plan = MaskContours.Build(FaceModelFile.Load(file));
        foreach (int angle in new[] { 0, 5, 10, 15 })
        {
            var lenses = new MaskLenses(plan, default, angle);
            var soft = new MaskLenses(lenses, lenses.Weights with { Brow = 0 }, default);
            for (int eye = 0; eye < 2; eye++)
            {
                CheckLensClearance(plan, lenses, eye);
                var lens = lenses.Eyes[eye];
                float gap = Math.Abs(Vector3.Dot(plan.NoseDip!.Value - lenses.Plane.Origin, lenses.Plane.Normal));
                if (gap < 6)
                {
                    Assert.NotNull(lens.Probe);
                    foreach (var hit in lens.Probe.Contacts)
                    {
                        Assert.True(plan.Surface.EyeDistance(hit) > 16);
                        Assert.InRange(Vector3.Distance(hit, lens.Probe.Path[^1]), 3.999f, 4.031f);
                    }
                }
                else Assert.Null(lens.Probe);
                if (lens.Limits.Brow is { } fan)
                    log.WriteLine($"Probe at {angle} eye {eye}: {fan.Hits.Length} hits, {fan.Used} used, slope {fan.Slope:F2}, " +
                        $"join shift {Vector2.Distance(fan.Join, fan.Anchor + Vector2.UnitY):F2} mm");
                log.WriteLine($"Probe at {angle} eye {eye}: gap {gap:F2} steps {lens.Probe?.Path.Length} contacts {lens.Probe?.Contacts.Length}");
                var upper = lens.Limits.Hits.Where((_, i) => i < MaskLenses.Steps / 4 || i > 3 * MaskLenses.Steps / 4).ToArray();
                float highest = upper.Max(p => p is { } hit ? lenses.Plane.Project(hit).Y : 0);
                float area = 0;
                for (int i = 0; i < lens.Outline.Length; i++)
                    area += .5f * Vector3.Cross(lens.Outline[i] - lens.Center,
                        lens.Outline[(i + 1) % lens.Outline.Length] - lens.Center).Length();
                log.WriteLine($"Upper rays at {angle}°, eye {eye}: physical {upper.Count(p => p.HasValue)}, highest physical limit {highest:F1} mm above gaze. " +
                    $"Lens area {area:F0} mm². Brow bend vs 0% {BrowBend(lens) / BrowBend(soft.Eyes[eye]):P1}.");
            }
            CheckOptics(lenses, new MaskOptics(lenses));
        }
        CheckSpine(plan);
        CheckQuads(plan);
        Assert.All(plan.Inner.Marks, p => Assert.NotNull(p));
        Assert.All(plan.Outer.Marks, p => Assert.NotNull(p));
        Assert.True(plan.Complete);
        Assert.True(plan.Surface.Active.Count(i => plan.Surface.Colors![i].W > 0) > plan.Surface.Active.Length * .8);
    }

    [Fact]
    public void EyeSectionsFollowMeasuredTrianglesAndLeaveHolesOpen()
    {
        var mesh = RegisteredFrame.FuseBursts(HeadFit.Phantom.Create(), default);
        var plan = new MaskContours(mesh);
        foreach (var (section, axis, offset) in new[]
        {
            (plan.EyeLevel, Vector3.UnitY, 0f),
            (plan.LeftEye, Vector3.UnitX, plan.Surface.EyeHalfSpan),
            (plan.RightEye, Vector3.UnitX, -plan.Surface.EyeHalfSpan)
        })
        {
            Assert.NotEmpty(section);
            Assert.All(section, cut =>
            {
                Assert.InRange(Math.Abs(Vector3.Dot(cut.A, axis) - offset), 0, .001f);
                Assert.InRange(Math.Abs(Vector3.Dot(cut.B, axis) - offset), 0, .001f);
                Assert.NotEqual(cut.A, cut.B);
            });
        }
        Assert.Contains(plan.EyeLevel, s => s.A.X < -50);
        Assert.Contains(plan.EyeLevel, s => s.A.X > 50);
        foreach (var section in new[] { plan.LeftEye, plan.RightEye })
        {
            Assert.Contains(section, s => s.A.Y > 55);
            Assert.Contains(section, s => s.A.Y < -35);
        }

        // Remove a patch around the left eye where both sections cross.
        Assert.Contains(plan.EyeLevel, s => Math.Abs(s.A.X - mesh.EyeHalfSpan) < 3);
        Assert.Contains(plan.LeftEye, s => Math.Abs(s.A.Y) < 3);
        bool Missing(int i) => Math.Abs(mesh.Nodes[i].Point.X - mesh.EyeHalfSpan) < 5
            && Math.Abs(mesh.Nodes[i].Point.Y) < 5;
        mesh.Faces.RemoveAll(t => Missing(t.A) || Missing(t.B) || Missing(t.C));
        var broken = new MaskContours(mesh);
        Assert.DoesNotContain(broken.EyeLevel, s => Math.Min(s.A.X, s.B.X) < mesh.EyeHalfSpan + 3
            && Math.Max(s.A.X, s.B.X) > mesh.EyeHalfSpan - 3);
        Assert.DoesNotContain(broken.LeftEye, s => Math.Min(s.A.Y, s.B.Y) < 3 && Math.Max(s.A.Y, s.B.Y) > -3);
        Assert.Equal(plan.RightEye, broken.RightEye);

        // A missing left cheek row moves its partner to the same measured
        // height. The outer pair is independent of that choice.
        bool AtCheek(int i) => Math.Abs(mesh.Nodes[i].Point.X - mesh.EyeHalfSpan) < 3
            && HeadSurface.Y(i) == -25;
        Assert.True(mesh.Faces.RemoveAll(t => AtCheek(t.A) || AtCheek(t.B) || AtCheek(t.C)) > 0);
        Assert.Null(new SurfaceProfile(mesh).Over(mesh.EyeHalfSpan, -25));
        var shifted = new MaskContours(mesh);
        Assert.NotEqual(-25, shifted.Inner.Marks[1]!.Value.Y);
        Assert.Equal(shifted.Inner.Marks[1]!.Value.Y, shifted.Inner.Marks[6]!.Value.Y);
        Assert.Equal(-45, shifted.Outer.Marks[1]!.Value.Y);
        Assert.Equal(-45, shifted.Outer.Marks[6]!.Value.Y);
        AssertRidgeOffsets(shifted, shifted.Inner.Marks[1]!.Value.Y + 45);

        // Force just one outer brow to move off its nominal row. The
        // common height must be the mean of the two independent hits.
        bool AtBrow(int i) => Math.Abs(mesh.Nodes[i].Point.X - mesh.EyeHalfSpan) < 3
            && HeadSurface.Y(i) == 60;
        mesh.Faces.RemoveAll(t => AtBrow(t.A) || AtBrow(t.B) || AtBrow(t.C));
        var profile = new SurfaceProfile(mesh);
        Assert.Null(profile.Over(mesh.EyeHalfSpan, 60));
        var first = new[] { 59, 61, 58, 62, 57, 63 }.First(y => profile.Over(mesh.EyeHalfSpan, y) != null);
        var leveled = new MaskContours(mesh);
        foreach (int i in new[] { 3, 4 })
            Assert.Equal((first + 60) / 2f, leveled.Outer.Marks[i]!.Value.Y, 3);
        Assert.Contains(null, leveled.Outer.Snapped);
        Assert.DoesNotContain(null, leveled.Outer.Curve);
    }

    [Fact]
    public void TemplePairsShareDepthWithVerticalHandlesOnSlopedSections()
    {
        var model = HeadFit.Phantom.Create();
        // Make one temple wider and shear both. The handles must stay vertical.
        foreach (var frame in model.Frames)
        foreach (ref var sample in frame.Samples.AsSpan())
        {
            var p = sample.Position;
            p.X += Math.Clamp((Math.Abs(p.X) - 48) / 10, 0, 1) * (2 + .2f * Math.Clamp(p.Y, -15, 15));
            sample = sample with { Position = p };
        }
        var plan = MaskContours.Build(model);
        var profile = new SurfaceProfile(plan.Surface);
        foreach (var (rim, radius) in new[] { (plan.Inner, 35f), (plan.Outer, 55f) })
        {
            var left = plan.EyeCrossing(1, radius)!.Value;
            var right = plan.EyeCrossing(-1, radius)!.Value;
            var eye = Vector3.UnitX * plan.Surface.EyeHalfSpan;
            Assert.Equal(radius, Vector3.Distance(left, eye), 3);
            Assert.Equal(radius, Vector3.Distance(right, -eye), 3);
            Assert.True(Math.Abs(left.Z - right.Z) > 1);
            Assert.True(Math.Abs(rim.Marks[2]!.Value.X + rim.Marks[5]!.Value.X) > 1);
            foreach (int side in new[] { -1, 1 })
            {
                var anchor = rim.Marks[side > 0 ? 2 : 5]!.Value;
                Assert.Equal(0, anchor.Y);
                Assert.Equal((left.Z + right.Z) / 2, anchor.Z, 4);
                Assert.Equal(profile.Over(anchor.Z, 0, side)!.Point.X, anchor.X, 3);
                var controls = plan.Handles.Where(h => h.Anchor == anchor).Select(h => h.Control - anchor).ToArray();
                var up = Assert.Single(controls, v => v.Y > 0);
                var down = Assert.Single(controls, v => v.Y < 0);
                Assert.Equal(0, up.Z);
                Assert.Equal(0, down.Z);
                Assert.Equal(0, up.X);
                Assert.Equal(0, down.X);
                Assert.True(Vector3.Dot(Vector3.Normalize(up), Vector3.Normalize(down)) < -.99999f);
                Assert.Equal(rim.Marks[side > 0 ? 3 : 4]!.Value.Y * 2 / 3, up.Length(), 3);
                Assert.Equal(-rim.Marks[side > 0 ? 1 : 6]!.Value.Y * 2 / 3, down.Length(), 3);
                int i = Array.IndexOf(rim.Curve, anchor);
                var incoming = Vector3.Normalize(anchor - rim.Curve[i - 1]!.Value);
                var outgoing = Vector3.Normalize(rim.Curve[i + 1]!.Value - anchor);
                Assert.True(Vector3.Dot(incoming, outgoing) > .999f);
                Assert.True(Vector3.Dot(incoming, Vector3.Normalize(up)) * side > .999f);
            }
        }
    }

    [Fact]
    public void VisibleRidgeSurvivesShallowRootAndMissingRows()
    {
        var mesh = RegisteredFrame.FuseBursts(HeadFit.Phantom.Create(), default);
        // A sloping bridge has no distinct minimum in depth near eye level.
        foreach (int i in mesh.Active)
        {
            var node = mesh.Nodes[i];
            var p = node.Point;
            if (Math.Abs(p.X) > 16 || p.Y < -16) continue;
            p.Z = 22 - p.Y * .2f - .04f * p.X * p.X;
            mesh.Nodes[i] = node with { Point = p };
        }
        var measured = new SurfaceProfile(mesh);
        Assert.False(measured.Marks.ContainsKey("NoseRoot"));
        Assert.True(measured.Marks.ContainsKey("NoseTip"));
        var plan = new MaskContours(mesh);
        Assert.NotEmpty(plan.Ridge);
        Assert.True(plan.Complete);
        Assert.InRange(plan.Inner.Marks[0]!.Value.Y, -5, 5);
        Assert.Contains(plan.Inner.Marks[0], plan.Inner.Curve);

        // A gap farther down the ridge must not erase either supported station.
        bool Missing(int i) => mesh.Nodes[i].Point is { X: > -5 and < 5, Y: >= -15 and <= -9 };
        mesh.Faces.RemoveAll(t => Missing(t.A) || Missing(t.B) || Missing(t.C));
        var broken = new MaskContours(mesh);
        Assert.Contains(null, broken.Ridge);
        Assert.NotNull(broken.Spine);
        Assert.True(broken.Complete);
        Assert.NotNull(broken.Outer.Marks[0]);
        Assert.NotNull(broken.Inner.Marks[0]);

        // Missing lower coverage leaves the upper nose anchor independent.
        bool AtLower(int i) => Math.Abs(mesh.Nodes[i].Point.Y - broken.Outer.Marks[0]!.Value.Y) < 3 &&
            Math.Abs(mesh.Nodes[i].Point.X) < 7;
        mesh.Faces.RemoveAll(t => AtLower(t.A) || AtLower(t.B) || AtLower(t.C));
        var partial = new MaskContours(mesh);
        Assert.Null(partial.Outer.Marks[0]);
        Assert.NotNull(partial.Inner.Marks[0]);
        Assert.Contains(partial.Inner.Marks[0], partial.Inner.Curve);
    }

    private static void AssertRidgeOffsets(MaskContours plan, float cheekSpacing)
    {
        var root = new SurfaceProfile(plan.Surface).Marks["NoseRoot"].Point;
        float DistanceTo(Vector3 anchor)
        {
            var previous = root;
            float distance = 0;
            foreach (var sample in plan.Ridge.Reverse())
            {
                if (sample is not { } p || p.Y >= root.Y) continue;
                if (p.Y <= anchor.Y) break;
                distance += Vector3.Distance(previous, p);
                previous = p;
            }
            return distance + Vector3.Distance(previous, anchor);
        }
        float inner = DistanceTo(plan.Inner.Marks[0]!.Value);
        float outer = DistanceTo(plan.Outer.Marks[0]!.Value);
        Assert.InRange(Math.Abs(inner - 5), 0, .1f);
        Assert.InRange(Math.Abs(outer - inner - cheekSpacing - 5), 0, .1f);
    }

    [Fact]
    public void BalancedPadsAndTwoContinuousEyeOpenings()
    {
        var plan = MaskContours.Build(HeadFit.Phantom.Create());
        var widths = new List<float>();
        var original = MaskTrim.Create(plan, 0, 0);
        var full = MaskTrim.Create(plan, 1, 1);
        foreach (var circle in plan.EyeCircles)
        {
            Assert.Equal(circle[0], circle[^1]);
            Assert.All(circle, p =>
            {
                var point = p!.Value;
                Assert.Equal(12, new Vector2(Math.Abs(point.X) - plan.Surface.EyeHalfSpan, point.Y).Length(), 3);
            });
        }
        for (int i = 0; i < 2; i++)
        {
            var eye = plan.Eyes[i];
            var pad = plan.NoseGuides.Single(g => g.Side == eye.Side && g.IsPad);
            var cut = plan.NoseGuides.Single(g => g.Side == eye.Side && !g.IsPad);
            var junction = eye.Junction!.Value;
            var center = pad.Center;
            var origin = pad.Origin!.Value;
            var displacement = center - origin;
            widths.Add(displacement.Length());
            Assert.Equal(10, displacement.Length(), 4);
            Assert.InRange(Math.Abs(Vector3.Dot(displacement, pad.Tangent!.Value)), 0, .0001f);
            Assert.True(eye.Side * displacement.X > 0);
            Assert.True(Vector3.Dot(displacement, Vector3.UnitX * eye.Side * plan.Surface.EyeHalfSpan - origin) > 0);
            Assert.Contains(original.Eyes[i], q => Vector3.Distance(q!.Value, origin) < .2f);
            foreach (float amount in new[] { .25f, .5f, .75f })
                Assert.Contains(Vector3.Lerp(origin, center, amount), MaskTrim.Create(plan, 0, amount).Eyes[i]);
            Assert.Contains(center, full.Eyes[i]);
            Assert.Contains(cut.Center, full.Eyes[i]);
            Assert.Equal(full.Eyes[i][0], full.Eyes[i][^1]);
            var cheek = plan.Inner.Marks[eye.Side > 0 ? 1 : 6]!.Value;
            foreach (float amount in new[] { .76f, 1f })
            {
                var loop = MaskTrim.Create(plan, .98f, amount).Eyes[i];
                int crest = Array.IndexOf(loop, Vector3.Lerp(origin, center, amount));
                int end = Array.IndexOf(loop, cheek);
                float Arc(int start, int stop) => Enumerable.Range(start, stop - start)
                    .Sum(k => Vector3.Distance(loop[k]!.Value, loop[k + 1]!.Value));
                float entry = Arc(0, crest), trail = Arc(crest, end);
                Console.WriteLine($"Pad {eye.Side} at {amount:P0}: {entry:F2} mm entry, {trail:F2} mm trail, ratio {trail / entry:F2}");
                // Full travel lengthens the S while the cheek stays fixed.
                Assert.InRange(trail / entry, amount == 1 ? 1.5f : 1.8f, 2.2f);
            }
            foreach (var p in original.Eyes[i])
                Assert.Contains(eye.Loop, q => Vector3.DistanceSquared(p!.Value, q!.Value) < .05f);
            Assert.Contains(MaskTrim.Create(plan, 1, 0).Eyes[i], p => p == cut.Center);
            Assert.DoesNotContain(center, MaskTrim.Create(plan, 1, 0).Eyes[i]);
            Assert.Contains(center, MaskTrim.Create(plan, 0, 1).Eyes[i]);
        }
        Assert.InRange(Math.Abs(widths[0] - widths[1]), 0, .00001f);
    }

    [Fact]
    public void OpenTempleStripsShareTheCenterRowAndStopAtEachCheek()
    {
        var plan = MaskContours.Build(HeadFit.Phantom.Create());
        var mesh = new TempleMesh(plan);
        const int columns = TempleMesh.Columns, rows = TempleMesh.Rows, count = rows * columns;
        Assert.Equal(2 * count, mesh.Points.Length);
        Assert.Equal(2 * (rows - 1) * (columns - 1), mesh.Quads.Count);
        var edges = new Dictionary<(int, int), int>();
        void Edge(int i, int j)
        {
            var key = (Math.Min(i, j), Math.Max(i, j));
            edges[key] = edges.GetValueOrDefault(key) + 1;
        }
        foreach (var (a, b, c, d) in mesh.Quads)
        {
            Assert.Equal(a / count, b / count);
            Assert.Equal(a / count, c / count);
            Assert.Equal(a / count, d / count);
            Edge(a, b); Edge(b, c); Edge(c, d); Edge(d, a);
            Assert.True(Vector3.Cross(mesh.Points[b] - mesh.Points[a], mesh.Points[d] - mesh.Points[a]).Length() > .1f);
        }
        Assert.All(edges.Values, n => Assert.InRange(n, 1, 2));
        Assert.Equal(4 * (columns + rows - 2), edges.Values.Count(n => n == 1));
        foreach (var (offset, top, middle, bottom) in new[] { (0, 3, 2, 1), (count, 4, 5, 6) })
        {
            for (int row = 0; row < rows; row++)
            {
                int i = offset + row * columns;
                if (row % TempleMesh.Steps == 0)
                {
                    int mark = row == 0 ? top : row == rows - 1 ? bottom : middle;
                    Assert.Equal(plan.Inner.Marks[mark], mesh.Points[i]);
                    Assert.Equal(plan.Outer.Marks[mark], mesh.Points[i + columns - 1]);
                }
                for (int j = 0; j < columns - 1; j++)
                {
                    Assert.Equal(row == 0 || row == rows - 1 ? 1 : 2, edges[(i + j, i + j + 1)]);
                    var point = Vector3.Lerp(mesh.Points[i], mesh.Points[i + columns - 1], (float)j / (columns - 1));
                    Assert.Equal(point, mesh.Points[i + j]);
                }
            }
        }
        // Neither the upper nor the lower nose control is a dependency.
        plan.Inner.Marks[0] = plan.Outer.Marks[0] = null;
        Assert.Equal(mesh.Points, new TempleMesh(plan).Points);
    }

    [Fact]
    public void OvalAndBridgeShareTwoSixWayPoles()
    {
        var plan = MaskContours.Build(HeadFit.Phantom.Create());
        CheckQuads(plan);
    }

    private static void CheckQuads(MaskContours plan)
    {
        foreach (float cut in new[] { 0f, .5f, .98f, 1f })
        foreach (float pad in new[] { 0f, .5f, .76f, 1f })
        {
            var trim = MaskTrim.Create(plan, cut, pad);
            var joins = plan.Spine!.Fit(trim);
            var bands = new MaskBands(plan, trim, joins);
            var mesh = new TempleMesh(plan, bands);
            Assert.Equal(372, mesh.Quads.Count);
            Assert.Equal(joins[0].Point, mesh.Points[mesh.ForeheadPole]);
            Assert.Equal(joins[1].Point, mesh.Points[mesh.NosePole]);
            Assert.All(mesh.Normals, normal => Assert.InRange(normal.Length(), .999f, 1.001f));
            foreach (var mark in plan.Inner.Marks.Skip(1).Concat(plan.Outer.Marks.Skip(1)))
                Assert.Contains(mesh.Points, p => Vector3.Distance(p, mark!.Value) < .001f);
            foreach (var guide in plan.NoseGuides.Where(g => g.IsPad))
                Assert.Contains(Vector3.Lerp(guide.Origin!.Value, guide.Center, pad), mesh.Points);
            var edges = new HashSet<(int A, int B)>();
            var degree = new int[mesh.Points.Length];
            foreach (var (a, b, c, d) in mesh.Quads)
            {
                Assert.True(edges.Add((a, b)) && edges.Add((b, c)) && edges.Add((c, d)) && edges.Add((d, a)));
                var u = Vector3.Cross(mesh.Points[b] - mesh.Points[a], mesh.Points[c] - mesh.Points[a]);
                var v = Vector3.Cross(mesh.Points[c] - mesh.Points[a], mesh.Points[d] - mesh.Points[a]);
                Assert.True(u.Length() > .1f && v.Length() > .1f);
                Assert.True(Vector3.Dot(u, v) > 0, $"Fold at {a}, {b}, {c}, {d} with {cut}, {pad}");
            }
            var boundary = new Dictionary<int, int>();
            foreach (var (a, b) in edges)
            {
                degree[a]++;
                if (!edges.Contains((b, a))) { boundary.Add(a, b); degree[b]++; }
            }
            Assert.Equal(6, degree[mesh.ForeheadPole]);
            Assert.Equal(6, degree[mesh.NosePole]);
            for (int i = 0; i < degree.Length; i++)
                if (i != mesh.ForeheadPole && i != mesh.NosePole)
                    Assert.Equal(boundary.ContainsKey(i) ? 3 : 4, degree[i]);
            int loops = 0;
            while (boundary.Count > 0)
            {
                int first = boundary.Keys.First(), current = first;
                do
                {
                    Assert.True(boundary.Remove(current, out int next));
                    current = next;
                } while (current != first);
                loops++;
            }
            Assert.Equal(3, loops);
        }
    }

    [Fact]
    public void RefineMaskOnScan()
    {
        CheckRefinement(MaskContours.Build(HeadFit.Phantom.Create()));
        if (Environment.GetEnvironmentVariable("XUI_PRIVATE_FACE_MODEL") is { Length: > 0 } file)
            CheckRefinement(MaskContours.Build(FaceModelFile.Load(file)));
    }

    // Measure against the original dense curves, independently of the solver's
    // vertex bindings. Unwrap the arc coordinates around each starting vertex.
    private static void CheckSliding(MaskTrim trim, HashSet<int> boundary, TempleMesh raw, TempleMesh relaxed, float limit)
    {
        int count = 0;
        foreach (var curve in trim.Eyes.Prepend(trim.Outer))
        {
            float length = 0;
            for (int k = 1; k < curve.Length; k++)
                length += Vector3.Distance(curve[k - 1]!.Value, curve[k]!.Value);

            float? Arc(Vector3 p)
            {
                float arc = 0;
                for (int k = 1; k < curve.Length; k++)
                {
                    var a = curve[k - 1]!.Value;
                    var edge = curve[k]!.Value - a;
                    float size = edge.Length();
                    if (size < 1e-6f) continue;
                    float s = Math.Clamp(Vector3.Dot(p - a, edge / size), 0, size);
                    if (Vector3.Distance(a + edge * (s / size), p) < .0002f)
                        return arc + s;
                    arc += size;
                }
                return null;
            }

            var stations = new List<(float Start, float End)>();
            foreach (int i in boundary)
            {
                if (Arc(raw.Points[i]) is not { } start) continue;
                var end = Arc(relaxed.Points[i]);
                Assert.NotNull(end);
                float shift = MathF.IEEERemainder(end.Value - start, length);
                Assert.InRange(Math.Abs(shift), 0, limit + .001f);
                stations.Add((start, start + shift));
            }
            count += stations.Count;
            if (limit > 0) Assert.Contains(stations, s => Math.Abs(s.End - s.Start) > .1f);
            stations.Sort();
            for (int k = 0; k < stations.Count; k++)
            {
                var a = stations[k];
                var b = stations[(k + 1) % stations.Count];
                float wrap = k + 1 == stations.Count ? length : 0;
                Assert.True(b.End - a.End + wrap >= .25f * (b.Start - a.Start + wrap) - .001f);
            }
        }
        Assert.Equal(boundary.Count, count);
    }

    private static void CheckNoseAndTemples(MaskContours plan, MaskBands bands, TempleMesh raw, TempleMesh relaxed)
    {
        Vector3 After(Vector3 point) => relaxed.Points[Array.IndexOf(raw.Points, point)];
        for (int i = 0; i < bands.Rows.Length; i++)
        {
            var rows = bands.Rows[i];
            bool left = plan.Eyes[i].Side > 0;
            int cheek = rows.FindIndex(r => r[0] == plan.Inner.Marks[left ? 1 : 6]);
            int brow = rows.FindIndex(r => r[0] == plan.Inner.Marks[left ? 3 : 4]);
            Assert.True(cheek > 0 && brow > cheek);
            if (relaxed != raw)
            {
                bool Moved(Vector3[] row) => Vector3.Distance(row[0], After(row[0])) > .1f;
                Assert.Contains(rows.Take(cheek), Moved);
                Assert.Contains(rows.Skip(brow + 1), Moved);
            }

            var temple = rows.Single(r => r[0] == plan.Inner.Marks[left ? 2 : 5]);
            var a = temple[0];
            var b = temple[^1];
            Assert.Equal(a, After(a));
            Assert.Equal(b, After(b));
            float previous = 0;
            foreach (var point in temple.Skip(1))
            {
                var p = After(point);
                float t = Vector3.Dot(p - a, b - a) / (b - a).LengthSquared();
                Assert.Equal(0f, p.Y);
                Assert.InRange(Vector3.Distance(p, Vector3.Lerp(a, b, t)), 0, .0001f);
                Assert.True(t - previous >= .25f / (temple.Length - 1) - .0001f);
                previous = t;
            }
        }
    }

    [Fact]
    public void RelaxationConcentratesVerticesAtEyeBends()
    {
        var plan = MaskContours.Build(HeadFit.Phantom.Create());
        var trim = MaskTrim.Create(plan, .5f, .75f);
        var bands = new MaskBands(plan, trim, plan.Spine!.Fit(trim));
        var raw = new TempleMesh(plan, bands);
        var solver = new MaskRefinement(raw, plan.Profile, trim);
        foreach (float limit in new[] { 3f, 20f })
        {
            var relaxed = solver.Relax(limit);
            for (int side = 0; side < 2; side++)
            {
                var loop = bands.Rows[side].Select(r => relaxed.Points[Array.IndexOf(raw.Points, r[0])]).ToArray();
                var spans = new List<(float Bend, float Gap)>();
                for (int i = 0; i < loop.Length; i++)
                {
                    var a = loop[i] - loop[(i + loop.Length - 1) % loop.Length];
                    var b = loop[(i + 1) % loop.Length] - loop[i];
                    float gap = (a.Length() + b.Length()) / 2;
                    spans.Add((Vector3.Distance(Vector3.Normalize(a), Vector3.Normalize(b)) / gap, gap));
                }
                spans.Sort();
                Assert.True(spans.TakeLast(10).Average(s => s.Gap) < .85f * spans.Take(10).Average(s => s.Gap));

                // Check the actual polygon edges against every dense curve sample.
                // Merely keeping vertices on the curve still lets a long edge cut off a pad.
                foreach (var sample in trim.Eyes[side])
                {
                    float error = loop.Select((a, i) =>
                    {
                        var edge = loop[(i + 1) % loop.Length] - a;
                        var delta = sample!.Value - a;
                        float t = Math.Clamp(Vector3.Dot(delta, edge) / edge.LengthSquared(), 0, 1);
                        return (delta - t * edge).Length();
                    }).Min();
                    Assert.InRange(error, 0, .4f);
                }
            }
        }
    }

    private static void CheckRefinement(MaskContours plan)
    {
        foreach (var (cut, pad) in new[] { (.5f, .75f), (.98f, .76f), (0f, 0f), (1f, 1f) })
        {
            var trim = MaskTrim.Create(plan, cut, pad);
            var bands = new MaskBands(plan, trim, plan.Spine!.Fit(trim));
            var raw = new TempleMesh(plan, bands);
            var solver = new MaskRefinement(raw, plan.Profile, trim);
            var edges = new HashSet<(int A, int B)>();
            foreach (var (a, b, c, d) in raw.Quads)
            {
                edges.Add((a, b)); edges.Add((b, c)); edges.Add((c, d)); edges.Add((d, a));
            }
            var boundary = edges.Where(e => !edges.Contains((e.B, e.A))).Select(e => e.A).ToHashSet();
            var lengths = edges.ToList();
            foreach (var (a, b, c, d) in raw.Quads)
            {
                lengths.Add((a, c));
                lengths.Add((b, d));
            }
            // The diagonal error is zero for equal-length perpendicular diagonals.
            float Shape(TempleMesh mesh)
            {
                var p = mesh.Points;
                float sum = 0;
                foreach (var (a, b, c, d) in mesh.Quads)
                {
                    var x = p[c] - p[a];
                    var y = p[d] - p[b];
                    sum += 1 - 2 * Vector3.Cross(x, y).Length() / (x.LengthSquared() + y.LengthSquared());
                }
                return sum / mesh.Quads.Count;
            }
            float Roughness(TempleMesh mesh)
            {
                var sum = new Vector3[mesh.Points.Length];
                foreach (var (a, b) in edges)
                    if (!boundary.Contains(a)) sum[a] += mesh.Points[b] - mesh.Points[a];
                return sum.Sum(v => v.LengthSquared());
            }
            void CheckMesh(TempleMesh mesh)
            {
                Assert.Same(raw.Quads, mesh.Quads);
                var p = mesh.Points;
                foreach (var (a, b, c, d) in mesh.Quads)
                {
                    var u = Vector3.Cross(p[b] - p[a], p[c] - p[a]);
                    var v = Vector3.Cross(p[c] - p[a], p[d] - p[a]);
                    Assert.True(Vector3.Dot(u, v) > 0, $"Fold at {a}, {b}, {c}, {d} with {cut}, {pad}");
                }
            }

            Assert.Same(raw, solver.Relax(0));
            Assert.Equal(solver.Relax(20).Points, solver.Relax(25).Points);
            foreach (var strength in new[] { 3f, 6f, 20f, 0f })
            {
                var relaxed = solver.Relax(strength);
                CheckSliding(trim, boundary, raw, relaxed, strength);
                CheckNoseAndTemples(plan, bands, raw, relaxed);
                var fit = solver.Fit(relaxed);
                var fitted = fit.Mesh;
                Assert.Same(fitted, solver.Smooth(fit, 0));
                var smooth = solver.Smooth(fit, .75f);
                CheckMesh(relaxed);
                CheckMesh(fitted);
                CheckMesh(smooth);
                CheckMesh(solver.Smooth(fit, 1));
                float Error(TempleMesh mesh) => edges.Average(e => Math.Abs(
                    Vector3.Distance(mesh.Points[e.A], mesh.Points[e.B]) -
                    Vector3.Distance(relaxed.Points[e.A], relaxed.Points[e.B])));
                var projected = new TempleMesh(raw, relaxed.Points.Select(p => plan.Profile.Snap(p) ?? p).ToArray());
                float Ratio(TempleMesh mesh, int a, int b) => Vector3.Distance(mesh.Points[a], mesh.Points[b]) /
                    Vector3.Distance(relaxed.Points[a], relaxed.Points[b]);
                Console.WriteLine($"cut={cut} pad={pad} relax={strength} outside={fit.Outside}, " +
                    $"max travel={relaxed.Points.Zip(fitted.Points, Vector3.Distance).Max():F2} mm, " +
                    $"max edge change={edges.Max(e => Math.Abs(Ratio(fitted, e.A, e.B) - 1)):P1}, " +
                    $"shape={Shape(raw):F3} -> {Shape(relaxed):F3}, stretch={Error(projected):F3} -> {Error(fitted):F3}, " +
                    $"roughness={Roughness(fitted):F1} -> {Roughness(smooth):F1}");
                var shift = solver.MaxShift(relaxed);
                Assert.Equal(raw.Points.Zip(relaxed.Points, Vector3.Distance).Max(), shift.All, 4);
                Assert.Equal(boundary.Max(i => Vector3.Distance(raw.Points[i], relaxed.Points[i])), shift.Boundary, 4);
                Console.WriteLine($"Relax max {shift.All:F2} mm, rim max {shift.Boundary:F2} mm");
                foreach (int i in boundary)
                    Assert.Equal(fitted.Points[i], smooth.Points[i]);
                if (strength > 0) Assert.True(Shape(relaxed) < Shape(raw));
                Assert.True(Error(fitted) < Error(projected));
                Assert.True(Roughness(smooth) < Roughness(fitted));
                Assert.Equal(fit.Outside, fitted.Points.Count(p => plan.Profile.Closest(p, .5f) is null));
                Assert.True(fit.Outside < raw.Points.Length / 3);
                Assert.InRange(raw.Points.Zip(relaxed.Points, Vector3.Distance).Max(), 0, strength + .001f);
                foreach (var mesh in new[] { fitted, smooth, solver.Smooth(fit, 1) })
                {
                    Assert.InRange(relaxed.Points.Zip(mesh.Points, Vector3.Distance).Max(), 0, 3.001f);
                    foreach (var (a, b) in lengths)
                        Assert.InRange(Ratio(mesh, a, b), .8799f, 1.1201f);
                }
            }
        }
    }

    [Fact]
    public void PadGuidesStopAtMissingDepth()
    {
        var mesh = RegisteredFrame.FuseBursts(HeadFit.Phantom.Create(), default);
        var plan = new MaskContours(mesh);
        var tip = plan.NoseGuides.Single(g => g.IsPad && g.Side == 1).Center;
        bool Missing(int i) => Vector3.Distance(mesh.Nodes[i].Point, tip) < 3;
        mesh.Faces.RemoveAll(t => Missing(t.A) || Missing(t.B) || Missing(t.C));
        var broken = new MaskContours(mesh);
        Assert.DoesNotContain(broken.NoseGuides, g => g.IsPad && g.Side == 1 && Vector3.Distance(g.Center, tip) < 2);
    }

    [Fact]
    public void RidgeJoinsMeetTrimmedEyesAtRightAngles() =>
        CheckSpine(MaskContours.Build(HeadFit.Phantom.Create()));

    private static void CheckSpine(MaskContours plan)
    {
        var spine = Assert.IsType<MaskSpine>(plan.Spine);
        var bridge = spine.Bridge;
        Assert.Equal(spine.Forehead, spine.Ridge.Curve[0]);
        Assert.Equal(plan.Outer.Marks[0], spine.Ridge.Curve[^1]);
        Assert.Equal(plan.Inner.Marks[0], bridge.D);
        Assert.InRange(Math.Abs(spine.Forehead.X), 0, .001f);
        Assert.InRange(Math.Abs(spine.Brow.X), 0, .001f);
        float reach = Vector3.Distance(bridge.A, bridge.D) / 4;
        Assert.InRange(Math.Abs(Vector3.Distance(bridge.A, bridge.B) - reach), 0, .001f);
        Assert.InRange(Math.Abs(Vector3.Distance(bridge.C, bridge.D) - reach), 0, .001f);
        static float Cos(Vector3 a, Vector3 b) => Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b));
        Assert.True(Cos(spine.Brow - spine.Forehead, bridge.B - bridge.A) > .99999f);
        Assert.True(Cos(bridge.D - bridge.C, spine.Nose - bridge.D) > .99999f);
        int top = Array.IndexOf(plan.Outer.Curve, plan.Outer.Marks[3]);
        while (plan.Outer.Curve[top + 1]!.Value.X > 0) top++;
        var foreheadTangent = plan.Outer.Curve[top + 1]!.Value - plan.Outer.Curve[top]!.Value;
        float foreheadAngle = MathF.Acos(Cos(foreheadTangent, spine.Forehead - spine.Brow)) * 180 / MathF.PI;
        float noseAngle = MathF.Acos(Cos(Vector3.UnitX, spine.Nose - bridge.D)) * 180 / MathF.PI;
        Console.WriteLine($"Green rim intersections (degrees): forehead {foreheadAngle:F1}, nose {noseAngle:F1}");
        Assert.InRange(foreheadAngle, 75, 105);
        Assert.InRange(noseAngle, 75, 105);
        foreach (float cut in new[] { 0f, .5f, .98f, 1f })
        foreach (float pad in new[] { 0f, .5f, .76f, 1f })
        {
            var trim = MaskTrim.Create(plan, cut, pad);
            var joins = spine.Fit(trim);
            Assert.Equal(2, joins.Length);
            CheckBands(plan, trim, joins);
            for (int j = 0; j < joins.Length; j++)
            {
                var join = joins[j];
                var end = j == 0 ? spine.Forehead : spine.Nose;
                var start = j == 0 ? spine.Brow : bridge.D;
                Assert.True(Cos(join.Point - start, end - join.Point) > .99999f);
                var directions = new List<Vector3> { end - join.Point };
                for (int i = 0; i < 2; i++)
                {
                    var arm = join.Branches[i];
                    var c = arm.Curve;
                    Assert.Equal(join.Point, c.A);
                    var loop = trim.Eyes[i];
                    int k = Array.IndexOf(loop, c.D);
                    Assert.InRange(k, 1, loop.Length - 2);
                    var tangent = loop[k + 1]!.Value - loop[k - 1]!.Value;
                    Assert.InRange(Math.Abs(Cos(c.D - c.C, tangent)), 0, .0001f);
                    foreach (var direction in directions)
                        Assert.InRange(Cos(c.B - c.A, direction), -.5001f, -.4999f);
                    directions.Add(c.B - c.A);
                    Assert.All(arm.Path.Curve, p => Assert.True(float.IsFinite(p!.Value.LengthSquared())));
                }
            }
        }
    }

    private static void CheckBands(MaskContours plan, MaskTrim trim, MaskSpine.Join[] joins)
    {
        var bands = new MaskBands(plan, trim, joins);
        Assert.Equal(3, bands.AroundMask.Length);
        Assert.Equal(2, bands.AroundEyes.Length);
        foreach (var line in bands.AroundMask.Concat(bands.AroundEyes))
        {
            Assert.Equal(line.Curve[0], line.Curve[^1]);
            Assert.Equal(line.Curve.Length, line.Reference.Length);
            for (int k = 1; k < line.Curve.Length; k++)
                Assert.InRange(Vector3.Distance(line.Curve[k - 1]!.Value, line.Curve[k]!.Value), 0, 3);
        }

        var mesh = new TempleMesh(plan, bands);
        var vertices = mesh.Points.ToHashSet();
        for (int i = 0; i < 2; i++)
        {
            int side = plan.Eyes[i].Side;
            var eye = bands.AroundEyes[i].Curve;
            var rows = bands.Rows[i];
            int top = rows.Count - MaskBands.Bridge;
            Assert.Equal(joins[1].Point, rows[0][2]);
            Assert.Equal(joins[0].Point, rows[top][2]);
            Assert.Equal(joins[1].Branches[i].Curve.Split(.5f).Left.D, rows[0][1]);
            Assert.Equal(joins[0].Branches[i].Curve.Split(.5f).Left.D, rows[top][1]);
            // Compare the actual polygon vertices to the preview at every row.
            foreach (var row in rows)
            {
                Assert.All(row, p => Assert.Contains(p, vertices));
                Assert.Contains(row[1], eye);
                if (row.Length == 3) continue;
                for (int rail = 0; rail < 3; rail++)
                    Assert.Contains(row[rail + 2], bands.AroundMask[rail].Curve);
                for (int col = 3; col <= 4; col++)
                    Assert.Equal(Vector3.Lerp(row[2], row[5], (col - 2) / 3f), row[col]);
            }
            int cheek = rows.FindIndex(r => r[0] == plan.Inner.Marks[side > 0 ? 1 : 6]);
            int brow = rows.FindIndex(r => r[0] == plan.Inner.Marks[side > 0 ? 3 : 4]);
            Assert.True(0 < cheek && cheek < brow && brow < top);
            for (int k = cheek; k <= brow; k++)
            {
                var row = rows[k];
                for (int col = 1; col < 5; col++)
                    Assert.InRange(Vector3.Distance(row[col], Vector3.Lerp(row[0], row[5], col / 5f)), 0, .001f);
            }
            // Check the outgoing tangent on both sides of each pole against
            // the two original boundary tangents at the red attachments.
            int crown = Array.IndexOf(trim.Outer, plan.Outer.Marks[3]);
            while (trim.Outer[crown + 1]!.Value.X > 0) crown++;
            var foreheadTangent = trim.Outer[crown]!.Value - trim.Outer[crown + 1]!.Value;
            foreach (var (pole, mark, step) in new[] { (0, cheek, 1), (top, brow, -1) })
            {
                var loop = trim.Eyes[i];
                int index = Array.IndexOf(loop, rows[pole][0]);
                var purple = Vector3.Normalize(loop[index + step]!.Value - loop[index]!.Value);
                var green = pole == 0 ? side * Vector3.UnitX : side * Vector3.Normalize(foreheadTangent);
                var direction = Vector3.Normalize(3 * purple + 2 * green);
                var rail = bands.AroundMask[0].Curve;
                int at = pole == 0 ? (i == 0 ? 0 : rail.Length - 1) : (rail.Length - 1) / 2;
                var first = rail[at + side * step]!.Value - rows[pole][2];
                Assert.True(Vector3.Dot(Vector3.Normalize(first), direction) > .99f);
                float span = Vector3.Distance(rows[pole][2], rows[mark][2]);
                Assert.InRange(first.Length() * Math.Abs(mark - pole) * 8 / span, .90f, 1.10f);
            }
            // In front view each bridge divider must stay between the
            // ridge and its eye opening, including at the narrowest cut.
            for (int step = 2; step <= 8; step++)
            {
                float y = float.Lerp(joins[1].Point.Y, joins[0].Point.Y, step / 10f);
                float Nearest(Vector3?[] line)
                {
                    float nearest = float.PositiveInfinity;
                    for (int k = 1; k < line.Length; k++)
                    {
                        var a = line[k - 1]!.Value;
                        var b = line[k]!.Value;
                        if ((a.Y < y) == (b.Y < y)) continue;
                        float x = float.Lerp(a.X, b.X, (y - a.Y) / (b.Y - a.Y));
                        nearest = Math.Min(nearest, x * side);
                    }
                    return nearest;
                }
                float mid = Nearest(eye);
                Assert.True(Nearest(plan.Spine!.Ridge.Curve) < mid && mid < Nearest(trim.Eyes[i]),
                    $"Bridge crossing on side {side} at step {step}");
            }
            int temple = plan.Eyes[i].Side > 0 ? 2 : 5;
            var a = plan.Inner.Marks[temple]!.Value;
            var b = plan.Outer.Marks[temple]!.Value;
            for (int j = 1; j < 5; j++)
            {
                var line = j == 1 ? eye : bands.AroundMask[j - 2].Curve;
                var station = Vector3.Lerp(a, b, j / 5f);
                Assert.Contains(line, p => Vector3.Distance(station, p!.Value) < .001f);
            }
        }
    }

    [Fact]
    public void TrimAndInspectMaskOutlines()
    {
        var plan = ColoredPhantom();
        var stages = new MaskStages(new SoftwareImagePipeline().CreateImage(), plan, () => { });
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform())
            .AddSingleton<Xui.Core.DI.IDeviceInfo>(new TestDeviceInfo()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 430, 680),
            Content = new Border { BackgroundColor = Xui.Core.Canvas.Colors.White, Content = new Xui.ToolKit.UI.Design.DesignSystemView(stages) } };
        var doc = new SVGDocument { Content = window.RootView, Size = (430, 680), FontUris = Xui.Core.Fonts.Inter.URIs };
        void Click(int i)
        {
            var controls = stages[1];
            var button = (Xui.ToolKit.UI.Widgets.Button)controls[controls.Count - 1][i];
            Assert.True(button.Frame.Width > 50);
            button.Clicked!();
        }
        Assert.Contains("10 mm toward the eyes", doc.ToSVG());
        Assert.Contains("Next", doc.ToSVG());
        Click(1);
        string trim = Render(doc, "MaskTrim");
        Assert.Contains("Bridge cutout", trim);
        Assert.Contains("Nose pads", trim);
        Assert.Contains("50%", trim);
        Assert.Contains("75%", trim);
        Assert.DoesNotContain(">NI<", trim);
        Assert.DoesNotContain("#939DAA", trim);
        Assert.Equal(1, trim.AsSpan().Count("#FFDC48"));
        Assert.DoesNotContain("#FF414B", trim);
        Assert.DoesNotContain("#B8BCC3", trim);
        void Touch(TouchPhase phase, int x, int y, int id = 1)
        {
            var touch = new TouchEventRef([new Touch { Index = id, Phase = phase, Position = new(x, y) }]);
            window.OnTouch(ref touch);
        }
        int y = (int)stages[1][1].LocalToGlobal(stages[1][1].Frame.Center).Y;
        Touch(TouchPhase.Start, 215, y);
        Touch(TouchPhase.Move, 407, y);
        Touch(TouchPhase.End, 407, y);
        Assert.Contains("100%", doc.ToSVG());
        Click(1);
        string raw = Render(doc, "MaskOutlines");
        Assert.Contains("3 bands around the mask · 2 per eye", raw);
        Assert.DoesNotContain("quads", raw);
        Assert.Contains("<image", raw);
        foreach (string mark in new[] { "RTI", "RTO", "LTI", "LTO", "RJ", "LJ" })
            Assert.DoesNotContain($">{mark}<", raw);
        static void AssertOutlinesAndCenterline(string svg)
        {
            Assert.DoesNotContain("stroke=\"#0F1E2E\"", svg);
            Assert.Contains("stroke=\"#3FEAD6\" stroke-width=\"0.8\"", svg);
            Assert.Contains("stroke=\"#FAA8FF\" stroke-width=\"0.8\"", svg);
            Assert.DoesNotContain("#DFE6EE", svg);
            Assert.DoesNotContain("#939DAA", svg);
            Assert.Contains("stroke=\"#FF414B\"", svg);
            Assert.Contains("stroke=\"#FFDC48\"", svg);
            Assert.DoesNotContain("fill=\"#FF414B\"", svg);
            Assert.DoesNotContain("fill=\"#FFDC48\"", svg);
        }
        AssertOutlinesAndCenterline(raw);
        // Each closed outline is stroked once in its own color.
        Assert.Equal(4, raw.AsSpan().Count("#3FEAD6"));
        Assert.Equal(4, raw.AsSpan().Count("#FAA8FF"));
        // Only the yellow spine and four red arms remain.
        Assert.Equal(1, raw.AsSpan().Count("#FFDC48"));
        Assert.Equal(4, raw.AsSpan().Count("#FF414B"));
        var viewer = Assert.IsType<MaskReview>(stages[0]);
        var center = viewer.LocalToGlobal(viewer.Frame.Center);
        int cx = (int)center.X, cy = (int)center.Y;
        Click(1);
        var polygons = Render(doc, "MaskQuads");
        Assert.Contains("Mask surface · 372 quads", polygons);
        Assert.Contains("Back to bands", polygons);
        Assert.Contains("<image", polygons);
        Assert.DoesNotContain("#3FEAD6", polygons);
        Assert.DoesNotContain("#FAA8FF", polygons);
        Click(1);
        static string MeshImage(string svg) => svg.Split('\n').Single(line => line.Contains("<image "));
        var relaxed = Render(doc, "MaskRelax");
        Assert.Contains("Relax quads", relaxed);
        Assert.Contains("3 mm", relaxed);
        Assert.Contains("Rim and eyes", relaxed);
        SetSlider(1, 100);
        var maximum = Render(doc, "MaskRelaxMax");
        Assert.NotEqual(MeshImage(relaxed), MeshImage(maximum));
        Assert.Contains("20 mm", maximum);
        Assert.Contains("Max shift", maximum);
        Click(1);
        Assert.Contains("within 0.5 mm", Render(doc, "MaskFit"));
        void TapButton(string label)
        {
            var controls = stages[1];
            var row = controls[controls.Count - 1];
            var button = Enumerable.Range(0, row.Count).Select(i => (Xui.ToolKit.UI.Widgets.Button)row[i])
                .Single(b => b.Text == label);
            var p = button.LocalToGlobal(button.Frame.Center);
            Touch(TouchPhase.Start, (int)p.X, (int)p.Y);
            Touch(TouchPhase.End, (int)p.X, (int)p.Y);
        }
        TapButton("Smooth mesh");
        var smooth = Render(doc, "MaskSmooth");
        Assert.Contains("Mesh smooth", smooth);
        Assert.Contains("75%", smooth);
        TapButton("Preview on face");
        var preview = Render(doc, "MaskOnFace");
        Assert.Contains("Mask on scan · 75% smoothing", preview);
        Assert.DoesNotContain("Back to fit", preview);
        var rgba = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "MaskOnFace.png"), out int width, out _);
        AssertWhiteQuads("MaskOnFace", 100, 450);
        // The middle of the synthetic forehead sits ahead of the fitted brow.
        int brow = 4 * (210 * width + width / 2);
        Assert.True(rgba[brow] > 150 && rgba[brow] >= rgba[brow + 2]);
        TapButton("Show clipping");
        Assert.Contains("Skin hides parts", Render(doc, "MaskOnFaceClipped"));
        var clipped = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "MaskOnFaceClipped.png"), out _, out _);
        Assert.True(clipped[brow + 2] - clipped[brow] > 80);
        TapButton("Full overlay");
        Assert.Contains("Show clipping", doc.ToSVG());
        TapButton("Edit smoothing");
        Assert.Contains("75%", doc.ToSVG());
        SetSlider(1, 0);
        Assert.Contains("0%", doc.ToSVG());
        TapButton("Preview on face");
        Assert.Contains("Mask on scan · 0% smoothing", doc.ToSVG());
        TapButton("Edit smoothing");
        Assert.Contains("0%", doc.ToSVG());
        TapButton("Back to fit");
        Assert.Contains("within 0.5 mm", doc.ToSVG());
        Click(0);
        Assert.Contains("20 mm", doc.ToSVG());
        Click(0);
        Assert.Contains("372 quads", doc.ToSVG());
        Touch(TouchPhase.Start, cx - 40, cy);
        Touch(TouchPhase.Start, cx + 40, cy, 2);
        Touch(TouchPhase.Move, cx + 120, cy, 2);
        Assert.Equal(2, (double)viewer.Zoom, 3);
        Touch(TouchPhase.Move, cx + 40, cy, 2);
        Touch(TouchPhase.End, cx + 40, cy, 2);
        Touch(TouchPhase.End, cx - 40, cy);
        Touch(TouchPhase.Start, cx - 50, cy);
        Touch(TouchPhase.Move, cx + 55, cy + 35);
        Touch(TouchPhase.End, cx + 55, cy + 35);
        string rotated = Render(doc, "MaskQuadsSide");
        Assert.NotEqual(polygons, rotated);
        Click(0);
        string side = Render(doc, "MaskOutlinesSide");
        Assert.NotEqual(raw, side);
        AssertOutlinesAndCenterline(side);
        Assert.Contains("3 bands around the mask", side);
        Click(0);
        Assert.Contains("100%", doc.ToSVG());

        // Inspect the long pad return at the settings from device review.
        void SetSlider(int index, int percent)
        {
            var slider = stages[1][index];
            var middle = slider.LocalToGlobal(slider.Frame.Center);
            int x = (int)Math.Round((double)(middle.X + (slider.Frame.Width - 24) * (percent - 50) / 100));
            Touch(TouchPhase.Start, (int)middle.X, (int)middle.Y);
            Touch(TouchPhase.Move, x, (int)middle.Y);
            Touch(TouchPhase.End, x, (int)middle.Y);
        }
        SetSlider(1, 98);
        SetSlider(2, 76);
        // Undo the previous orbit and turn toward the wearer's left pad.
        Touch(TouchPhase.Start, cx + 80, cy);
        Touch(TouchPhase.Move, cx - 80, cy - 85);
        Touch(TouchPhase.End, cx - 80, cy - 85);
        Touch(TouchPhase.Start, cx - 40, cy);
        Touch(TouchPhase.Start, cx + 40, cy, 2);
        Touch(TouchPhase.Move, cx + 160, cy, 2);
        Touch(TouchPhase.End, cx + 160, cy, 2);
        Touch(TouchPhase.End, cx - 40, cy);
        var pads = Render(doc, "MaskPadTrail");
        Assert.Contains("98%", pads);
        Assert.Contains("76%", pads);
        Assert.Contains("#39F37C", pads);
        Click(1);
        var detail = Render(doc, "MaskOutlinesNose");
        AssertOutlinesAndCenterline(detail);
        Assert.DoesNotContain(">NI<", detail);
        Click(1);
        var rawNose = Render(doc, "MaskQuadsNose");
        Assert.Contains("372 quads", rawNose);
        Click(1);
        var relaxedNose = Render(doc, "MaskRelaxNose");
        Assert.Contains("20 mm", relaxedNose);
        Assert.NotEqual(MeshImage(rawNose), MeshImage(relaxedNose));
        Click(1);
        Assert.Contains("within 0.5 mm", Render(doc, "MaskFitNose"));
        TapButton("Smooth mesh");
        doc.ToSVG();
        SetSlider(1, 75);
        doc.ToSVG();
        var orbit = (viewer.Yaw, viewer.Pitch, viewer.Zoom);
        TapButton("Preview on face");
        Assert.Contains("Mask on scan · 75% smoothing", Render(doc, "MaskOnFaceNose"));
        Assert.Equal(orbit, (viewer.Yaw, viewer.Pitch, viewer.Zoom));
        TapButton("Edit smoothing");
        doc.ToSVG();
        TapButton("Back to fit");
        doc.ToSVG();
        Click(0);
        doc.ToSVG();
        Click(0);
        doc.ToSVG();
        Click(0);
        AssertOutlinesAndCenterline(doc.ToSVG());
        Click(0);
        doc.ToSVG();
        SetSlider(2, 0);
        Assert.Contains("0%", doc.ToSVG());
        Click(1);
        AssertOutlinesAndCenterline(Render(doc, "MaskOutlinesNoPad"));
    }

    private static MaskContours ColoredPhantom()
    {
        var model = HeadFit.Phantom.Create();
        // Paint a synthetic target with warm cheeks and a cool forehead.
        // Leave the first frame uncolored to check that it cannot darken the blend.
        foreach (var frame in model.Frames.Skip(1))
        for (int i = 0; i < frame.Samples.Length; i++)
        {
            var point = frame.Samples[i];
            uint color = point.Position.Y > 35 ? 0xFF5595CBu : 0xFFE2A076u;
            frame.Samples[i] = point with { Color = color };
        }
        return MaskContours.Build(model);
    }

    [Fact]
    public void ReviewFusedSplinesAndInspectInProfile()
    {
        var plan = ColoredPhantom();
        Assert.True(plan.Complete);
        var colors = plan.Surface.Colors!;
        Assert.Contains(colors, c => Vector4.Distance(c, new(226, 160, 118, 1)) < .01f);
        Assert.Contains(colors, c => Vector4.Distance(c, new(85, 149, 203, 1)) < .01f);
        Assert.All(plan.Inner.Marks, p => Assert.NotNull(p));
        Assert.All(plan.Outer.Marks, p => Assert.NotNull(p));
        Assert.NotEmpty(plan.Ridge);
        foreach (int i in new[] { 1, 6 })
        {
            Assert.Equal(-25, plan.Inner.Marks[i]!.Value.Y);
            Assert.Equal(-45, plan.Outer.Marks[i]!.Value.Y);
        }
        AssertRidgeOffsets(plan, 20);
        Assert.True(plan.Inner.Marks[0]!.Value.Y > plan.Outer.Marks[0]!.Value.Y);
        Assert.InRange(plan.Inner.Marks[0]!.Value.Y, -6, 8);
        Assert.InRange(plan.Outer.Marks[0]!.Value.Y, -30, -10);
        foreach (int i in new[] { 2, 5 })
            Assert.True(plan.Inner.Marks[i]!.Value.Z > plan.Outer.Marks[i]!.Value.Z);
        foreach (var rim in new[] { plan.Inner, plan.Outer })
        {
            Assert.Equal(7, rim.Marks.Length);
            Assert.Equal(rim.Curve[0], rim.Curve[^1]);
            Assert.All(rim.Marks, p => Assert.Contains(p, rim.Curve));
            Assert.DoesNotContain(null, rim.Curve);
            Assert.Equal(rim.Curve.Length, rim.Snapped.Length);
            Assert.True(rim.Snapped.Count(p => p.HasValue) > .9 * rim.Snapped.Length);
            Assert.Contains(rim.Curve.Zip(rim.Snapped), pair => pair.Second is { } skin &&
                Vector3.Distance(pair.First!.Value, skin) > 2);
            // Verify a free span against its four 3D control points.
            var start = rim.Marks[3]!.Value;
            var end = rim.Marks[4]!.Value;
            var b = plan.Handles.Single(h => h.Anchor == start && h.Control.X < start.X).Control;
            var c = plan.Handles.Single(h => h.Anchor == end && h.Control.X > end.X).Control;
            int begin = Array.IndexOf(rim.Curve, start), count = Array.IndexOf(rim.Curve, end) - begin;
            int mid = count / 2;
            float t = (float)mid / count;
            var ab = Vector3.Lerp(start, b, t);
            var bc = Vector3.Lerp(b, c, t);
            var cd = Vector3.Lerp(c, end, t);
            var expected = Vector3.Lerp(Vector3.Lerp(ab, bc, t), Vector3.Lerp(bc, cd, t), t);
            Assert.InRange(Vector3.Distance(expected, rim.Curve[begin + mid]!.Value), 0, .001f);
        }
        Assert.Equal(30, plan.Handles.Length);
        var spans = plan.Inner.Crossings.Select(range => plan.Inner.Curve[range]).ToArray();
        Assert.Equal(3, spans.Length);
        Assert.Equal(plan.Inner.Marks[0], spans[0][0]);
        Assert.Equal(plan.Eyes.Single(e => e.Side == 1).Junction, spans[0][^1]);
        Assert.Equal(plan.Inner.Marks[3], spans[1][0]);
        Assert.Equal(plan.Inner.Marks[4], spans[1][^1]);
        Assert.Equal(plan.Eyes.Single(e => e.Side == -1).Junction, spans[2][0]);
        Assert.Equal(plan.Inner.Marks[0], spans[2][^1]);
        Assert.Equal(4, plan.NoseGuides.Length);
        Assert.Equal(2, plan.Eyes.Length);
        var surfaceProfile = new SurfaceProfile(plan.Surface);
        foreach (var eye in plan.Eyes)
        {
            var cheek = plan.Inner.Marks[eye.Side > 0 ? 1 : 6]!.Value;
            var brow = plan.Inner.Marks[eye.Side > 0 ? 3 : 4]!.Value;
            var nose = plan.Inner.Marks[0]!.Value;
            var junction = eye.Junction!.Value;
            var cut = plan.NoseGuides.Single(g => g.Side == eye.Side && !g.IsPad);
            Assert.Equal(brow, cut.Curve[0]);
            Assert.Equal(junction, cut.Curve[^1]);
            var top = plan.Ridge.Single(p => p is { } v && v.Y == brow.Y)!.Value;
            var virtualPoint = (top + 2 * nose) / 3;
            Assert.InRange(Vector3.Distance(cut.Center, virtualPoint + 3 * eye.Side * Vector3.UnitX), 0, .001f);
            var along = Vector3.Normalize(top - nose);
            Assert.InRange(Vector3.Distance(cut.FirstHandle, cut.Center + 6 * along), 0, .001f);
            Assert.InRange(Vector3.Distance(cut.SecondHandle, cut.Center - 3 * along), 0, .001f);
            var pad = plan.NoseGuides.Single(g => g.Side == eye.Side && g.IsPad);
            Assert.True(eye.Side * (pad.Center.X - junction.X) > 0);
            Assert.Equal(10, Vector3.Distance(pad.Center, pad.Origin!.Value), 4);
            Assert.InRange(Vector3.Distance(pad.Center, surfaceProfile.Snap(pad.Center)!.Value), 0, .1f);
            Assert.Equal(cut.Curve[^1], pad.Curve[0]);
            var redEnd = Vector3.Normalize(junction - cut.Curve[^2]!.Value);
            var greenStart = Vector3.Normalize(pad.Curve[1]!.Value - junction);
            Assert.True(Vector3.Dot(redEnd, greenStart) > .99f);
            Assert.Equal(cheek, pad.Curve[^1]);
            var incomingPad = Vector3.Normalize(pad.Center - pad.FirstHandle);
            var outgoingPad = Vector3.Normalize(pad.SecondHandle - pad.Center);
            Assert.True(Vector3.Dot(incomingPad, outgoingPad) > .9999f);
            var cheekIn = Vector3.Normalize(cheek - pad.EndHandle);
            var cheekOut = Vector3.Normalize(eye.Loop[Array.IndexOf(eye.Loop, cheek) + 1]!.Value - cheek);
            Assert.True(Vector3.Dot(cheekIn, cheekOut) > .999f);
            Vector3 Toward(Vector3 point, int sign) => plan.Handles.Single(h =>
                h.Anchor == point && (h.Control.X - point.X) * sign > 0).Control;
            var fromCheek = Toward(cheek, -eye.Side);
            var fromNose = Toward(nose, eye.Side);
            var expected = (cheek + 6 * fromCheek + 12 * fromNose + 8 * nose) / 27;
            Assert.InRange(Vector3.Distance(expected, junction), 0, .001f);
            Assert.Contains(junction, plan.Inner.Curve);
            Assert.Equal(junction, eye.Loop[0]);
            Assert.Equal(junction, eye.Loop[^1]);
            Assert.DoesNotContain(null, eye.Loop);
            Assert.DoesNotContain(nose, eye.Loop);
            Assert.Contains(cheek, eye.Loop);
            Assert.Contains(brow, eye.Loop);
            // The retained cheek span traverses 2/3 of the original cubic
            // in one unit of time. Compare its derivative to the new link.
            var incoming = (2f / 9) * ((fromCheek - cheek) + 4 * (fromNose - fromCheek) + 4 * (nose - fromNose));
            var outgoing = 3 * (Toward(junction, -eye.Side) - junction);
            Assert.InRange(Vector3.Distance(incoming, outgoing), 0, .001f);
            int index = Array.IndexOf(eye.Loop, brow);
            var browHandle = Toward(brow, -eye.Side);
            // The eye return must use the same handle as the forehead,
            // including its length. Verify an interior sample of that cubic.
            int steps = eye.Loop.Length - 1 - index;
            int sample = steps / 3;
            float t = (float)sample / steps, u = 1 - t;
            var onLink = u * u * u * brow + 3 * u * u * t * browHandle
                + 3 * u * t * t * Toward(junction, -eye.Side) + t * t * t * junction;
            Assert.InRange(Vector3.Distance(onLink, eye.Loop[index + sample]!.Value), 0, .001f);
            Assert.True(Vector3.Dot(Vector3.Normalize(eye.Loop[index + 1]!.Value - brow),
                Vector3.Normalize(browHandle - brow)) > .999f);
        }
        Assert.All(plan.Handles, h => Assert.True(Vector3.Distance(h.Anchor, h.Control) > 1));
        foreach (var (rim, divisor) in new[] { (plan.Outer, 5), (plan.Inner, 6) })
        {
            float length = Vector3.Distance(rim.Marks[1]!.Value, rim.Marks[6]!.Value) / divisor;
            var nose = rim.Marks[0]!.Value;
            var controls = plan.Handles.Where(h => h.Anchor == nose).Select(h => h.Control).ToArray();
            Assert.Equal(2, controls.Length);
            Assert.Contains(nose - length * Vector3.UnitX, controls);
            Assert.Contains(nose + length * Vector3.UnitX, controls);
            // Check the free curve on either side of the loop closure.
            Assert.True(Vector3.Normalize(nose - rim.Curve[^2]!.Value).X > .999f);
            Assert.True(Vector3.Normalize(rim.Curve[1]!.Value - nose).X > .999f);
        }
        foreach (var rim in new[] { plan.Outer, plan.Inner })
            foreach (var anchor in rim.Marks)
                Assert.Equal(2, plan.Handles.Count(h => h.Anchor == anchor));
        foreach (var (rim, brow) in new[] { (plan.Outer, false), (plan.Inner, false), (plan.Inner, true), (plan.Outer, true) })
        {
            var leftAnchor = rim.Marks[brow ? 3 : 1]!.Value;
            var rightAnchor = rim.Marks[brow ? 4 : 6]!.Value;
            Assert.Equal(leftAnchor.Y, rightAnchor.Y);
            foreach (int side in new[] { -1, 1 })
            {
                var anchor = side > 0 ? leftAnchor : rightAnchor;
                var temple = rim.Marks[side > 0 ? 2 : 5]!.Value;
                var offsets = plan.Handles.Where(h => h.Anchor == anchor).Select(h => h.Control - anchor).ToArray();
                var outward = Assert.Single(offsets, v => side * v.X > 0);
                var inward = Assert.Single(offsets, v => side * v.X < 0);
                bool tilted = brow && rim == plan.Outer;
                var plane = tilted ? Vector3.Normalize(anchor - plan.Inner.Marks[side > 0 ? 3 : 4]!.Value) : Vector3.UnitY;
                Assert.All(offsets, v => Assert.InRange(Math.Abs(Vector3.Dot(plane, v)), 0, .0001f));
                if (brow)
                {
                    var projectedTemple = temple with { Y = anchor.Y };
                    Assert.Equal(Vector3.Distance(anchor, projectedTemple) / 2, outward.Length(), 3);
                    var hit = surfaceProfile.Over(anchor.X, anchor.Y)!;
                    var (a, b, c) = hit.Face;
                    var w = hit.Barycentric;
                    var nodes = plan.Surface.Nodes;
                    var normal = nodes[a].Normal * w.X + nodes[b].Normal * w.Y + nodes[c].Normal * w.Z;
                    Assert.All(offsets, v => Assert.InRange(Math.Abs(Vector3.Dot(normal, v)), 0, .0001f));
                }
                else
                    Assert.Equal((temple.X - anchor.X) * 2 / 3, outward.X, 3);
                float span = Vector3.Distance(leftAnchor, rightAnchor);
                Assert.Equal(brow ? span / (tilted ? 4 : 3) : 2 * span / 5, inward.Length(), 3);
                Assert.True(Vector3.Dot(Vector3.Normalize(inward), Vector3.Normalize(outward)) < -.99999f);
                float dy = 3 * outward.Y / outward.X;
                float slope = (HeadFit.Phantom.Z(anchor.X + 3, anchor.Y + dy) - HeadFit.Phantom.Z(anchor.X - 3, anchor.Y - dy)) / 6;
                Assert.InRange(Math.Abs(outward.Z / outward.X - slope), 0, .1f);
                int i = Array.IndexOf(rim.Curve, anchor);
                var incoming = Vector3.Normalize(anchor - rim.Curve[i - 1]!.Value);
                var outgoing = Vector3.Normalize(rim.Curve[i + 1]!.Value - anchor);
                Assert.True(Vector3.Dot(incoming, outgoing) > .999f);
                Assert.True(Vector3.Dot(incoming, Vector3.Normalize(outward)) * (brow ? -side : side) > .999f);
            }
        }
        var lower = plan.Outer.Marks[0]!.Value;
        var right = plan.Outer.Curve.TakeWhile(p => p != plan.Outer.Marks[1]);
        var left = plan.Outer.Curve.Reverse().TakeWhile(p => p != plan.Outer.Marks[6]);
        Assert.All(right.Concat(left), p => Assert.True(p!.Value.Y <= lower.Y + .1f));
        var errors = plan.Surface.Active.Select(i => plan.Surface.Nodes[i].Point)
            .Where(p => Math.Abs(p.X) < 49 && Math.Abs(p.Y) < 53)
            .Select(p => Math.Abs(p.Z - HeadFit.Phantom.Z(p.X, p.Y))).Order().ToArray();
        Assert.InRange(errors[(int)(.95 * errors.Length)], 0, .6f);
        var view = new MaskReview(new SoftwareImagePipeline().CreateImage(), plan);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 540), Content = view };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 540), FontUris = Xui.Core.Fonts.Inter.URIs };
        string front = Render(doc, "MaskFront");
        foreach (var color in new[] { "#FFDC48", "#63BCFF", "#49F498", "#3FEAD6", "#FAA8FF", "#878D96", "#DFE6EE", "#FFFFFF" })
            Assert.Contains(color, front);
        foreach (var name in new[] { "LTO", "LTI", "LCO", "LCI", "LBO", "LBI", "RTO", "RTI", "RCO", "RCI", "RBO", "RBI",
            "NI", "NO", "RJ", "LJ" })
            Assert.Contains($">{name}<", front);
        Assert.DoesNotContain("#B8BCC3", front);
        Assert.Contains("#939DAA", front);
        Assert.Contains("#FF414B", front);
        Assert.Contains("#39F37C", front);
        foreach (var removed in new[] { "LG", "RG", "LP", "RP" })
            Assert.DoesNotContain($">{removed}<", front);
        Assert.DoesNotContain(">NIL<", front);
        Assert.DoesNotContain(">NIR<", front);
        var textNodes = System.Xml.Linq.XDocument.Parse(front).Descendants().Where(n => n.Name.LocalName == "text");
        var noseLabel = textNodes.Single(node => node.Value == "NI");
        Assert.Equal(195, (double)noseLabel.Attribute("x")!, 1);
        Assert.InRange((double)noseLabel.Attribute("y")!, 300, 315);
        foreach (var node in textNodes.Where(n => n.Value.StartsWith('L') || n.Value.StartsWith('R')))
        {
            double x = (double)node.Attribute("x")!;
            Assert.True(node.Value.StartsWith('L') ? x > 195 : x < 195);
        }
        var rgba = PngDecoder.LoadRGBA(Path.Combine(AppContext.BaseDirectory, "MaskFront.png"), out _, out _);
        int warm = 0, cool = 0;
        for (int i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i] - rgba[i + 2] > 70) warm++;
            if (rgba[i + 2] - rgba[i] > 80) cool++;
        }
        Assert.True(warm > 15000 && cool > 6000);
        var center = view.LocalToGlobal(view.Frame.Center);
        void Touch(int index, TouchPhase phase, int x)
        {
            var touch = new TouchEventRef([new Touch { Index = index, Phase = phase, Position = new(center.X + x, center.Y) }]);
            window.OnTouch(ref touch);
        }
        Touch(1, TouchPhase.Start, -145);
        Touch(1, TouchPhase.Move, -15);
        Touch(2, TouchPhase.Start, 65);
        Touch(2, TouchPhase.Move, 85);
        Touch(2, TouchPhase.End, 85);
        Touch(1, TouchPhase.End, -15);
        Assert.Equal(60, (double)view.Yaw, 3);
        Assert.Equal(1.25, (double)view.Zoom, 3);
        var profile = Render(doc, "MaskProfile");
        Assert.NotEqual(front, profile);
        Assert.Contains("#878D96", profile);
        // Inspect both direct nose-to-cheek spans up close.
        Touch(1, TouchPhase.Start, 51);
        Touch(1, TouchPhase.Move, -40);
        Touch(2, TouchPhase.Start, 40);
        Touch(2, TouchPhase.Move, 120);
        Touch(2, TouchPhase.End, 120);
        Touch(1, TouchPhase.End, -40);
        Assert.Equal(18, (double)view.Yaw, 3);
        Assert.Equal(2.5, (double)view.Zoom, 3);
        string noseView = Render(doc, "MaskNose");
        foreach (var name in new[] { "RX", "LX", "RNP", "LNP" })
            Assert.Contains($">{name}<", noseView);
        Assert.DoesNotContain(">NI1<", noseView);
        Assert.DoesNotContain(">NI2<", noseView);
        var noseLabels = System.Xml.Linq.XDocument.Parse(noseView).Descendants().Where(n => n.Name.LocalName == "text");
        double LabelX(string name) => (double)noseLabels.Single(n => n.Value == name).Attribute("x")!;
        Assert.True(LabelX("NIR") < LabelX("NI"));
        Assert.True(LabelX("NI") < LabelX("NIL"));
        Assert.Contains(">LJ1<", noseView);
        Assert.Contains(">RJ1<", noseView);
        Assert.Contains(">NO2<", noseView);
        foreach (var color in new[] { "#FAA8FF", "#3FEAD6", "#FFDC48" })
            Assert.Contains(color, noseView);
    }
}
