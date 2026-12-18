using Xui.Apps.DemoApp.Desktop;

namespace Xui.Apps.DemoApp.Pages.Circuits;

// The four game sources beside this wrapper are shared with xuiapps/circuits.
// Keep them identical so DemoApp can build without a sibling checkout.
public sealed class CircuitsExample : Example, IDesktopFullPage
{
    public CircuitsExample()
    {
        Title = "Circuits";
        Content = new global::Circuits.GameView();
    }
}
