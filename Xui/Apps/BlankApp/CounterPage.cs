using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Apps.BlankApp;

public sealed class CounterPage : ViewCollection
{
    private int count;
    private readonly Button counter;

    public CounterPage()
    {
        Id = "Page.Counter";
        counter = new Button
        {
            Id = "Counter.Increment", Text = "0", FontSize = 64,
            MinimumWidth = 200, MaximumWidth = 200,
            MinimumHeight = 200, MaximumHeight = 200,
            CornerRadius = new CornerRadius(100),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Middle,
        };
        counter.Clicked = () => counter.Text = (++count).ToString();
        Add(counter);
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        counter.Measure(available, context);
        return available;
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context) => counter.Arrange(rect, context);
}
