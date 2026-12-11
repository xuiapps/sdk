using Microsoft.Extensions.DependencyInjection;
using Xui.Core.Abstract;
using Xui.Core.Actual;
using Xui.Runtime.Test.Actual;
using Xui.Apps.DemoApp.Examples;
using Xui.Apps.DemoApp.Pages.Canvas.Tests;
using Xui.Core.UI;
using Xui.Runtime.Software;

namespace Xui.Tests.DemoApp.Example;

public class SoftwareGalleryTest
{
    public static IEnumerable<object[]> Views() =>
        typeof(StarTest).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(StarTest).Namespace && typeof(View).IsAssignableFrom(t)
                && t.IsPublic && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) is not null)
            .Concat([typeof(NestedStacksExample), typeof(TextLayoutExample), typeof(TextMetricsExample),
                typeof(ViewCollectionAlignmentExample), typeof(AnimatedHeartExample)])
            .OrderBy(t => t.Name).Select(t => new object[] { t });

    internal static void CaptureSnapshot(string name, View view, TimeSpan time)
    {
        if (Environment.GetEnvironmentVariable("XUI_PNG_SNAPSHOTS") is not { Length: > 0 } root)
            return;

        var size = new Xui.Core.Math2D.Size(600, 400);
        using var context = new SoftwareContext(600, 400) { Fonts = new(Xui.Core.Fonts.Inter.URIs) };
        var frame = new LayoutFrameContext(TimeSpan.Zero, time, context, context, default);
        var update = new LayoutUpdate(LayoutPass.Animate | LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
            new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
            new ArrangeConstraints(size, default, (0, 0)));
        LayoutMeasurements measurements = default;
        view.Update(in frame, in update, ref measurements);
        var folder = Path.Combine(root, "Component", "DemoApp", "Snapshots");
        Directory.CreateDirectory(folder);
        using var stream = File.Create(Path.Combine(folder, name + ".png"));
        context.SavePng(stream);
    }

    [Theory]
    [MemberData(nameof(Views))]
    public void RenderViewToBitmap(Type type)
    {
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 600, 400), SafeArea = new(0, 0, 600, 400),
            Content = (View)Activator.CreateInstance(type)! };
        var document = new SVGDocument { Content = window.RootView, Size = (600, 400),
            FontSource = Xui.Core.Fonts.Inter.Source };
        using var output = new MemoryStream();
        document.WritePng(output);
        if (Environment.GetEnvironmentVariable("XUI_PNG_SNAPSHOTS") is { Length: > 0 } root)
        {
            var folder = Path.Combine(root, "Gallery");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, type.Name + ".png"), output.ToArray());
        }
        output.Position = 0;
        var pixels = PngDecoder.LoadRGBA(output, out int width, out int height);
        Assert.Equal((600, 400), (width, height));
        Assert.Contains(pixels, b => b != 0);
        if (type == typeof(RainbowTextFillTest))
        {
            // In the 600x400 fixture, Inter Bold composes the i from two outlines.
            byte Alpha(int y) => pixels[(y * width + 217) * 4 + 3];
            Assert.Equal(255, (int)Alpha(162)); // dot
            Assert.Equal(0, (int)Alpha(174));   // gap
            Assert.Equal(255, (int)Alpha(210)); // stem
        }
    }
}
