using System;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Middleware.Emulator.Devices;
using Xui.Middleware.Emulator.UI.Phone;
using AppWindow = Xui.Core.Abstract.Window;

namespace Xui.Middleware.Emulator;

/// <summary>
/// Embeds a mobile window inside an existing view tree, with phone chrome and
/// translated touch input. The host supplies rendering resources and the frame clock.
/// </summary>
public sealed class EmulatorView : View, IDisposable
{
    private readonly Func<IServiceProvider, AppWindow> createWindow;
    private readonly PhoneFrameView phone = new(DeviceProfiles.IPhone15Pro);
    private AppWindow? appWindow;
    private AppWindow? hostWindow;
    private EmulatedWindow? surface;
    private View? retainedContent;
    private bool running, disposed;

    /// <summary>Creates an embedded iPhone emulator for the supplied application window factory.</summary>
    public EmulatorView(Func<IServiceProvider, AppWindow> createWindow)
    {
        this.createWindow = createWindow ?? throw new ArgumentNullException(nameof(createWindow));
        AddProtectedChild(phone);
    }

    /// <summary>The isolated mobile window, created when this view first becomes active.</summary>
    public AppWindow? AppWindow => appWindow;

    /// <summary>The phone display rectangle in the host view's coordinate space.</summary>
    public Rect ScreenFrame => phone.ScreenFrame;

    /// <inheritdoc/>
    public override int Count => 1;
    /// <inheritdoc/>
    public override View this[int index] => index == 0 ? phone : throw new IndexOutOfRangeException();
    /// <inheritdoc/>
    public override bool Focusable => true;

    /// <inheritdoc/>
    protected override void OnActivate()
    {
        base.OnActivate();
        ObjectDisposedException.ThrowIf(disposed, this);
        running = true;
        if (appWindow is null)
        {
            if (!this.TryFindParent<RootView>(out var root))
                throw new InvalidOperationException("An emulator must be attached to a host window.");
            var host = hostWindow = root.Window;
            var runtime = new EmbeddedRuntime(this, host);
            appWindow = createWindow(new WindowServices(host.Context, runtime));
            retainedContent = appWindow.RootView.Content;
            host.DisposeQueue.Add(this);
        }
        else appWindow.RootView.Content = retainedContent;
        RequestRender();
    }

    /// <inheritdoc/>
    protected override void OnDeactivate()
    {
        running = false;
        Blur();
        if (appWindow is not null)
        {
            appWindow.RootView.FocusedView = null;
            retainedContent = appWindow.RootView.Content;
            appWindow.RootView.Content = null;
        }
        base.OnDeactivate();
    }

    private void RequestRender()
    {
        if (!running || disposed) return;
        phone.InvalidateRender();
        RequestAnimationFrame();
        // Mobile invalidation can arrive while the host tree is already dirty.
        // Always schedule its native paint as well as invalidating retained content.
        hostWindow?.Invalidate();
    }

    /// <inheritdoc/>
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        phone.Measure(available, context);
        return available;
    }

    /// <inheritdoc/>
    protected override void ArrangeCore(Rect rect, IMeasureContext context) => phone.Arrange(rect, context);

    /// <inheritdoc/>
    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        base.AnimateCore(previous, current);
        if (!running || surface is null) return;
        var frame = new FrameEventRef(previous, current);
        surface.OnAnimationFrame(ref frame);
        KeepMobileAnimationRunning();
    }

    /// <inheritdoc/>
    protected override void RenderCore(IContext context)
    {
        base.RenderCore(context);
        KeepMobileAnimationRunning();
    }

    private void KeepMobileAnimationRunning()
    {
        // The mobile root is a separate tree: its animation flags do not propagate
        // through the phone view to the desktop root automatically.
        if (running && appWindow is not null &&
            (appWindow.RootView.Flags & (ViewFlags.Animated | ViewFlags.DescendantAnimated)) != 0)
            RequestRender();
    }

    /// <inheritdoc/>
    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase == EventPhase.Tunnel && e.Type == PointerEventType.Down && ScreenFrame.Contains(e.State.Position))
            Focus();
    }

    /// <inheritdoc/>
    public override void OnKeyDown(ref KeyEventRef e) => surface?.OnKeyDown(ref e);

    /// <inheritdoc/>
    public override void OnChar(ref KeyEventRef e) => surface?.OnChar(ref e);

    /// <summary>Releases the mobile window without closing the desktop host.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        running = false;
        if (appWindow is not null)
        {
            appWindow.RootView.FocusedView = null;
            appWindow.RootView.Content = null;
            appWindow.Dispose();
        }
        appWindow = null;
        retainedContent = null;
        surface = null;
        hostWindow = null;
    }

    private sealed class WindowServices(IServiceProvider applicationServices, IRuntime runtime) : IServiceProvider
    {
        public object? GetService(Type type) => type == typeof(IRuntime) ? runtime : applicationServices.GetService(type);
    }

    private sealed class EmbeddedRuntime(EmulatorView owner, AppWindow host) : IRuntime
    {
        public IDispatcher MainDispatcher => host.Runtime.MainDispatcher;
        public IRunLoop CreateRunloop(Xui.Core.Abstract.Application application) =>
            throw new NotSupportedException("Embedded windows use the host run loop.");

        public IWindow CreateWindow(Xui.Core.Abstract.IWindow window, IServiceProvider services)
        {
            if (owner.surface is not null)
                throw new InvalidOperationException("An emulator view hosts one mobile window.");
            var platform = new EmulatedPlatform(DeviceProfiles.IPhone15Pro, services, host.Actual,
                owner.RequestRender, () => { }, owner.RequestRender);
            var surface = owner.surface = new EmulatedWindow(window, platform);
            owner.phone.Attach(surface);
            return surface;
        }
    }
}
