namespace Xui.Apps.DemoApp.Desktop;

/// <summary>Features offered by a desktop gallery host.</summary>
public sealed record DesktopDemoOptions
{
    /// <summary>Includes the mobile emulator in navigation and the overview.</summary>
    public bool ShowMobileEmulator { get; init; } = true;
}
