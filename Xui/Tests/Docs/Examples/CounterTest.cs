namespace Xui.Tests.Docs.Examples;

#region CounterTest
using System;
using Xui.Core.DI;
using Xui.Core.UI;
using Xui.Runtime.Test;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Widgets;
using Xunit;

public sealed class CounterApplication(IServiceProvider services) : Xui.Core.Abstract.Application(services)
{
    public override void Start() => this.CreateAndShowMainWindowOnce<CounterWindow>();
}

public sealed class CounterWindow : Xui.Core.Abstract.Window
{
    public CounterWindow(IServiceProvider services) : base(services)
    {
        var result = new Label { Id = "Counter.Value", Text = "0", FontFamily = "Inter", FontSize = 24 };
        var count = 0;
        var button = new Button { Id = "Counter.Add", Text = "Add one" };
        button.Clicked = () => result.Text = (++count).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Content = new DesignSystemView(new VerticalStack { Margin = 24, Content = [result, button] });
    }
}

public sealed class CounterTest
{
    [Fact]
    public void ClickingAddChangesTheVisibleValue()
    {
        using var app = new TestSinglePageApp<CounterApplication, CounterWindow>((400, 600));
        app.Run(() =>
        {
            app.Render();
            var button = app.RequireView("Counter.Add", "incrementing the counter");
            app.MouseDown(button);
            app.MouseUp(button);
            app.Advance(TimeSpan.FromMilliseconds(250));
            app.Render();
            var result = Assert.IsType<Label>(app.RequireView("Counter.Value", "reading the counter"));
            Assert.Equal("1", result.Text);
        });
    }
}
#endregion
