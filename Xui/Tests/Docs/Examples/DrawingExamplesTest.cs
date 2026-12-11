using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Docs.Animation;
using Xui.Apps.DemoApp.Docs.Views;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.DI;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Test.Actual;
using Xunit;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Tests.Docs.Examples;

public sealed class DrawingExamplesTest
{
    [Fact]
    public void ReversingTheFiniteAnimationPreservesItsCurrentPictureAndEventuallyBecomesIdle()
    {
        var view = new TransitionView();
        using var host = new ExampleHost(view);
        var initial = host.Render();
        host.Click(view);
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromMilliseconds(300));
        var halfway = host.Render();
        Assert.NotEqual(initial, halfway);
        Assert.True(view.Flags.HasFlag(View.ViewFlags.Animated));

        // Retarget from the currently displayed position rather than an old endpoint.
        host.Click(view);
        view.Animate(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(300));
        Assert.Equal(halfway, host.Render());
        view.Animate(TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(900));
        Assert.Equal(initial, host.Render());
        Assert.False(view.Flags.HasFlag(View.ViewFlags.Animated));
        view.Animate(TimeSpan.FromMilliseconds(900), TimeSpan.FromSeconds(10));
        Assert.Equal(initial, host.Render());
        Assert.False(view.Flags.HasFlag(View.ViewFlags.Animated));
    }

    [Fact]
    public void ReducedMotionSettlesTheAnimationAndDeviceSubscriptionFollowsActivation()
    {
        var device = new MotionDevice();
        var view = new TransitionView();
        using var host = new ExampleHost(view, device);
        Assert.Equal(1, device.SubscriptionCount);
        var initial = host.Render();
        host.Click(view);
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromMilliseconds(150));
        var moving = host.Render();

        device.ReduceMotion();
        var settled = host.Render();
        Assert.NotEqual(initial, settled);
        Assert.NotEqual(moving, settled);
        view.Animate(TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(800));
        Assert.Equal(settled, host.Render());
        Assert.False(view.Flags.HasFlag(View.ViewFlags.Animated));

        host.Window.RootView.Content = null;
        Assert.Equal(0, device.SubscriptionCount);
        host.Window.RootView.Content = view;
        Assert.Equal(1, device.SubscriptionCount);
        Assert.Equal(settled, host.Render());
        host.Click(view);
        Assert.Equal(initial, host.Render());
        Assert.False(view.Flags.HasFlag(View.ViewFlags.Animated));
    }

    [Fact]
    public void StatusSubscriptionStopsWhileDetachedAndDisplaysLatestValueOnReturn()
    {
        var source = new StatusSource();
        var view = new StatusView(source);
        using var host = new ExampleHost(view);
        host.Render();
        source.Publish("Active update");
        Assert.True(view.Flags.HasFlag(View.ViewFlags.RenderChanged));
        Assert.Contains("Active update", host.Text());

        host.Window.RootView.Content = null;
        view.RenderWithSoftwareForTest();
        source.Publish("Published while away");
        Assert.False(view.Flags.HasFlag(View.ViewFlags.RenderChanged));

        host.Window.RootView.Content = view;
        Assert.Contains("Published while away", host.Text());
        host.Window.RootView.Content = null;
        view.RenderWithSoftwareForTest();
        source.Publish("Second inactive update");
        Assert.False(view.Flags.HasFlag(View.ViewFlags.RenderChanged));
    }

    private sealed class ExampleHost : IDisposable
    {
        private readonly ServiceProvider services;
        public Window Window { get; }

        public ExampleHost(View content, IDeviceInfo? device = null)
        {
            var registrations = new ServiceCollection()
                .AddSingleton<IRuntime>(new TestPlatform())
                .AddSingleton<Xui.Core.Canvas.IFontSource>(Xui.Core.Fonts.Inter.Source);
            if (device is not null) registrations.AddSingleton(device);
            services = registrations.BuildServiceProvider();
            Window = new Window(services)
            {
                DisplayArea = new(0, 0, 400, 600), SafeArea = new(0, 0, 400, 600), Content = content
            };
        }

        public string Render() => Window.RootView.RenderWithSoftwareForTest();

        public string[] Text() => XDocument.Parse(Render()).Descendants()
            .Where(element => element.Name.LocalName == "text").Select(element => element.Value).ToArray();

        public void Click(View target)
        {
            var position = target.LocalToGlobal(target.Frame.Center);
            var down = new MouseDownEventRef { Position = position, Button = MouseButton.Left };
            Window.OnMouseDown(ref down);
            var up = new MouseUpEventRef { Position = position, Button = MouseButton.Left };
            Window.OnMouseUp(ref up);
        }

        public void Dispose()
        {
            Window.RootView.Content = null;
            Window.Dispose();
            services.Dispose();
        }
    }

    private sealed class MotionDevice : IDeviceInfo
    {
        private Action? changed;
        public int SubscriptionCount { get; private set; }
        public event Action? Changed
        {
            add { changed += value; SubscriptionCount++; }
            remove { changed -= value; SubscriptionCount--; }
        }
        public bool PrefersReducedMotion { get; private set; }
        public DevicePlatform Platform => DevicePlatform.iOS;
        public DeviceFormFactor FormFactor => DeviceFormFactor.Mobile;
        public PointerModel PointerModel => PointerModel.Touch;
        public NFloat AccessibilityFontScale => 1;
        public bool PrefersHighContrast => false;
        public ColorScheme ColorScheme => ColorScheme.Light;
        public void ReduceMotion() { PrefersReducedMotion = true; changed?.Invoke(); }
    }
}

internal static class DrawingTestRendering
{
    internal static string RenderWithSoftwareForTest(this View view) => new SVGDocument
    {
        Content = view, Size = (400, 600), FontUris = Xui.Core.Fonts.Inter.URIs
    }.RenderFigure(view.GetType().Name);
}
