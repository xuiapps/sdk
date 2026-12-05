using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp;
using Xui.Apps.DemoApp.Desktop;
using Xui.Apps.DemoApp.Pages.Canvas;
using Xui.Core.Abstract.Events;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using Xui.Middleware.Emulator;
using Xui.Runtime.Test;

namespace Xui.Tests.Integration.DemoApp;

public class EmbeddedMobileEmulatorTest
{
    [Fact]
    public void HorizontalTrackpadSwipeSnapsOnceAndIgnoresInertia()
    {
        using var app = Create();
        app.Run(() =>
        {
            var (_, emulator) = Open(app);
            var mobile = emulator.AppWindow!;
            Click(app, emulator, Require(mobile.RootView, "CanvasTests"));
            app.Advance(TimeSpan.FromSeconds(1));
            var page = Assert.IsType<CanvasTestsExample>(Require(mobile.RootView, "Example.CanvasTestsExample"));
            var screen = emulator.ScreenFrame;

            bool Wheel(Vector delta, ScrollPhase phase, ScrollPhase momentum = ScrollPhase.None)
            {
                var wheel = new ScrollWheelEventRef
                {
                    Position = screen.Center, HasPosition = true, IsPrecise = true,
                    Delta = delta, Phase = phase, MomentumPhase = momentum,
                };
                app.Window.OnScrollWheel(ref wheel);
                app.Render();
                return wheel.Handled;
            }

            Assert.False(Wheel((0, -40), ScrollPhase.Began));
            Wheel((0, 0), ScrollPhase.Ended);
            Assert.Equal(0, page.SelectedSectionIndex);

            Assert.True(Wheel((-screen.Width * 0.45f, 0), ScrollPhase.Began));
            Wheel((0, 0), ScrollPhase.Ended);
            Assert.True(Wheel((-screen.Width * 2, 0), ScrollPhase.None, ScrollPhase.Began));
            app.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(1, page.SelectedSectionIndex);
            Wheel((-screen.Width, 0), ScrollPhase.None, ScrollPhase.Changed);
            Wheel((0, 0), ScrollPhase.None, ScrollPhase.Ended);
            app.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(1, page.SelectedSectionIndex);

            Wheel((screen.Width * 0.45f, 0), ScrollPhase.Began);
            Wheel((0, 0), ScrollPhase.Cancelled);
            app.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(1, page.SelectedSectionIndex);

            Wheel((screen.Width * 0.45f, 0), ScrollPhase.Began);
            Wheel((0, 0), ScrollPhase.Ended);
            app.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(0, page.SelectedSectionIndex);
        });
    }

    [Fact]
    public void MobileNavigationUsesTranslatedClicksAndSurvivesLeavingThePage()
    {
        using var app = Create();
        app.Run(() =>
        {
            var (shell, emulator) = Open(app);
            var mobile = Assert.IsType<MainWindow>(emulator.AppWindow);
            Assert.Equal(DeviceFormFactor.Mobile, Assert.IsAssignableFrom<IDeviceInfo>(mobile.GetService(typeof(IDeviceInfo))).FormFactor);
            Assert.Null(mobile.RootView.FindViewById("DesktopDemoShell"));
            var canvas = Require(mobile.RootView, "CanvasTests");
            Click(app, emulator, canvas);
            app.Advance(TimeSpan.FromSeconds(1)); app.Render();
            var page = Require(mobile.RootView, "Example.CanvasTestsExample");
            Assert.Equal("MobileEmulator", shell.SelectedDemoId);

            shell.SelectDemo("CanvasTests"); app.Render();
            Assert.Null(mobile.RootView.Content);
            shell.SelectDemo("MobileEmulator"); app.Render();
            Assert.Same(mobile, emulator.AppWindow);
            Assert.Same(page, Require(mobile.RootView, "Example.CanvasTestsExample"));
        });
    }

    [Fact]
    public void HostKeyboardEditsOnlyTheFocusedMobileField()
    {
        using var app = Create();
        app.Run(() =>
        {
            var (shell, emulator) = Open(app);
            var mobile = emulator.AppWindow!;
            Assert.IsAssignableFrom<Button>(Require(mobile.RootView, "TextBox")).Clicked!.Invoke();
            app.Render();
            app.Advance(TimeSpan.FromSeconds(1)); app.Render();
            var name = Assert.IsType<TextBox>(Require(mobile.RootView, "NameBox"));
            name.Text = "";
            Click(app, emulator, name);
            app.Char('H'); app.Char('i'); app.Render();
            Assert.Equal("Hi", name.Text);
            Assert.Same(emulator, app.Window.RootView.FocusedView);
            shell.ShowOverview(); app.Render();
            Assert.Null(mobile.RootView.FocusedView);
            Assert.NotSame(emulator, app.Window.RootView.FocusedView);
        });
    }

    private static (DesktopDemoShell, EmulatorView) Open(TestSinglePageApp<Application, MainWindow> app)
    {
        app.Render();
        var shell = Assert.IsType<DesktopDemoShell>(app.RequireView("DesktopDemoShell", "opening embedded mobile app"));
        shell.SelectDemo("MobileEmulator"); app.Render();
        return (shell, Assert.IsType<EmulatorView>(app.RequireView("MobileEmulator.Phone", "finding phone display")));
    }

    private static View Require(View root, string id) => root.FindViewById(id)
        ?? throw new InvalidOperationException($"Missing mobile view '{id}'.");

    private static void Click(TestSinglePageApp<Application, MainWindow> app, EmulatorView emulator, View view)
    {
        var point = TestSinglePageApp<Application, MainWindow>.ViewCenter(view);
        var screen = emulator.ScreenFrame;
        var size = emulator.AppWindow!.DisplayArea.Size;
        Point host = (screen.X + point.X * screen.Width / size.Width, screen.Y + point.Y * screen.Height / size.Height);
        Assert.True(screen.Contains(host), $"Mobile point {point}, display {size}, mapped point {host}, screen {screen}");
        app.MouseDown(host); app.MouseUp(host); app.Render();
    }

    private static TestSinglePageApp<Application, MainWindow> Create() =>
        new((1280, 860), configure: services => services.AddSingleton<ITestSettings>(new TestSettings()),
            callerPath: Path.Combine(Path.GetTempPath(), "xui-embedded-emulator", "Tests.cs"),
            fontSource: Xui.Core.Fonts.Inter.Source);
}
