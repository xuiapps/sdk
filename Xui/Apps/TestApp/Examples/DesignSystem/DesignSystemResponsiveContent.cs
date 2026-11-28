using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using static Xui.Core.UI.Layout.Grid.TrackSize;

namespace Xui.Apps.TestApp.Examples.DesignSystem;

/// <summary>Chooses the desktop dashboard or dedicated phone composition for the design-system demo.</summary>
internal sealed class DesignSystemResponsiveContent : View
{
    private readonly View desktopContent;
    private View activeContent;
    private MobileDesignSystemView? mobileContent;
    private bool? stacked;

    public DesignSystemResponsiveContent(View desktopContent)
    {
        this.desktopContent = desktopContent;
        activeContent = desktopContent;
        AddProtectedChild(desktopContent);
    }

    public void UseMobilePresentation()
    {
        if (mobileContent is not null)
            return;

        mobileContent = new MobileDesignSystemView();
        activeContent = mobileContent;
        AddProtectedChild(mobileContent);
        Invalidate();
    }

    public override int Count => 1;

    public override View this[int index] => index == 0 ? activeContent : throw new IndexOutOfRangeException();

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        if (mobileContent is null && desktopContent is Grid grid && stacked != (available.Width < 900))
        {
            stacked = available.Width < 900;
            grid.TemplateColumns = stacked.Value ? [Fr(1)] : [Px(440), Fr(1)];
            grid.TemplateRows = stacked.Value ? [Fr(1), Fr(1)] : [Fr(1)];
            grid[1][Grid.ColumnStart] = stacked.Value ? 1 : 2;
            grid[1][Grid.RowStart] = stacked.Value ? 2 : 1;
        }
        return activeContent.Measure(available, context);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context) => activeContent.Arrange(rect, context);

    protected override void RenderCore(IContext context) => this.RenderChild(context, activeContent);
}
