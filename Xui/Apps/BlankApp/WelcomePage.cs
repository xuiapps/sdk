using Xui.Core.UI;

namespace Xui.Apps.BlankApp;

public sealed class WelcomePage : VerticalStack
{
    public WelcomePage()
    {
        Id = "Page.Welcome";
        Margin = 24;
        Add(new Label { Text = "Your first page is a tree of C# views.", FontFamily = "Inter", FontSize = 16, Margin = 8 });
    }
}
