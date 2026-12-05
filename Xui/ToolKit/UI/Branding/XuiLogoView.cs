using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;

namespace Xui.ToolKit.UI.Branding;

/// <summary>The Xui mark rendered as resolution-independent paths.</summary>
public sealed class XuiLogoView : View
{
    /// <inheritdoc/>
    protected override Size MeasureCore(Size available, IMeasureContext context) => (96, 96);
    /// <inheritdoc/>
    protected override void RenderCore(IContext context)
    {
        var scale = nfloat.Min(Frame.Width, Frame.Height) / 64;
        context.Save();
        context.Translate((Frame.X + (Frame.Width - 64 * scale) / 2, Frame.Y + (Frame.Height - 64 * scale) / 2));
        context.Scale((scale, scale));
        XuiLogo.Instance.Render(context);
        context.Restore();
    }
}
