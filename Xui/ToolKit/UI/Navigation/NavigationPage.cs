using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;

namespace Xui.ToolKit.UI.Navigation;

/// <summary>A page title, optional Back button, and a content view.</summary>
public sealed class NavigationPage : ViewCollection
{
    private readonly View content;
    private readonly Label title;
    private readonly Button? back;

    /// <summary>Creates page chrome around application content.</summary>
    public NavigationPage(string title, View content, Action? goBack = null)
    {
        this.content = content;
        this.title = new Label { Text = title, FontFamily = "Inter", FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Middle };
        Add(content); Add(this.title);
        if (goBack is not null)
        {
            back = new Button { Id = "Back", Text = "‹ Back", Variant = ButtonVariant.Text, Clicked = goBack,
                VerticalAlignment = VerticalAlignment.Middle };
            Add(back);
        }
    }
    /// <inheritdoc/>
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        back?.Measure((80, 64), context);
        title.Measure((nfloat.Max(0, available.Width - (back is null ? 48 : 192)), 64), context);
        content.Measure((available.Width, nfloat.Max(0, available.Height - 64)), context);
        return available;
    }
    /// <inheritdoc/>
    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        back?.Arrange((rect.X + 8, rect.Y, 80, 64), context);
        var inset = back is null ? 24 : 96;
        title.Arrange((rect.X + inset, rect.Y, nfloat.Max(0, rect.Width - inset * 2), 64), context);
        content.Arrange((rect.X, rect.Y + 64, rect.Width, nfloat.Max(0, rect.Height - 64)), context);
    }
}
