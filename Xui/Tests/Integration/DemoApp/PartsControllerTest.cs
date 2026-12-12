using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp;
using Xui.Apps.DemoApp.Docs;
using Xui.Apps.DemoApp.Docs.State;
using Xui.Core.UI;
using Xui.Runtime.Test;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Tests.Integration.DemoApp;
public class PartsControllerTest
{
    [Fact]
    public void EditingAcrossKeyedRowMoves()
    {
        var launch = DocumentationDemoLaunch.Parse(["--demo", "state/parts"]);
        using var app = new TestSinglePageApp<Application, MainWindow>((420, 270),
            configure: services => services.AddSingleton(launch), fontSource: Xui.Core.Fonts.Inter.Source);
        app.Run(() =>
        {
            Assert.Contains("Left spindle", app.Snapshot("Initial"));
            var scope = Assert.IsType<PartsExample>(app.Window.RootView.Content![0]);
            var rows = Assert.IsType<VerticalStack>(scope.Content![0]);
            var spindle = rows[2];
            var editor = Assert.IsType<TextBox>(spindle[1]);
            Assert.True(editor.Focus());
            editor.Text = "draft A";
            Assert.Contains("draft A", app.Snapshot("Edited"));
            scope.Catalog.Insert();
            ((Button)rows[1]).Clicked!();
            app.Advance(TimeSpan.FromMilliseconds(16));
            Assert.Same(spindle, rows[4]);
            Assert.True(editor.IsFocused);
            Assert.Equal("draft A", editor.Text);
            Assert.Contains("draft A", app.Snapshot("Reordered"));
            ((Button)spindle[0]).Clicked!();
            app.Advance(TimeSpan.FromMilliseconds(16));
            Assert.Equal("Selected: Left spindle (clear)", ((Button)rows[5]).Text);
            Assert.Contains("Selected: Left spindle", app.Snapshot("Selected"));
        });
    }
}
