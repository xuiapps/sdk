using Xui.Apps.BlankApp;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using Xui.Runtime.Test;
using Xui.Runtime.Test.Actual;

namespace Xui.Tests.Integration.BlankApp;

public class StarterNavigationTest
{
    [Fact]
    public void DesktopMenuSwitchesContentAndRetainsCounterState()
    {
        using var app = new TestSinglePageApp<Application, MainWindow>((1000, 720), fontSource: Xui.Core.Fonts.Inter.Source);
        app.Run(() =>
        {
            app.Render();
            app.RequireView("Sidebar", "opening the desktop starter");
            Tap(app, "Menu.Counter"); app.Render();
            Tap(app, "Counter.Increment"); app.Render();
            Assert.Equal("1", Assert.IsType<Button>(app.RequireView("Counter.Increment", "incrementing the counter")).Text);
            Tap(app, "Menu.About"); app.Render();
            app.RequireView("Page.About", "selecting About");
            Assert.Null(app.Window.RootView.FindViewById("Page.Counter"));
            Tap(app, "Menu.Counter"); app.Render();
            Assert.Equal("1", Assert.IsType<Button>(app.RequireView("Counter.Increment", "returning to the counter")).Text);
            Tap(app, "Menu.Home"); app.Render();
            app.RequireView("Home.Welcome", "returning home");
            Tap(app, "Home.Welcome"); app.Render();
            app.RequireView("Page.Welcome", "opening a home-page destination");
        });
    }

    [Fact]
    public void PhoneHomeButtonsPushPagesAndBackReturnsHome()
    {
        using var app = new TestSinglePageApp<Application, MainWindow>((478, 996),
            runtimeVariant: TestRuntimeVariant.IPhoneEmulator, fontSource: Xui.Core.Fonts.Inter.Source);
        app.Run(() =>
        {
            app.Render();
            Assert.Null(app.Window.RootView.FindViewById("Sidebar"));
            foreach (var id in new[] { "Welcome", "Counter", "About" })
            {
                Tap(app, $"Home.{id}"); app.Advance(TimeSpan.Zero); app.Advance(TimeSpan.FromMilliseconds(400)); app.Render();
                app.RequireView($"Page.{id}", $"opening {id}");
                Tap(app, "Back"); app.Advance(TimeSpan.Zero); app.Advance(TimeSpan.FromMilliseconds(400)); app.Render();
                app.RequireView("Home.Welcome", "returning to the mobile home");
                Assert.Null(app.Window.RootView.FindViewById($"Page.{id}"));
            }
        });
    }
    private static void Tap(TestSinglePageApp<Application, MainWindow> app, string id)
    {
        var view = app.RequireView(id, "tapping a starter control");
        app.MouseMove(view); app.MouseDown(view); app.MouseUp(view);
        app.Render(); app.Advance(TimeSpan.Zero); app.Advance(TimeSpan.FromMilliseconds(400));
    }
}
