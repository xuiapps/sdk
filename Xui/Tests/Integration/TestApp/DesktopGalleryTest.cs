using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.TestApp;
using Xui.Apps.TestApp.Desktop;
using Xui.Apps.TestApp.Pages.Canvas;
using Xui.Core.Abstract.Events;
using Xui.Core.UI;
using Xui.Runtime.Test;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.Integration.TestApp;

public class DesktopGalleryTest
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HostOptionsControlEmulatorMenuAndOverview(bool showEmulator)
    {
        using var app = Create(1280, 860, new DesktopDemoOptions { ShowMobileEmulator = showEmulator });
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "checking host options"));
            void AssertVisibility()
            {
                foreach (var id in new[] { "MobileEmulator", "Featured.MobileEmulator", "Overview.Category.MOBILE" })
                    Assert.Equal(showEmulator, app.Window.RootView.FindViewById(id) is not null);
            }
            AssertVisibility();
            app.Tap("Settings"); app.Tap("DeveloperFeaturesToggle");
            shell.ShowOverview(); app.Render();
            AssertVisibility();
            if (!showEmulator)
            {
                shell.SelectDemo("MobileEmulator"); app.Render();
                Assert.Equal("Overview", shell.SelectedDemoId);
            }
        });
    }

    [Theory]
    [InlineData(1280, 860)]
    [InlineData(900, 700)]
    public void SelectionPersistsAndInactiveDemosLeaveTheTree(int width, int height)
    {
        using var app = Create(width, height);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "finding desktop navigation"));
            var link = Assert.IsType<DesktopNavButton>(app.RequireView("CanvasTests", "opening canvas"));
            app.MouseDown(link); app.MouseUp(link); app.Advance(TimeSpan.FromMilliseconds(100)); app.Render();
            Assert.True(link.IsSelected);
            Assert.Equal("CanvasTests", shell.SelectedDemoId);
            var example = app.RequireView("Example.DesktopCanvasExample", "checking canvas destination");
            var scroll = Assert.IsType<ScrollView>(app.RequireView("DesktopCanvasScroll", "scrolling the canvas cards"));
            var wheel = new ScrollWheelEventRef { HasPosition = true,
                Position = TestSinglePageApp<Application, MainWindow>.ViewCenter(scroll), Delta = (0, -480) };
            app.Window.OnScrollWheel(ref wheel); app.Render();
            var offset = scroll.ScrollOffset;
            Assert.True(offset.Y > 0);
            shell.SelectDemo("TextBox"); app.Render();
            Assert.False(link.IsSelected);
            Assert.Null(app.Window.RootView.FindViewById("Example.DesktopCanvasExample"));
            var name = Assert.IsType<TextBox>(app.RequireView("NameBox", "editing the form"));
            name.Text = "Desktop visitor";
            shell.SelectDemo("CanvasTests"); app.Render();
            Assert.Same(example, app.RequireView("Example.DesktopCanvasExample", "returning to the retained canvas"));
            Assert.Equal(offset, scroll.ScrollOffset);
            shell.SelectDemo("TextBox"); app.Render();
            Assert.Equal("Desktop visitor", Assert.IsType<TextBox>(app.RequireView("NameBox", "checking retained input")).Text);
        });
    }

    [Fact]
    public void KeyboardActivationAndCancelledClickKeepSelectionConsistent()
    {
        using var app = Create(1280, 860);
        app.Run(() =>
        {
            app.Render();
            var canvas = Assert.IsType<DesktopNavButton>(app.RequireView("CanvasTests", "testing keyboard navigation"));
            Assert.True(canvas.Focus());
            app.KeyDown(VirtualKey.Return); app.Render();
            Assert.True(canvas.IsSelected);
            var motion = app.RequireView("AnimatedHeart", "testing release outside a link");
            app.MouseDown(motion);
            var outside = app.Window.DisplayArea.BottomRight - new Xui.Core.Math2D.Vector(4, 4);
            app.MouseMove(outside); app.MouseUp(outside); app.Render();
            Assert.True(canvas.IsSelected);
            Assert.Equal("CanvasTests", Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "checking cancelled navigation")).SelectedDemoId);
        });
    }

    [Fact]
    public void CompactWindowKeepsTheWholeFormReachable()
    {
        using var app = Create(600, 400);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "opening a compact form"));
            shell.SelectDemo("TextBox"); app.Render();
            var viewport = Assert.IsType<ScrollView>(app.RequireView("DesktopTextInputScroll", "scrolling the compact form"));
            var wheel = new ScrollWheelEventRef { HasPosition = true,
                Position = TestSinglePageApp<Application, MainWindow>.ViewCenter(viewport), Delta = (0, -360) };
            app.Window.OnScrollWheel(ref wheel); app.Render();
            Assert.True(viewport.ScrollOffset.Y > 0);
            var field = app.RequireView("ColorBox", "reaching the last field");
            var center = TestSinglePageApp<Application, MainWindow>.ViewCenter(field);
            Assert.True(viewport.Frame.Contains(center));
            app.MouseDown(field); app.MouseUp(field); app.Render();
            Assert.True(app.RequireView("ColorBox", "editing the last field").IsFocused);
        });
    }

    [Fact]
    public void DetailNavigationRetainsSidebarSelectionAndReturnsToTheList()
    {
        using var app = Create(1280, 860);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "opening Market Pulse"));
            shell.SelectDemo("MarketPulse"); app.Render();
            var list = app.RequireView("Market.List", "remembering the market list");
            shell.PushExamplePage(new Xui.Apps.TestApp.Examples.TextBoxExample()); app.Render();
            Assert.Equal("MarketPulse", shell.SelectedDemoId);
            Assert.True(Assert.IsType<DesktopNavButton>(app.RequireView("MarketPulse", "checking retained selection")).IsSelected);
            shell.PopExample(); app.Render();
            Assert.Same(list, app.RequireView("Market.List", "returning from detail"));
            shell.PopExample(); app.Render();
            Assert.Equal("Overview", shell.SelectedDemoId);
            Assert.Null(app.Window.RootView.FindViewById("Back"));
        });
    }

    [Fact]
    public void BreadcrumbIsClickableClientAreaAndReturnsToDemos()
    {
        using var app = Create(1280, 860);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "opening a demo"));
            shell.SelectDemo("TextBox");
            var svg = app.Render();
            Assert.Contains(">DEMOS<", svg);
            Assert.Contains(">TEXT INPUT<", svg);
            Assert.DoesNotContain("‹  Overview", svg);
            var demos = app.RequireView("Back", "clicking the DEMOS breadcrumb");
            Assert.True(demos.Frame.Bottom <= DesktopDemoShell.TitleHeight);
            var hit = new WindowHitTestEventRef(TestSinglePageApp<Application, MainWindow>.ViewCenter(demos), app.Window.DisplayArea);
            app.Window.WindowHitTest(ref hit);
            Assert.Equal(WindowHitTestEventRef.WindowArea.Client, hit.Area);
            hit = new WindowHitTestEventRef((640, 20), app.Window.DisplayArea);
            app.Window.WindowHitTest(ref hit);
            Assert.Equal(WindowHitTestEventRef.WindowArea.Title, hit.Area);
            app.MouseDown(demos); app.MouseUp(demos); app.Render();
            Assert.Equal("Overview", shell.SelectedDemoId);
            app.RequireView("DesktopOverview", "returning to DEMOS");
        });
    }

    [Fact]
    public void DesktopPresentationRendersRepresentativePages()
    {
        using var app = Create(1280, 860);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "rendering desktop previews"));
            var folder = Path.Combine(Path.GetTempPath(), "xui-desktop-review");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Overview.svg"), app.Render());
            app.Tap("Settings"); app.Tap("DeveloperFeaturesToggle");
            foreach (var id in new[] { "DesignSystem", "CanvasTests", "GridLayout", "FlexboxLayout", "Gestures", "AnimatedHeart", "TextBox", "MarketPulse", "Layers" })
            {
                shell.SelectDemo(id);
                var svg = app.Render();
                Assert.Equal(id, shell.SelectedDemoId);
                Assert.DoesNotMatch("=\"[^\"]*\\b(NaN|Infinity)\\b[^\"]*\"", svg);
                File.WriteAllText(Path.Combine(folder, id + ".svg"), svg);
            }
        });
    }

    private static TestSinglePageApp<Application, MainWindow> Create(int width, int height, DesktopDemoOptions? options = null) =>
        new((width, height), configure: services =>
            {
                services.AddSingleton<ITestSettings>(new TestSettings());
                if (options is not null) services.AddSingleton(options);
            },
            callerPath: Path.Combine(Path.GetTempPath(), "xui-desktop-tests", "Tests.cs"),
            fontSource: Xui.Core.Fonts.Inter.Source)
        { SvgFontResolver = SvgDrawingContext.SvgFontResolver.Embedded };
}
