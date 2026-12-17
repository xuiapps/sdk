using Xui.Apps.DemoApp.Pages;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;

namespace Xui.Apps.DemoApp;

/// <summary>
/// Mobile-specific application root. It deliberately owns its navigation host so
/// the phone experience can evolve independently from the desktop DemoApp shell.
/// </summary>
public sealed class MobileDemoAppShell : View, IFullScreenView
{
    private readonly MobileNavigation navigation;

    public MobileDemoAppShell(MobilePerformanceMetrics performanceMetrics)
        : this(performanceMetrics, new MobileDemoMenu { Margin = (0, 16) }) { }

    /// <summary>Creates the real mobile shell with a host-selected demo catalogue.</summary>
    public MobileDemoAppShell(MobilePerformanceMetrics performanceMetrics, View demoMenu)
        : this(performanceMetrics, demoMenu, new MobilePerformanceOverlay(performanceMetrics)) { }

    /// <summary>Creates the shell with a host-selected diagnostics surface; null omits the optional overlay.</summary>
    public MobileDemoAppShell(MobilePerformanceMetrics performanceMetrics, View demoMenu, View? diagnosticsOverlay)
    {
        ArgumentNullException.ThrowIfNull(demoMenu);
        navigation = new MobileNavigation(new MobileHomePage(performanceMetrics.FrameRate, demoMenu), performanceMetrics, diagnosticsOverlay);
        this.AddProtectedChild(navigation);
    }

    private CancellationTokenSource? activationReader;

    protected override void OnActivate()
    {
        base.OnActivate();
        if (GetService(typeof(Xui.ToolKit.UI.Services.ILocalNotifications)) is not Xui.ToolKit.UI.Services.ILocalNotifications service ||
            GetService(typeof(Xui.Core.Actual.IDispatcher)) is not Xui.Core.Actual.IDispatcher dispatcher) return;
        activationReader = new CancellationTokenSource();
        _ = WatchReminders(service, dispatcher, activationReader.Token);
    }

    private async Task WatchReminders(Xui.ToolKit.UI.Services.ILocalNotifications service,
        Xui.Core.Actual.IDispatcher dispatcher, CancellationToken token)
    {
        try
        {
            await foreach (var route in service.ReadActivationsAsync(token))
            {
                if (!Guid.TryParse(route, out var id)) continue;
                dispatcher.Post(() =>
                {
                    if (token.IsCancellationRequested) return;
                    var page = new Pages.Tasks.TasksExample();
                    page.OpenTask(id);
                    navigation.PushExamplePage(page);
                });
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    protected override void OnDeactivate()
    {
        activationReader?.Cancel();
        activationReader?.Dispose();
        activationReader = null;
        base.OnDeactivate();
    }

    public override int Count => 1;

    public bool DrawsOpaqueFullScreen => navigation.DrawsOpaqueFullScreen;

    public override View this[int index] => index == 0
        ? navigation
        : throw new IndexOutOfRangeException();

    protected override Size MeasureCore(Size available, IMeasureContext context) =>
        navigation.Measure(available, context);

    protected override void ArrangeCore(Rect rect, IMeasureContext context) =>
        navigation.Arrange(rect, context);

    protected override void RenderCore(IContext context) => this.RenderChild(context, navigation);
}
