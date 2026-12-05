using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xui.Apps.DemoApp;
using Xui.Apps.DemoApp.Pages.WindowModes.MacOS;
using Xui.Core.DI;

#if BROWSER
var browserHost = Microsoft.AspNetCore.Components.WebAssembly.Hosting.WebAssemblyHostBuilder.CreateDefault(args).Build();
#if XUI_BROWSER_AOT
await Xui.Runtime.Browser.Actual.BrowserPlatform.InitializeAsync(".NET 10 · AOT");
#elif DEBUG
await Xui.Runtime.Browser.Actual.BrowserPlatform.InitializeAsync(".NET 10 · interpreter · Debug");
#else
await Xui.Runtime.Browser.Actual.BrowserPlatform.InitializeAsync(".NET 10 · interpreter / Jiterpreter · Release");
#endif
DemoAppBootstrap.Run();
await browserHost.RunAsync();
return 0;
#elif !ANDROID
return DemoAppBootstrap.Run(args);
#endif

public static class DemoAppBootstrap
{
    public static int Run(string[]? args = null)
    {
#if BROWSER
        var launch = DocumentationDemoLaunch.Parse(BrowserDemoOptions.Demo is { } id ? ["--demo", id] : []);
#else
        var launch = DocumentationDemoLaunch.Parse(args ?? []);
#endif
        return new HostBuilder()
            .UseRuntime()
            .ConfigureServices(config => config
                .AddSingleton(launch)
                .AddScoped<MainWindow>()
#if DESKTOP
                .AddScoped<Func<Xui.Apps.DemoApp.Pages.Testing.ClockWindow>>(services =>
                    () => new Xui.Apps.DemoApp.Pages.Testing.ClockWindow(services))
#endif
                .AddTransient<StandardDesktopWindow>()
                .AddTransient<TitledUnifiedCompactDesktopWindow>()
                .AddTransient<TitledUnifiedDesktopWindow>()
                .AddTransient<UntitledDesktopWindow>()
                .AddTransient<UntitledUnifiedCompactDesktopWindow>()
                .AddTransient<UntitledUnifiedDesktopWindow>()
                .AddTransient<TitledUnifiedCompactAcrylicDesktopWindow>()
                .AddTransient<UntitledUnifiedGlassDesktopWindow>()
                .AddTransient<UntitledUnifiedAcrylicDesktopWindow>()
                .AddTransient<GalleryTitleDesktopWindow>()
                .AddTransient<UntitledGlassDesktopWindow>()
                .AddTransient<UntitledUnifiedCompactGlassDesktopWindow>()
                .AddTransient<TransparentDesktopWindow>()
                .AddTransient<TransparentUnifiedCompactDesktopWindow>()
                .AddTransient<TransparentUnifiedDesktopWindow>()
                .AddTransient<BorderlessDesktopWindow>()
                .AddTransient<BorderlessUnifiedCompactDesktopWindow>()
                .AddTransient<BorderlessUnifiedDesktopWindow>()
                .AddScoped<Application>())
            .Build()
            .Run<Application>();
    }
}
