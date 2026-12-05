using Xui.Core.UI;

namespace Xui.Apps.BlankApp;

public sealed class AboutPage : VerticalStack
{
    public AboutPage()
    {
        Id = "Page.About";
        Margin = 24;
        Add(new Label { Text = "Built with Xui", FontFamily = "Inter", FontSize = 24, Margin = 8 });
        Add(new Label { Text = "Shared C# views. Native runtimes.", FontFamily = "Inter", FontSize = 16, Margin = 8 });
    }
}
