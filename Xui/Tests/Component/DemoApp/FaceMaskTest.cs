using System.Numerics;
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

public sealed class FaceMaskTest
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

        foreach (int d in new[] { 180, 250 }) Assert.True(sequence.Matches(new(0, 10, d, default)));
        Assert.False(sequence.Matches(new(0, 5, 205, default)));
        Show(0, -10, 179);
        var near = Render(doc, "MaskNear");
        Assert.Contains("move away from camera", near);
        // The two shafts run from the center outward for "away".
        Assert.Contains("M 147.05 195 L 121.05 195", near);
        Assert.Contains("M 242.95 195 L 268.95 195", near);
        Tap();
        Assert.False(sequence.Armed);
        Show(0, -10, 251);
        var far = Render(doc, "MaskFar");
        Assert.Contains("move closer to camera", far);
        Assert.Contains("M 121.05 195 L 147.05 195", far);
        Assert.Contains("M 268.95 195 L 242.95 195", far);
        Tap();
        Assert.False(sequence.Armed);
        foreach (var (yaw, pitch, name) in new[] { (0, -10, "Center"), (-32, 10, "Left"), (32, 10, "Right") })
        {
            Show(yaw == 0 ? 32 : -yaw, pitch, 205);
            Tap();
            Assert.False(sequence.Armed);
            var shot = Show(yaw, pitch, 205);
            string svg = Render(doc, "Mask" + name);
            Assert.Contains(yaw == 0 ? "10° down" : "10° up", svg);
            Assert.Contains("#35F390", svg);
            Assert.Contains("Ready", svg);
            Tap();
            Assert.True(sequence.Armed);
            var pose = guide.Pose!.Value;
            sequence.Add(pose, shot);
            sequence.Add(pose, shot);
            sequence.Add(pose, shot with { Samples = [], DepthTimestamp = ++time });
            sequence.Add(pose with { DistanceMm = 300 }, shot with { DepthTimestamp = ++time });
            Assert.Equal(1, sequence.Progress);
            for (int j = 1; j < 5; j++) sequence.Add(pose, shot with { DepthTimestamp = ++time });
            Assert.False(sequence.Armed);
        }
        Assert.Equal(15, sequence.Model.Frames.Length);
    }

    [Fact]
    public void PrivateMaskReplay()
    {
        if (Environment.GetEnvironmentVariable("XUI_PRIVATE_FACE_MODEL") is not { Length: > 0 } file) return;
        var plan = MaskContours.Build(FaceModelFile.Load(file));
        Assert.All(plan.Inner.Marks, p => Assert.NotNull(p));
        Assert.All(plan.Outer.Marks, p => Assert.NotNull(p));
        Assert.True(plan.Complete);
        Assert.True(plan.Surface.Active.Count(i => plan.Surface.Colors![i].W > 0) > plan.Surface.Active.Length * .8);
    }

    [Fact]
    public void ReviewFusedSplinesAndInspectInProfile()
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
        var plan = MaskContours.Build(model);
        Assert.True(plan.Complete);
        var colors = plan.Surface.Colors!;
        Assert.Contains(colors, c => Vector4.Distance(c, new(226, 160, 118, 1)) < .01f);
        Assert.Contains(colors, c => Vector4.Distance(c, new(85, 149, 203, 1)) < .01f);
        Assert.All(plan.Inner.Marks, p => Assert.NotNull(p));
        Assert.All(plan.Outer.Marks, p => Assert.NotNull(p));
        Assert.NotEmpty(plan.Ridge);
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
            Assert.True(rim.Curve.Count(p => p.HasValue) > .9 * rim.Curve.Length);
        }
        // The lower two bridge handles are shared with the outer rim.
        Assert.Equal(42, plan.Handles.Length);
        Assert.All(plan.Handles, h => Assert.True(Vector3.Distance(h.Anchor, h.Control) > 1));
        foreach (var rim in new[] { plan.Outer, plan.Inner })
            foreach (var anchor in rim.Marks)
                Assert.True(plan.Handles.Count(h => h.Anchor == anchor) >= 2);
        Assert.True(plan.Bridge.Vertices.Count(v => v) > 100);
        foreach (var rail in new[] { plan.Bridge.Left, plan.Bridge.Right })
        {
            Assert.Contains(rail[0], plan.Inner.Marks);
            Assert.Equal(plan.Outer.Marks[0], rail[^1]);
            Assert.Contains(rail, p => p.HasValue && plan.Inner.Curve.Contains(p) && p != rail[0]);
            var last = Vector3.Normalize(rail[^1]!.Value - rail[^2]!.Value);
            Assert.True(Math.Abs(last.Y) < .15f);
        }
        Assert.Contains(plan.Outer.Curve, p => p is { } v &&
            Math.Abs(v.X - plan.Outer.Marks[0]!.Value.X) < 9 && v.Y > plan.Outer.Marks[0]!.Value.Y + 2);
        var errors = plan.Surface.Active.Select(i => plan.Surface.Nodes[i].Point)
            .Where(p => Math.Abs(p.X) < 49 && Math.Abs(p.Y) < 53)
            .Select(p => Math.Abs(p.Z - HeadFit.Phantom.Z(p.X, p.Y))).Order().ToArray();
        Assert.InRange(errors[(int)(.95 * errors.Length)], 0, .6f);
        var view = new MaskReview(new SoftwareImagePipeline().CreateImage(), plan);
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 540), Content = view };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 540), FontUris = Xui.Core.Fonts.Inter.URIs };
        string front = Render(doc, "MaskFront");
        foreach (var color in new[] { "#FFDC48", "#63BCFF", "#49F498", "#3FEAD6", "#FAA8FF", "#878D96" })
            Assert.Contains(color, front);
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
    }
}
