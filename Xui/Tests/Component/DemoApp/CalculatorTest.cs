using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.Calculator;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Tests.DemoApp;

public class CalculatorTest
{
    [Theory]
    [InlineData("2 + 3 × 4 =", "14")]
    [InlineData("2 ^ 3 ^ 2 =", "512")]
    [InlineData("− 2 ^ 2 =", "-4")]
    [InlineData("( 2 + 3 ) ( 4 − 1 ) =", "15")]
    [InlineData("sin 3 0 ) =", "0.5")]
    [InlineData("Angle cos π ) =", "-1")]
    [InlineData("2 5 % × 8 0 =", "20")]
    [InlineData("9 ÷ 0 =", "Undefined")]
    [InlineData("√ − 1 ) =", "Undefined")]
    [InlineData("1 + = 2 =", "3")]
    [InlineData("3 . . 4 ⌫ 2 + 1 =", "4.2")]
    [InlineData("1 ÷ 4 = × 8 =", "2")]
    [InlineData("9 + 1 = 7 =", "7")]
    public void KeySequences(string sequence, string result)
    {
        var state = new CalculatorState();
        foreach (var key in sequence.Split(' ')) state.Press(key);
        Assert.Equal(result, state.Display);
    }

    [Theory]
    [InlineData(false, 450)]
    [InlineData(true, 605)]
    [InlineData(false, 820)]
    [InlineData(true, 820)]
    public void RenderKeypad(bool scientific, int height)
    {
        var page = new CalculatorExample();
        var root = new ThemeRoot { Content = page };
        void Tap(string text) => Find(page, text)!.Clicked!();
        if (scientific) { Tap("Scientific"); Tap("sin"); Tap("3"); Tap("0"); Tap(")"); }
        else { Tap("1"); Tap("2"); Tap("×"); Tap("8"); }
        Tap("=");
        var size = new Size(360, height);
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
        Assert.Contains(svg.Descendants(), e => e.Name.LocalName == "text" && e.Value == (scientific ? "0.5" : "96"));
        var equals = Find(page, "=")!.Frame;
        Assert.Equal(Find(page, "+")!.Frame.X, equals.X);
        Assert.True(Find(page, "0")!.Frame.Width > equals.Width * 1.9f);
        Assert.True(equals.Height >= 44 && equals.Width >= 44 && equals.Bottom <= size.Height);
        Assert.Equal(scientific, Find(page, "sin") != null);
        Assert.InRange(Math.Abs((double)equals.Bottom - (height - 12)), 0, .01);
        foreach (var key in new[] { "⌫", "AC", "7", "×", scientific ? "cos" : "1" })
        {
            var frame = Find(page, key)!.Frame;
            Assert.InRange(Math.Abs((double)(frame.Height - equals.Height)), 0, .01);
            Assert.Equal(equals.Width, frame.Width);
        }
        if (height == 820) return;
        svg.Save(Path.Combine(AppContext.BaseDirectory, scientific ? "Calculator.Scientific.svg" : "Calculator.Simple.svg"));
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
        private readonly XuiDesignSystem theme = new(new XuiDesignSystemOptions { PrimaryHue = 304 }, new TestDeviceInfo());
        public override object? GetService(Type type) => type == typeof(IDesignSystem) ? theme : base.GetService(type);
    }
}
