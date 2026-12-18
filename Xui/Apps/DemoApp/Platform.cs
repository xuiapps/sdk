using Xui.Core.Actual;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Xui.Apps.DemoApp;

public static class Platform
{
    public static IHostBuilder UseRuntime(this IHostBuilder @this) =>
        @this.ConfigureServices(config =>
        {
            config.AddSingleton<Xui.Core.Canvas.IFontSource>(Xui.Core.Fonts.Inter.Source);
            config.AddSingleton<LayoutFrameInstruments>();
            config.AddSingleton<Xui.Core.Debug.IInstruments>(services => services.GetRequiredService<LayoutFrameInstruments>());
#if BROWSER
            config.AddSingleton(new Desktop.DesktopDemoOptions { ShowMobileEmulator = BrowserDemoOptions.ShowMobileEmulator });
#endif
#if MACOS || WINDOWS || IOS || ANDROID || BROWSER
            IRuntime? runtime = null;
#if MACOS && EMULATOR
            runtime = new Xui.Middleware.Emulator.EmulatorAppPlatform(
                new Xui.Runtime.MacOS.Actual.MacOSPlatform());
#elif WINDOWS && EMULATOR
            runtime = new Xui.Middleware.Emulator.EmulatorAppPlatform(
                new Xui.Runtime.Windows.Actual.Win32Platform());
#elif BROWSER && EMULATOR
            var browser = new Xui.Runtime.Browser.Actual.BrowserPlatform();
            if (BrowserDemoOptions.Installed && BrowserDemoOptions.Demo is null)
            {
                config.AddSingleton<Xui.Core.DI.IDeviceInfo>(new InstalledDeviceInfo());
                runtime = browser;
            }
            else
            {
                runtime = BrowserDemoOptions.Demo is not null || BrowserDemoOptions.Desktop
                    ? new Xui.Middleware.Emulator.WindowEmulatorPlatform(browser)
                    : new Xui.Middleware.Emulator.EmulatorAppPlatform(browser, compact: BrowserDemoOptions.Embedded);
            }
#elif IOS
            runtime = new Xui.Runtime.IOS.Actual.IOSPlatform();
#elif ANDROID
            runtime = new Xui.Runtime.Android.Actual.AndroidPlatform();
#elif MACOS
            runtime = new Xui.Runtime.MacOS.Actual.MacOSPlatform();
#elif WINDOWS
            runtime = new Xui.Runtime.Windows.Actual.Win32Platform();
#elif BROWSER
            runtime = new Xui.Runtime.Browser.Actual.BrowserPlatform();
#endif
#if DEVTOOLS
            runtime = new Xui.Middleware.DevTools.DevToolsPlatform(runtime);
#endif
            config.AddSingleton<IRuntime>(runtime!);
#else
            throw new PlatformNotSupportedException();
#endif
        });
}
