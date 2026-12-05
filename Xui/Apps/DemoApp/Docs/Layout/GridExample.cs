namespace Xui.Apps.DemoApp.Docs.Layout;

// xui-demo: layout/grid
#region GridExample
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Layout;

public sealed class GridExample : Grid
{
    public GridExample()
    {
        Margin = 24;
        TemplateColumns = [TrackSize.Fr(1), TrackSize.Fr(2)];
        TemplateRows = [TrackSize.Px(72), TrackSize.Fr(1), TrackSize.Px(64)];
        ColumnGap = 12;
        RowGap = 12;
        TemplateAreas = ["heading heading", "tools canvas", "footer footer"];
        Add(Panel("A tiny workspace", "heading", 0xD6B8F4FF));
        Add(Panel("Tools", "tools", 0xEADCFBFF));
        Add(Panel("Canvas", "canvas", 0xF5EEFCFF));
        Add(Panel("All changes saved", "footer", 0xEADCFBFF));
    }

    private static Border Panel(string text, string area, uint color)
    {
        var panel = new Border
        {
            Padding = 12, BackgroundColor = new Color(color),
            Content = new Label { Text = text, FontFamily = "Inter", FontSize = 16 }
        };
        panel[Area] = area;
        return panel;
    }
}
#endregion
