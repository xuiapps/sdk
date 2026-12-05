using Xui.Core.Canvas;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Apps.DemoApp;

/// <summary>The shared soft-shadow card treatment for the home screen and mobile demos.</summary>
internal sealed class MobileDemoCard : Card
{
    internal const int SharedShadowExtent = 12;
    internal static readonly Color SharedShadowColor = new(0f, 0f, 0f, 0.06f);

    public MobileDemoCard()
    {
        UseCompositionGroup = true;
        ShadowExtent = SharedShadowExtent;
        ShadowColor = SharedShadowColor;
    }
}
