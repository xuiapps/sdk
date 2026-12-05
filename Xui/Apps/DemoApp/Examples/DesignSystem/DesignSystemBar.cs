using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Design;

namespace Xui.Apps.DemoApp.Examples.DesignSystem;

/// <summary>
/// A simple bar that renders Primary background with a label. Used for header/footer.
/// </summary>
internal class DesignSystemBar : View
{
    private readonly Label label;
    private readonly NFloat padding = 20;
    private IDesignSystem? design;

    public DesignSystemBar(string text, NFloat fontSize)
    {
        label = new Label { Text = text, FontSize = fontSize, FontWeight = Core.Canvas.FontWeight.SemiBold };
        this.AddProtectedChild(label);
    }

    public override int Count => 1;
    public override View this[int index] => index == 0 ? label : throw new IndexOutOfRangeException();

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var inner = new Size(available.Width - padding * 2, available.Height - padding * 2);
        var labelSize = label.Measure(inner, context);
        return new Size(available.Width, labelSize.Height + padding * 2);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var inner = new Size(rect.Width - padding * 2, rect.Height - padding * 2);
        var labelSize = label.Measure(inner, context);
        label.Arrange(new Rect(
            rect.X + padding,
            rect.Y + (rect.Height - labelSize.Height) / 2,
            inner.Width,
            labelSize.Height), context);
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        design = this.GetService<IDesignSystem>();
        if (design is not null) design.Changed += TokensChanged;
        TokensChanged(DesignSystemChange.All);
    }

    protected override void OnDeactivate()
    {
        if (design is not null) design.Changed -= TokensChanged;
        design = null;
        base.OnDeactivate();
    }

    private void TokensChanged(DesignSystemChange changes)
    {
        if (design is not null) label.TextColor = design.Colors.Primary.Foreground;
        InvalidateRender();
    }

    protected override void RenderCore(IContext context)
    {
        if (design is not null)
        {
            context.SetFill(design.Colors.Primary.Background);
            context.BeginPath();
            context.RoundRect(Frame, CornerRadius.Min(design.Shape.Large, new CornerRadius(Frame.Height / 2)));
            context.Fill();
        }
        base.RenderCore(context);
    }
}
