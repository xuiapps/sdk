using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;

namespace MyApp;

public sealed class Counter : ViewCollection
{
    private int count;
    private readonly Button button;

    public Counter()
    {
        Id = "Counter";
        button = new Button
        {
            Id = "Increment", Text = "0", FontSize = 64,
            MinimumWidth = 200, MaximumWidth = 200,
            MinimumHeight = 200, MaximumHeight = 200,
            CornerRadius = new CornerRadius(100),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Middle
        };
        button.Clicked = () => button.Text = (++count).ToString();
        Add(button);
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        button.Measure(available, context);
        return available;
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context) => button.Arrange(rect, context);
}
