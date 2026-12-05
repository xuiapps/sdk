using Xui.Core.UI;

namespace Xui.Apps.DemoApp.Pages.Testing;

/// <summary>Retains the SDK prototype's hover, press, and animation exercise.</summary>
public sealed class HoverCardsExample : Example
{
    public HoverCardsExample()
    {
        Title = "Hover Cards";
        Content = new ScrollView
        {
            Content = new VerticalStack
            {
                Margin = 24,
                Content =
                [
                    new FeatureCard { Id = "Testing.HoverCard", Title = "Pointer feedback", Line1 = "Hover to raise the card.", Line2 = "Press to highlight it.", Margin = 8 },
                    new FeatureCard { Title = "Frame callbacks", Line1 = "Enter and leave to reverse", Line2 = "the animated transition.", Margin = 8 },
                ],
            },
        };
    }
}
