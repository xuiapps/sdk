namespace Xui.Apps.DemoApp.Docs.State;

#region ServiceComposition
using System;
using Microsoft.Extensions.DependencyInjection;
using Xui.Core.Abstract;
using Xui.Core.DI;
using Xui.Core.UI;

public sealed class GreetingService
{
    public string For(string name) => $"Welcome, {name}.";
}

public sealed class GreetingWindow : Window
{
    public GreetingWindow(IServiceProvider context, GreetingService greetings) : base(context)
    {
        Title = "Shared services";
        Content = new Label { Text = greetings.For("Gigi"), FontSize = 24, Margin = 24 };
    }
}

public sealed class GreetingApplication(IServiceProvider context) : Application(context)
{
    public override void Start() => this.CreateAndShowMainWindowOnce<GreetingWindow>();
}

public static class ServiceComposition
{
    // Call this from the starter's existing ConfigureServices callback.
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton<GreetingService>();
        services.AddScoped<GreetingWindow>();
        services.AddScoped<GreetingApplication>();
    }
}
#endregion
