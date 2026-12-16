using Xui.Apps.DemoApp.Pages.Archery;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class SwitchyardStoryboardTest
{
    [Fact]
    public void RenderOneShotToSvgAndPng()
    {
        const int width = 1600, height = 620;
        using var svg = new MemoryStream();
        using (var canvas = new SvgDrawingContext((width, height), svg, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
            Draw(canvas);

        using var bitmap = new SoftwareContext(width, height) { Fonts = new(Xui.Core.Fonts.Inter.URIs) };
        Draw(bitmap);
        using var png = new MemoryStream();
        bitmap.SavePng(png);
        png.Position = 0;
        var pixels = PngDecoder.LoadRGBA(png, out int w, out int h);
        Assert.Equal((width, height), (w, h));
        // At this height the gate interiors are clear of the signals and the arrow.
        for (int panel = 0; panel < 3; panel++)
            for (int gate = 0; gate < 3; gate++)
            {
                int x = 33 + 528 * panel + 180 + 100 * gate;
                int index = (400 * width + x) * 4;
                bool solidGate = pixels[index] == 0x85 && pixels[index + 1] == 0x58 && pixels[index + 2] == 0x40;
                Assert.Equal(panel == 0 || (panel == 1 && gate > 0), solidGate);
            }
        string path = Path.Combine(AppContext.BaseDirectory, "ArcherRange.Switchyard.Storyboard");
        File.WriteAllBytes(path + ".svg", svg.ToArray());
        File.WriteAllBytes(path + ".png", png.ToArray());
    }

    private static void Draw(IContext ctx)
    {
        void Text(int x, int y, string value, int size, uint color = 0x193E38FF, bool bold = false)
        {
            ctx.SetFont(new Font(size, "Inter", bold ? FontWeight.Bold : FontWeight.Normal));
            ctx.TextBaseline = TextBaseline.Alphabetic;
            ctx.SetFill(new Color(color));
            ctx.FillText(value, (x, y));
        }

        ctx.SetFill(new Color(0xFAF6EAFF));
        ctx.FillRect((0, 0, 1600, 620));
        ctx.SetFill(new Color(0x193E38FF));
        ctx.FillRect((0, 0, 1600, 125));
        Text(35, 35, "XUI   /   PHYSICS FIELD NOTES     •     SWITCHYARD", 17, 0xB8D5BEFF);
        Text(33, 94, "One arrow opens the Switchyard", 48, 0xFFF5DBFF, true);

        var game = new RangeGame(RangeLevel.Switchyard);
        (string Title, string Caption)[] panels = [
            ("Line up the signals", "Three solid gates block the route."),
            ("Cross signal one", "The first gate is gone. The arrow flies on."),
            ("Clear the yard", "Three gates gone. Five arrows to spare.")
        ];
        for (int i = 0; i < panels.Length; i++)
        {
            if (i == 1) game.Shoot(new(16, 4.8f));
            int steps = i switch { 1 => 100, 2 => 300, _ => 0 };
            for (int tick = 0; tick < steps; tick++) game.Step();
            int x = 33 + 528 * i;
            Text(x, 181, $"0{i + 1}", 22, 0xAC4628FF, true);
            Text(x + 48, 181, panels[i].Title, 27, bold: true);
            ctx.Save();
            ctx.Translate((x, 210));
            var size = new Size(480, 300);
            var frame = new LayoutFrameContext(default, default, ctx, ctx, default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
                new ArrangeConstraints(size, default, (0, 0)));
            LayoutMeasurements measurements = default;
            new ArcherRange(game).Update(in frame, in update, ref measurements);
            ctx.Restore();
            ctx.SetStroke(new Color(0x193E38FF));
            ctx.LineWidth = 2;
            ctx.StrokeRect((x, 210, 480, 300));
            Text(x, 554, panels[i].Caption, 19);
            if (i == panels.Length - 1) continue;
            ctx.BeginPath();
            ctx.MoveTo((x + 488, 360)); ctx.LineTo((x + 516, 360));
            ctx.MoveTo((x + 508, 352)); ctx.LineTo((x + 516, 360)); ctx.LineTo((x + 508, 368));
            ctx.SetStroke(new Color(0x2B7567FF));
            ctx.LineWidth = 3;
            ctx.Stroke();
        }
    }
}
