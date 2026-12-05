namespace Xui.Apps.DemoApp.Docs.Layout;

// xui-demo: layout/flex
#region FlexExample
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Layout;

public sealed class FlexExample : Border
{
    public FlexExample()
    {
        BackgroundColor = new Color(0xFAF7FFFF);
        Padding = 24;
        var tags = new FlexBox
        {
            FlexWrap = FlexBox.Wrap.Wrap,
            FlexAlignContent = FlexBox.AlignContent.FlexStart,
            FlexAlignItems = FlexBox.AlignItems.FlexStart,
            ColumnGap = 12, RowGap = 12
        };
        foreach (var name in new[] { "Sketch", "Build", "Explore", "Share", "Repeat" })
        {
            tags.Add(new Border
            {
                MinimumWidth = 116, Padding = 16,
                BackgroundColor = new Color(0xEADCFBFF),
                Content = new Label { Text = name, FontFamily = "Inter", FontSize = 18 }
            });
        }
        Content = tags;
    }
}
#endregion
