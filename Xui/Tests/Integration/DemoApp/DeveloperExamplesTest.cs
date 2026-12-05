using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp;
using Xui.Apps.DemoApp.Desktop;
using Xui.Apps.DemoApp.Docs;
using Xui.Apps.DemoApp.Pages.Testing;
using Xui.Core.DI;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using Xui.Runtime.Test;
using Xui.Runtime.Test.Actual;

namespace Xui.Tests.Integration.DemoApp;

public class DeveloperExamplesTest
{
    [Theory]
    [InlineData(DevicePlatform.Windows, true)]
    [InlineData(DevicePlatform.Browser, false)]
    public void DesktopSettingsGateBothSectionsAndNativeClock(DevicePlatform platform, bool clockAvailable)
    {
        using var app = Create(services => services.AddSingleton<IDeviceInfo>(new TestDeviceInfo { Platform = platform }));
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "checking developer sections"));
            foreach (var id in new[] { "CanvasFundamentals", "FrameworkGuide", "ScrollRows", "HoverCards", "CanvasLoad", "Clock" })
                Assert.Null(app.Window.RootView.FindViewById(id));
            app.Tap("Settings"); app.Tap("DeveloperFeaturesToggle");
            foreach (var id in new[] { "CanvasFundamentals", "FrameworkGuide", "ScrollRows", "HoverCards", "CanvasLoad" })
                app.RequireView(id, "showing the developer sections");
            Assert.Equal(clockAvailable, app.Window.RootView.FindViewById("Clock") is not null);
            foreach (var demo in DocumentationDemos.All.Skip(1))
                app.RequireView("Docs." + demo.Id.Replace('/', '.'), "showing each documented example");
            Assert.Contains("DOCS &amp; DEMOS", app.Render());
            // The full documentation catalog pushes Testing below the first viewport.
            var sidebar = Assert.IsType<ScrollView>(app.RequireView("DesktopSidebar", "scrolling to Testing"));
            var testingTarget = app.RequireView("ScrollRows", "locating the Testing group");
            for (var step = 0; step < 40 && TestSinglePageApp<Application, MainWindow>.ViewCenter(testingTarget).Y > sidebar.Frame.Bottom - 50; step++)
            {
                var wheel = new Xui.Core.Abstract.Events.ScrollWheelEventRef
                {
                    Position = TestSinglePageApp<Application, MainWindow>.ViewCenter(sidebar),
                    HasPosition = true, Delta = (0, -120)
                };
                app.Window.OnScrollWheel(ref wheel);
                app.Render();
            }
            Assert.InRange(TestSinglePageApp<Application, MainWindow>.ViewCenter(testingTarget).Y, sidebar.Frame.Top, sidebar.Frame.Bottom);
            Assert.Contains("TESTING", app.Render());
            foreach (var id in new[] { "CanvasFundamentals", "FrameworkGuide", "ScrollRows", "HoverCards", "CanvasLoad" })
            {
                shell.SelectDemo(id);
                var svg = app.Render();
                Assert.Equal(id, shell.SelectedDemoId);
                Assert.DoesNotMatch("=\"[^\"]*\\b(NaN|Infinity)\\b[^\"]*\"", svg);
            }
            var settings = Assert.IsType<ExampleSettings>(shell.GetService(typeof(ExampleSettings)));
            settings.ShowDeveloperFeatures = false;
            app.Render();
            Assert.Equal("Overview", shell.SelectedDemoId);
            Assert.Null(app.Window.RootView.FindViewById("Testing.CanvasLoad"));
            Assert.Null(app.Window.RootView.FindViewById("FrameworkGuide"));
            Assert.Null(app.Window.RootView.FindViewById("CanvasLoad"));
        });
    }

    [Fact]
    public void MobileDeveloperSectionsFollowSettingsAcrossNavigation()
    {
        using var app = new TestSinglePageApp<Application, MainWindow>((478, 996),
            configure: s => s.AddSingleton<ITestSettings>(new TestSettings()),
            runtimeVariant: TestRuntimeVariant.IPhoneEmulator, fontSource: Xui.Core.Fonts.Inter.Source);
        app.Run(() =>
        {
            app.Render();
            var home = app.RequireView("HomeScroll", "checking mobile developer sections");
            var settings = Assert.IsType<ExampleSettings>(home.GetService(typeof(ExampleSettings)));
            Assert.Null(home.FindViewById("Developer.Docs"));
            Assert.Null(home.FindViewById("Developer.Testing"));
            settings.ShowDeveloperFeatures = true;
            app.Render();
            Assert.NotNull(home.FindViewById("Developer.Docs"));
            Assert.NotNull(home.FindViewById("Developer.Testing"));
            Assert.NotNull(home.FindViewById("CanvasFundamentals"));
            foreach (var demo in DocumentationDemos.All.Skip(1))
                Assert.NotNull(home.FindViewById("Docs." + demo.Id.Replace('/', '.')));
            Assert.NotNull(home.FindViewById("ScrollRows"));
            Assert.Null(home.FindViewById("Clock"));
            settings.ShowDeveloperFeatures = false;
            app.Render();
            Assert.Null(home.FindViewById("Developer.Docs"));
            Assert.Null(home.FindViewById("Developer.Testing"));
        });
    }

    [Fact]
    public void ClockCanReopenAndClosesOnNavigationAndOwnerDisposal()
    {
        var windows = new List<ClockWindow>();
        var closed = 0;
        using var app = Create(services => services.AddScoped<Func<ClockWindow>>(provider => () =>
        {
            var window = new ClockWindow(provider);
            window.Released += () => closed++;
            windows.Add(window);
            return window;
        }));
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "opening the clock page"));
            app.Tap("Settings"); app.Tap("DeveloperFeaturesToggle");
            shell.SelectDemo("Clock"); app.Render();
            var button = Assert.IsType<Button>(app.RequireView("Clock.Toggle", "opening a secondary window"));
            app.Tap("Clock.Toggle");
            Assert.Single(windows);
            Assert.Equal("Close Clock", button.Text);
            app.Tap("Clock.Toggle");
            Assert.Equal(1, closed);
            Assert.Equal("Open Clock", button.Text);
            app.Tap("Clock.Toggle");
            windows[^1].Closed(); // Native title-bar close follows the same ownership path.
            Assert.Equal(2, closed);
            Assert.Equal("Open Clock", button.Text);
            app.Tap("Clock.Toggle");
            shell.ShowOverview(); app.Render();
            Assert.Equal(3, closed);
            shell.SelectDemo("Clock"); app.Render();
            app.Tap("Clock.Toggle");
            app.Window.Dispose();
            Assert.Equal(4, closed);
        });
    }

    public static IEnumerable<object[]> DocumentationDemoIds => DocumentationDemos.All.Select(demo => new object[] { demo.Id });

    [Theory]
    [MemberData(nameof(DocumentationDemoIds))]
    public void DocumentationLaunchSelectsOnlyTheRequestedView(string id)
    {
        var launch = DocumentationDemoLaunch.Parse(["--demo", id]);
        using var app = new TestSinglePageApp<Application, MainWindow>((400, 600),
            configure: services => services.AddSingleton(launch), fontSource: Xui.Core.Fonts.Inter.Source);
        app.Run(() =>
        {
            var svg = app.Render();
            Assert.Equal(DocumentationDemos.Find(id).Create().GetType(), app.Window.RootView.Content?.GetType());
            Assert.Null(app.Window.RootView.FindViewById("DesktopDemoShell"));
            Assert.Null(app.Window.RootView.FindViewById("HomeScroll"));
            Assert.Contains("<svg", svg);
            Assert.DoesNotMatch("=\"[^\"]*\\b(NaN|Infinity)\\b[^\"]*\"", svg);
            app.Window.RootView.Content = null;
        });
        Assert.Null(DocumentationDemoLaunch.Parse([]).Demo);
        Assert.Throws<ArgumentException>(() => DocumentationDemoLaunch.Parse(["--demo"]));
        Assert.Throws<ArgumentException>(() => DocumentationDemoLaunch.Parse(["--demo", "unknown"]));
    }

    private static TestSinglePageApp<Application, MainWindow> Create(Action<IServiceCollection> configure) =>
        new((1280, 1000), configure: services =>
        {
            services.AddSingleton<ITestSettings>(new TestSettings());
            configure(services);
        }, callerPath: Path.Combine(Path.GetTempPath(), "xui-developer-tests", "Tests.cs"),
            fontSource: Xui.Core.Fonts.Inter.Source);
}
