using Xui.Core.Canvas;
using Xui.Core.UI;

namespace Xui.ToolKit.UI.Widgets;

/// <summary>
/// A full-width action row. A quick tap presents its feedback before the action
/// can replace the row, while an ancestor drag can cancel a pending press.
/// </summary>
public class RowButton : Button
{
    /// <summary>Creates a left-aligned text row with a minimum 44-point target.</summary>
    public RowButton()
    {
        Variant = ButtonVariant.Text;
        Role = ColorRole.Neutral;
        LabelTextAlign = TextAlign.Left;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        MinimumHeight = 44;
        WaitForPressFeedback = true;
    }
}
