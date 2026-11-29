using System;
using NFloat = System.Runtime.InteropServices.NFloat;
using Xui.Core.Abstract;
using Xui.Core.Actual;
using Xui.Core.Canvas;
using Xui.Core.DI;

namespace Xui.Middleware.Emulator;

/// <summary>
/// Runs an application's desktop window on another runtime's client surface.
/// The host owns the window frame and size; mouse, keyboard, drawing and GPU
/// services remain those of the host. No native operating system is simulated.
/// </summary>
public sealed class WindowEmulatorPlatform(IRuntime host, DevicePlatform platform = DevicePlatform.Browser) : IRuntime
{
    /// <inheritdoc/>
    public IDispatcher MainDispatcher => host.MainDispatcher;

    /// <inheritdoc/>
    public IRunLoop CreateRunloop(Application application) => host.CreateRunloop(application);

    /// <inheritdoc/>
    public Xui.Core.Actual.IWindow CreateWindow(Xui.Core.Abstract.IWindow window, IServiceProvider services) =>
        new DesktopWindow(host.CreateWindow(window, services), new DesktopDeviceInfo(platform));

    private sealed class DesktopWindow(Xui.Core.Actual.IWindow host, IDeviceInfo device) : Xui.Core.Actual.IWindow
    {
        public Xui.Core.Abstract.IWindow? Abstract => host.Abstract;
        public IServiceProvider NextServiceProvider => host;
        public string Title { get => host.Title; set => host.Title = value; }
        public bool RequireKeyboard { get => host.RequireKeyboard; set => host.RequireKeyboard = value; }
        public ITextMeasureContext? TextMeasureContext => host.TextMeasureContext;
        public object? GetService(Type type) => type == typeof(IDeviceInfo) ? device : host.GetService(type);
        public void Show() => host.Show();
        public void Close() => host.Close();
        public void Invalidate() => host.Invalidate();
    }

    private sealed class DesktopDeviceInfo(DevicePlatform platform) : IDeviceInfo
    {
        public event Action? Changed { add { } remove { } }
        public DevicePlatform Platform => platform;
        public DeviceFormFactor FormFactor => DeviceFormFactor.Desktop;
        public PointerModel PointerModel => PointerModel.Mouse;
        public NFloat AccessibilityFontScale => 1;
        public bool PrefersReducedMotion => false;
        public bool PrefersHighContrast => false;
        public ColorScheme ColorScheme => ColorScheme.Light;
    }
}
