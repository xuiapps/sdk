using Xui.Middleware.Emulator;

namespace Xui.Apps.TestApp.Desktop;

internal sealed class DesktopMobileEmulatorExample : Example
{
    public DesktopMobileEmulatorExample()
    {
        Title = "Mobile Emulator";
        Content = new EmulatorView(services => new MainWindow(services))
        {
            Id = "MobileEmulator.Phone",
        };
    }
}
