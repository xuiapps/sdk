namespace Xui.Apps.DemoApp.Docs.Controls;

// xui-demo: controls/lists
#region ListExample
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Widgets;

public sealed class ListExample : Border
{
    public ListExample()
    {
        var selected = new Label { Text = "Choose a trail.", FontFamily = "Inter", FontSize = 18, Margin = 16 };
        string[] names = ["River walk", "Pine ridge", "Lookout point", "Lake circuit"];
        var rows = new View[names.Length];
        for (var i = 0; i < names.Length; i++)
            rows[i] = new ListViewItem { ItemContent = new Label { Text = names[i], FontFamily = "Inter", FontSize = 18, Margin = 12 } };
        var list = new ListView { Content = rows, SelectionChanged = index => selected.Text = names[index] };
        var grid = new Grid { TemplateColumns = [Grid.TrackSize.Fr(1)], TemplateRows = [Grid.TrackSize.Px(72), Grid.TrackSize.Fr(1)] };
        grid.Add(selected);
        grid.Add(list);
        Content = new DesignSystemView(grid);
    }
}
#endregion
