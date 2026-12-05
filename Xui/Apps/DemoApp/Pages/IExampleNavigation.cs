using Xui.Apps.DemoApp.Examples;
using Xui.Core.UI;

namespace Xui.Apps.DemoApp.Pages;

/// <summary>Common navigation operations used by DemoApp's desktop and mobile shells.</summary>
internal interface IExampleNavigation
{
    void PopExample();

    void PushExamplePage(Example page);

    void PushExamplePage<TPage>() where TPage : Example, new();
}

internal static class ExampleNavigationExtensions
{
    public static bool TryFindExampleNavigation(this View view, out IExampleNavigation? navigation)
    {
        foreach (var parent in view.Parents())
        {
            if (parent is IExampleNavigation candidate)
            {
                navigation = candidate;
                return true;
            }
        }

        navigation = null;
        return false;
    }
}
