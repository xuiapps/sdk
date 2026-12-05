namespace Xui.Apps.DemoApp.Docs.Input;

// xui-demo: input/zoom-pad
#region ZoomPad
using System.Globalization;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using NFloat = System.Runtime.InteropServices.NFloat;

public sealed class ZoomPad : View
{
    private NFloat scale = 1;
    private int displayedPercent = 100;
    private string scaleLabel = "Scale: 100%";
    public override bool Focusable => true;

    public override void OnZoom(ref ZoomEventRef e)
    {
        if (e.Handled || !NFloat.IsFinite(e.ScaleFactor) || e.ScaleFactor <= 0) return;
        SetScale(scale * e.ScaleFactor);
        e.Handled = true;
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || e.Type != PointerEventType.Down) return;
        Focus();
        SetScale(scale >= 2 ? 0.5f : scale + 0.25f);
    }

    public override void OnKeyDown(ref KeyEventRef e)
    {
        if (e.Key == VirtualKey.Up) SetScale(scale * 1.1f);
        else if (e.Key == VirtualKey.Down) SetScale(scale / 1.1f);
        else return;
        e.Handled = true;
    }

    private void SetScale(NFloat value)
    {
        scale = NFloat.Clamp(value, 0.5f, 2);
        var percent = (int)(scale * 100);
        if (percent != displayedPercent)
        {
            displayedPercent = percent;
            scaleLabel = "Scale: " + percent.ToString(CultureInfo.InvariantCulture) + "%";
        }
        InvalidateRender();
    }
    protected override void OnDeactivate() { Blur(); base.OnDeactivate(); }

    protected override void RenderCore(IContext context)
    {
        context.Save();
        try
        {
            context.SetFill(new Color(0xFAF7FFFF));
            context.FillRect(Frame);
            context.SetFill(new Color(0x8538CEFF));
            context.BeginPath();
            context.Arc((Frame.X + Frame.Width / 2, Frame.Y + Frame.Height / 2), 60 * scale, 0, NFloat.Pi * 2);
            context.Fill();
            context.SetFont(new Font(16, "Inter"));
            context.TextAlign = TextAlign.Center;
            context.TextBaseline = TextBaseline.Middle;
            context.FillText(scaleLabel, (Frame.X + Frame.Width / 2, Frame.Y + 80));
            context.FillText("Tap to zoom, or use Up / Down", (Frame.X + Frame.Width / 2, Frame.Bottom - 80));
        }
        finally { context.Restore(); }
    }
}
#endregion
