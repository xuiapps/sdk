using System;
using Xui.Core.Canvas;
using Xui.GPU.Backends;
using Xui.GPU.Hardware;
using Xui.Core.DI;
using Xui.Middleware.Emulator.Devices;

namespace Xui.Middleware.Emulator;

/// <summary>
/// The mobile environment presented to an app running inside an emulator host.
/// It owns mobile-facing services and exposes only narrow host lifecycle requests.
/// </summary>
internal sealed class EmulatedPlatform
{
    private readonly IServiceProvider hostServices;
    private readonly Action show, close, requestRender;

    public EmulatedPlatform(EmulatorAppWindow hostWindow, IServiceProvider applicationServices)
        : this(hostWindow.CurrentDevice, applicationServices, hostWindow.Actual,
            hostWindow.Show, hostWindow.Actual.Close, hostWindow.Invalidate) { }

    internal EmulatedPlatform(DeviceProfile device, IServiceProvider applicationServices,
        IServiceProvider hostServices, Action show, Action close, Action requestRender)
    {
        Device = device;
        this.hostServices = hostServices;
        this.show = show;
        this.close = close;
        this.requestRender = requestRender;
        Services = new EmulatedServiceProvider(this, applicationServices);
    }

    public DeviceProfile Device { get; }
    public IServiceProvider Services { get; }
    public void Show() => show();
    public void Close() => close();
    public void RequestRender() => requestRender();

    private sealed class EmulatedServiceProvider(EmulatedPlatform platform, IServiceProvider applicationServices) : IServiceProvider
    {
        private readonly EmulatedDeviceInfo deviceInfo = new(platform);
        private readonly EmulatedHapticFeedback haptics = new();
        private readonly EmulatedVibration vibration = new();

        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IDeviceInfo))
                return deviceInfo;

            if (serviceType == typeof(Xui.Core.Actual.IHapticFeedback))
                return applicationServices.GetService(serviceType) ?? haptics;
            if (serviceType == typeof(Xui.Core.Actual.IVibration))
                return applicationServices.GetService(serviceType) ?? vibration;

            // Images are platform resources. The emulated app renders through the
            // host's native context, so its image handles must come from that same
            // native image pipeline.
            if (serviceType == typeof(IImage))
                return platform.hostServices.GetService(serviceType);

            // The emulated display is rendered by the host hardware. Keep the
            // shader generator paired with that GPU so the app generates MSL for
            // Metal hosts and HLSL for Direct3D hosts, rather than selecting from
            // the emulated phone's nominal platform.
            if (serviceType == typeof(IGpuDevice) || serviceType == typeof(IShaderBackend))
                return platform.hostServices.GetService(serviceType);

            // The mobile surface must not expose the desktop composition runtime.
            if (serviceType == typeof(Xui.Core.Actual.IRuntime))
                return null;

            return applicationServices.GetService(serviceType);
        }
    }
}
