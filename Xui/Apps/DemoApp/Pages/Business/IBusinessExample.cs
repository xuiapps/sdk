using Xui.Core.Canvas;

namespace Xui.Apps.DemoApp.Pages.Business;

/// <summary>Mobile business demos use a minimal header with their own colors.</summary>
internal interface IBusinessExample
{
    Color? Surface => null;
    /// <summary>Optional tab bar background below the bottom safe edge.</summary>
    Color? BottomSurface => null;
    Color? BackColor => null;
}

/// <summary>Business pages that supply their own header and extend under the home indicator.</summary>
internal interface IMobileBusinessLayout : IBusinessExample
{
    Xui.Core.UI.View CreateHeader();
    void SetBottomInset(System.Runtime.InteropServices.NFloat bottom);
}
