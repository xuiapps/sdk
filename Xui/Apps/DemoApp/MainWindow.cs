using Xui.Apps.DemoApp.Pages;
using Xui.Apps.DemoApp.Desktop;
using Xui.Core.Math2D;
using static Xui.Core.Abstract.IWindow.IDesktopStyle;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.DI;
using Xui.Core.UI;

namespace Xui.Apps.DemoApp;

public class MainWindow : Window, IWindow.IDesktopStyle, IMacOSWindowStyle
{
    WindowBackdrop IWindow.IDesktopStyle.Backdrop => OperatingSystem.IsMacOS() ? WindowBackdrop.Default : WindowBackdrop.Mica;
    Size? IWindow.IDesktopStyle.StartupSize => documentationDemo ? new Size(400, 600) : new Size(1280, 860);
    WindowClientArea IWindow.IDesktopStyle.ClientArea => WindowClientArea.Extended;
    MacOSWindowTitle IMacOSWindowStyle.Title => MacOSWindowTitle.Hidden;
    MacOSWindowTitleHeight IMacOSWindowStyle.TitleHeight => MacOSWindowTitleHeight.Large;
    MacOSWindowBackground IMacOSWindowStyle.Background => MacOSWindowBackground.Acrylic;

    private readonly bool documentationDemo;
    private readonly DesktopDemoShell? desktopShell;
    private readonly MobilePerformanceMetrics mobilePerformanceMetrics;
    private readonly bool sampleFrameRate;
    private readonly TimeProvider frameClock;
    private readonly long frameClockOrigin;
    private bool handlingFrame;
    private bool tickSinceRender;
    private TimeSpan latestFrameTime;
    private const View.ViewFlags AnimationFlags = View.ViewFlags.Animated | View.ViewFlags.DescendantAnimated;
    private TimeSpan FrameTime => frameClock.GetElapsedTime(frameClockOrigin);

    public MainWindow(IServiceProvider context) : base(context)
    {
        this.Title = "Xui DemoApp";
        if (GetService(typeof(Xui.Core.Actual.IStatusBar)) is Xui.Core.Actual.IStatusBar statusBar)
            statusBar.Appearance = Xui.Core.Actual.StatusBarAppearance.Dark;
        var instruments = this.RootView.RenderSurfaceInstruments as LayoutFrameInstruments
            ?? new LayoutFrameInstruments();
        mobilePerformanceMetrics = new MobilePerformanceMetrics(instruments);
        frameClock = context.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;
        frameClockOrigin = frameClock.GetTimestamp();
        if ((context.GetService(typeof(DocumentationDemoLaunch)) as DocumentationDemoLaunch)?.Demo is { } demo)
        {
            documentationDemo = true;
            this.Title = demo.Title;
            this.Content = demo.Create();
            return;
        }
        var testSettings = context.GetService(typeof(ITestSettings)) as ITestSettings;
        // Window services include the actual-window/middleware chain. In the
        // emulator that is where the emulated mobile device identity lives;
        // the construction DI scope still describes the desktop host.
        var deviceInfo = this.GetService(typeof(IDeviceInfo)) as IDeviceInfo;
        sampleFrameRate = deviceInfo?.FormFactor != DeviceFormFactor.Desktop && (testSettings?.IsDebugOverlayEnabled ?? true);
        if (sampleFrameRate) mobilePerformanceMetrics.FrameRate.BeginWarmup();
        View shell = deviceInfo?.FormFactor == DeviceFormFactor.Desktop
            ? new DemoAppShell(
                desktopShell = new DesktopDemoShell((testSettings?.IsDebugOverlayEnabled ?? true) ? new DesktopFrameRate() : null,
                    context.GetService(typeof(DesktopDemoOptions)) as DesktopDemoOptions),
                instruments,
                testSettings?.IsDebugOverlayEnabled ?? true)
            : new MobileDemoAppShell(mobilePerformanceMetrics);
        this.Content = new DemoAppDesignRoot(shell);
    }

    public override object? GetService(Type type) =>
        type == typeof(Xui.Core.Actual.IDispatcher) ? Runtime.MainDispatcher :
        type == typeof(Xui.ToolKit.UI.Services.ILocalNotifications) || type == typeof(Xui.ToolKit.UI.Services.ICalendarEvents)
            ? Context.GetService(type) : base.GetService(type);

    public override void WindowHitTest(ref WindowHitTestEventRef e)
    {
        if (documentationDemo) return;
        if (desktopShell?.IsTitleBarControl(e.Point) == true)
        {
            e.Area = WindowHitTestEventRef.WindowArea.Client;
            return;
        }
        if (GetService(typeof(IDeviceInfo)) is IDeviceInfo { FormFactor: DeviceFormFactor.Desktop }
            && e.Point.Y >= e.Window.Y + 6 && e.Point.Y < e.Window.Y + DesktopDemoShell.TitleHeight
            && e.Point.X > e.Window.X + 6 && e.Point.X < e.Window.Right - 6)
            e.Area = WindowHitTestEventRef.WindowArea.Title;
    }

    public override void Invalidate()
    {
        if (sampleFrameRate && !handlingFrame) mobilePerformanceMetrics.FrameRate.Request(FrameTime);
        base.Invalidate();
    }

    public override void OnAnimationFrame(ref FrameEventRef frame)
    {
        latestFrameTime = FrameTime;
        tickSinceRender = true;
        handlingFrame = true;
        try
        {
            if (sampleFrameRate) mobilePerformanceMetrics.FrameRate.Observe(latestFrameTime, frame.Delta);
            desktopShell?.ObserveFrame(frame.Next);
            base.OnAnimationFrame(ref frame);
            if (sampleFrameRate && (RootView.Flags & AnimationFlags) != 0)
                mobilePerformanceMetrics.FrameRate.RequestAnimation(latestFrameTime);
        }
        finally { handlingFrame = false; }
    }

    public override void Render(ref RenderEventRef renderEventRef)
    {
        handlingFrame = true;
        try
        {
            // Some hosts render directly without a preceding animation callback.
            // Never acknowledge the *next* animation request again in this tick's render.
            if (sampleFrameRate && !tickSinceRender)
                mobilePerformanceMetrics.FrameRate.Observe(FrameTime, renderEventRef.Frame.Delta, animationTick: false);
            if (mobilePerformanceMetrics.IsEnabled)
            {
                mobilePerformanceMetrics.RecordDisplayLinkCadence(in renderEventRef.Frame);
                mobilePerformanceMetrics.BeginFrame();
            }
            base.Render(ref renderEventRef);
            if (mobilePerformanceMetrics.IsEnabled) mobilePerformanceMetrics.EndFrame();
            if (sampleFrameRate && (RootView.Flags & AnimationFlags) != 0)
                mobilePerformanceMetrics.FrameRate.RequestAnimation(tickSinceRender ? latestFrameTime : FrameTime);
        }
        finally { handlingFrame = false; tickSinceRender = false; }
    }
}
