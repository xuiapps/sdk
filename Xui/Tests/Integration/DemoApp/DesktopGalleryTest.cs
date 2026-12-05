using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp;
using Xui.Apps.DemoApp.Desktop;
using Xui.Apps.DemoApp.Pages.Canvas;
using Xui.Apps.DemoApp.Pages.FloorplanGpu;
using Xui.Core.Abstract.Events;
using Xui.Core.UI;
using Xui.Runtime.Test;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.Integration.DemoApp;

public class DesktopGalleryTest
{
    [Fact]
    public async Task CompactMenuKeepsFloorplanLoading()
    {
        var model = await FloorplanGpuModel.LoadSharedAsync();
        using var app = Create(600, 860);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "opening a loading page"));
            var loading = new TaskCompletionSource<FloorplanGpuModel>();
            var page = new FloorplanGpuExample(loading.Task);
            shell.PushExamplePage(page); app.Render();
            app.MouseMove(app.RequireView("CanvasTests", "opening the fly-out while the floorplan loads"));
            app.Advance(TimeSpan.Zero);
            app.Advance(TimeSpan.FromMilliseconds(300));
            Assert.True(shell.IsNavigationOpen);
            loading.SetResult(model);
            app.Advance(TimeSpan.FromMilliseconds(16));
            Assert.IsType<FloorplanGpuView>(page.FindViewById("FloorplanGpu.Map"));
            // Modal input must not pause loading or animation in the retained page.
            app.KeyDown(VirtualKey.Escape);
            app.Advance(TimeSpan.Zero);
            app.Advance(TimeSpan.FromMilliseconds(300));
            Assert.False(shell.IsNavigationOpen);
            Assert.Same(page, app.RequireView(page.Id!, "keeping the hydrated page after closing the menu"));
        });
    }

    [Theory]
    [InlineData(600, true, true)]
    [InlineData(700, false, true)]
    [InlineData(900, false, false)]
    public void WidthControlsNavigationAndOverviewWrapping(int width, bool compact, bool singleColumn)
    {
        using var app = Create(width, 860);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "checking responsive navigation"));
            Assert.Equal(compact, shell.IsCompactNavigation);
            Assert.False(shell.IsNavigationOpen);
            Assert.Equal(compact, Assert.IsType<DesktopNavButton>(app.RequireView("CanvasTests", "checking icon-only navigation")).IsCompact);
            var canvas = app.RequireView("Featured.CanvasTests", "checking card wrapping");
            var animation = app.RequireView("Featured.AnimatedHeart", "checking card wrapping");
            Assert.Equal(singleColumn, canvas.Frame.X == animation.Frame.X);
            Assert.Equal(singleColumn, animation.Frame.Y > canvas.Frame.Y);
        });
    }

    [Fact]
    public void HoverAnimatesOnlyTheMenuAndKeepsIconsInPlace()
    {
        using var app = Create(600, 860);
        app.Run(() =>
        {
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "hovering the compact rail"));
            var home = app.RequireView("DesktopOverview", "remembering the content geometry");
            var homeFrame = home.Frame;
            var sidebar = app.RequireView("DesktopSidebar", "observing menu animation");
            var canvas = app.RequireView("CanvasTests", "hovering an icon");
            var animation = app.RequireView("AnimatedHeart", "checking fixed icon positions");
            var canvasFrame = canvas.Frame;
            var animationFrame = animation.Frame;
            var compactWidth = sidebar.Frame.Width;
            app.MouseMove(canvas); app.Render();
            Assert.True(shell.IsNavigationOpen);
            Assert.Equal("Overview", shell.SelectedDemoId); // Hover never selects.
            app.Advance(TimeSpan.Zero);
            app.Advance(TimeSpan.FromMilliseconds(80)); app.Render();
            Assert.InRange((double)sidebar.Frame.Width, (double)compactWidth + 1, 213);
            Assert.Equal(homeFrame, home.Frame);
            Assert.Equal(canvasFrame.TopLeft, canvas.Frame.TopLeft);
            Assert.Equal(canvasFrame.Height, canvas.Frame.Height);
            Assert.Equal(animationFrame.TopLeft, animation.Frame.TopLeft);
            app.Advance(TimeSpan.FromMilliseconds(240)); app.Render();
            Assert.Equal((nfloat)214, sidebar.Frame.Width);
            Assert.Equal(canvasFrame.TopLeft, canvas.Frame.TopLeft);
            Assert.Equal(animationFrame.TopLeft, animation.Frame.TopLeft);

            var backdrop = app.RequireView("DesktopMenuBackdrop", "leaving the fly-out");
            app.MouseMove(backdrop); app.Render();
            Assert.False(shell.IsNavigationOpen);
            app.Advance(TimeSpan.Zero);
            app.Advance(TimeSpan.FromMilliseconds(80)); app.Render();
            Assert.InRange((double)sidebar.Frame.Width, (double)compactWidth + 1, 213);
            Assert.Equal(homeFrame, home.Frame);
            app.Advance(TimeSpan.FromMilliseconds(240)); app.Render();
            Assert.Equal(compactWidth, sidebar.Frame.Width);
            Assert.Equal(canvasFrame.TopLeft, canvas.Frame.TopLeft);
        });
    }

    [Fact]
    public void TouchSelectsAnIconAndOpensTheMenuInOneTap()
    {
        using var app = Create(600, 860);
        app.Run(() =>
        {
            void Tap(View view)
            {
                var point = TestSinglePageApp<Application, MainWindow>.ViewCenter(view);
                app.PointerDown(point); app.PointerUp(point);
                app.Render();
                app.Advance(TimeSpan.Zero);
                app.Advance(TimeSpan.FromMilliseconds(300)); app.Render();
            }
            app.Render();
            var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "tapping the compact menu"));
            Tap(app.RequireView("CanvasTests", "selecting Canvas directly from its icon"));
            Assert.True(shell.IsNavigationOpen);
            Assert.Equal("CanvasTests", shell.SelectedDemoId);
            var sidebar = app.RequireView("DesktopSidebar", "checking expanded touch navigation");
            Assert.Equal((nfloat)214, sidebar.Frame.Width);
            for (var i = 0; i < 30; i++)
            {
                app.KeyDown(VirtualKey.Tab);
                var focus = app.Window.RootView.FocusedView;
                Assert.True(focus is DesktopNavButton || focus?.Id == "DesktopMenuBackdrop");
            }
            var backdrop = app.RequireView("DesktopMenuBackdrop", "dismissing the overlay");
            Tap(backdrop);
            Assert.False(shell.IsNavigationOpen);
            Assert.Equal("CanvasTests", shell.SelectedDemoId);
            var scroll = Assert.IsType<ScrollView>(app.RequireView("DesktopCanvasScroll", "checking the selected content"));
            var offset = scroll.ScrollOffset;
            Tap(app.RequireView("CanvasTests", "reopening the menu without changing pages"));
            var wheel = new ScrollWheelEventRef { HasPosition = true,
                Position = TestSinglePageApp<Application, MainWindow>.ViewCenter(backdrop), Delta = (0, -360) };
            app.Window.OnScrollWheel(ref wheel); app.Render();
            Assert.True(wheel.Handled);
            Assert.Equal(offset, scroll.ScrollOffset);
            app.KeyDown(VirtualKey.Escape);
            app.Advance(TimeSpan.Zero); app.Advance(TimeSpan.FromMilliseconds(300)); app.Render();
            Assert.False(shell.IsNavigationOpen);
            wheel.Handled = false;
            app.Window.OnScrollWheel(ref wheel); app.Render();
            Assert.True(scroll.ScrollOffset.Y > offset.Y);
        });
    }

    [Fact]
    public void ExpandedSidebarUsesOneWidthAtEveryWideSize()
    {
        foreach (var width in new[] { 650, 760, 900, 1400 })
        {
            using var app = Create(width, 860);
            app.Run(() =>
            {
                app.Render();
                Assert.Equal((nfloat)214, app.RequireView("DesktopSidebar", "checking stable wide menu sizing").Frame.Width);
            });
        }
    }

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
            shell.PushExamplePage(new Xui.Apps.DemoApp.Examples.TextBoxExample()); app.Render();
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
