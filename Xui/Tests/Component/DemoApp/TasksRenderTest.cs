using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.Tasks;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Software;
using Xui.Runtime.Test.Actual;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Tests.DemoApp;

public class TasksRenderTest
{
    [Fact]
    public void OpenShoppingTripAndPackAnItem()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var book = new TaskBook(Path.Combine(dir.FullName, "tasks.json"));
            var trip = book.Add("Saturday market", TaskProfile.Shopping);
            book.AddStep(trip.Id, "Lemons", "3", "Produce");
            book.AddStep(trip.Id, "Oat milk", "1 L", "Dairy");
            var page = new TasksExample(book);
            var root = new ThemeRoot { Content = new Border { BackgroundColor = Xui.Core.Canvas.Colors.White, Content = page } };
            Find(page, "Saturday market")!.Clicked!();
            Find(page, "○  Oat milk  1 L")!.Clicked!();
            var size = new Size(390, 844);
            using var stream = new MemoryStream();
            using (var ctx = new SvgDrawingContext(size, stream, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
            {
                var frame = new LayoutFrameContext(default, default, ctx, ctx, default);
                var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                    new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
                    new ArrangeConstraints(size, default, (0, 0)));
                LayoutMeasurements measurements = default;
                root.Update(in frame, in update, ref measurements);
            }
            stream.Position = 0;
            var svg = XDocument.Load(stream);
            Assert.Contains(svg.Descendants(), e => e.Name.LocalName == "text" && e.Value == "1 of 2 packed");
            Assert.Contains(svg.Descendants(), e => e.Name.LocalName == "text" && e.Value == "Packed");
            svg.Save(Path.Combine(AppContext.BaseDirectory, "Tasks.Shopping.svg"));
            var document = new SVGDocument { Content = root, Size = size, FontSource = Xui.Core.Fonts.Inter.Source };
            using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "Tasks.Shopping.png"));
            document.WritePng(png);
        }
        finally { dir.Delete(true); }
    }

    private static Button? Find(View view, string text)
    {
        if (view is Button button && button.Text == text) return button;
        for (int i = 0; i < view.Count; i++)
            if (Find(view[i], text) is Button match) return match;
        return null;
    }

    private sealed class ThemeRoot : global::Example
    {
        private readonly XuiDesignSystem theme = new(new XuiDesignSystemOptions { PrimaryHue = 255 }, new TestDeviceInfo());
        public override object? GetService(Type type) => type == typeof(IDesignSystem) ? theme : base.GetService(type);
    }
}
