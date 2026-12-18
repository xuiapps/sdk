namespace Xui.Apps.DemoApp.Examples;

/// <summary>Allows an example to replace its desktop composition when hosted on a phone.</summary>
internal interface IMobileExamplePresentation
{
    void UseMobilePresentation();

    /// <summary>Allows scrolling content to paint beneath the shell header and system safe areas.</summary>
    bool DrawsUnderHeader => false;

    /// <summary>Show only a floating back chevron over a full-screen example.</summary>
    bool OverlayBackButton => false;
    void SetControlInsets(Xui.Core.Math2D.Frame insets) { }
}
