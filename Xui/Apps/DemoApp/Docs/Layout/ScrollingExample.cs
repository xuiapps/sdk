namespace Xui.Apps.DemoApp.Docs.Layout;

// xui-demo: layout/scrolling
#region ScrollingExample
using Xui.Core.Canvas;
using Xui.Core.UI;

public sealed class ScrollingExample : ScrollView
{
    public ScrollingExample()
    {
        var rows = new VerticalStack { Margin = 16 };
        for (var index = 1; index <= 24; index++)
        {
            rows.Add(new Border
            {
                Padding = 20, Margin = 4, BackgroundColor = new Color(0xEADCFBFF),
                Content = new Label { Text = $"Field note {index}", FontFamily = "Inter", FontSize = 18 }
            });
        }
        Content = rows;
    }
}
#endregion
