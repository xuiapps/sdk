using Xui.Core.Abstract;
using Xui.Core.DI;
using Xui.ToolKit.UI.Branding;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Navigation;

namespace Xui.Apps.BlankApp;

public sealed class MainWindow : Window
{
    public MainWindow(IServiceProvider context) : base(context)
    {
        Title = "Hello, Xui!";
        var desktop = GetService(typeof(IDeviceInfo)) is IDeviceInfo { FormFactor: DeviceFormFactor.Desktop };
        Content = new DesignSystemView(new NavigationShell("Hello, Xui!", new XuiLogoView(),
        [
            new("Welcome", "Hello, Xui!", () => new WelcomePage()),
            new("Counter", "Counter", () => new CounterPage()),
            new("About", "About", () => new AboutPage()),
        ], desktop));
    }
}
