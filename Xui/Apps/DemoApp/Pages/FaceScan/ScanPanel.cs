using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Layout;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

// All review stages share the same viewport and insets. Capture uses the space
// left above its pose guide so the live camera can retain a taller field of view.
internal sealed class ScanPanel : FlexBox
{
    private readonly View viewport;
    private bool capturing;

    public ScanPanel(View viewport)
    {
        this.viewport = viewport;
        FlexDirection = Direction.Column;
        Margin = 8;
        RowGap = 8;
        Add(viewport);
    }

    public bool Capturing
    {
        get => capturing;
        set
        {
            if (value == capturing) return;
            capturing = value;
            viewport[Grow] = value ? 1 : 0;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var height = NFloat.Clamp(available.Width * 5 / 8, 100, 300);
        viewport.MinimumHeight = capturing ? 0 : height;
        viewport.MaximumHeight = capturing ? NFloat.PositiveInfinity : height;
        return base.MeasureCore(available, context);
    }
}
