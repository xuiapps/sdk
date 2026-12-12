using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class CloudAlignmentSlider(int index, string title, CloudFit fit, Action<float> changed, float initial = 1) : View
{
    private int pointer = -1;
    private Point startPosition;
    private bool dragging;
    public NFloat Value { get; private set; } = fit.Accepted ? initial : 0;
    private NFloat TrackWidth => NFloat.Max(1, Frame.Width - 24);

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(140, 50);

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || !fit.Accepted) return;
        if (e.Type == PointerEventType.Down && pointer < 0)
        {
            pointer = e.PointerId;
            startPosition = e.State.Position;
            dragging = false;
            CapturePointer(pointer, PointerGestures.DragHorizontalTentative);
        }
        if (pointer != e.PointerId) return;
        if (!dragging && e.Type == PointerEventType.Move)
        {
            var delta = e.State.Position - startPosition;
            if (NFloat.Abs(delta.X) <= 5 || NFloat.Abs(delta.X) <= NFloat.Abs(delta.Y)) return;
            dragging = true;
            CapturePointer(pointer, PointerGestures.Drag);
        }
        if (e.Type is PointerEventType.Move or PointerEventType.Up)
        {
            Value = NFloat.Clamp((e.State.Position.X - Frame.Left - 12) / TrackWidth, 0, 1);
            changed((float)Value);
            InvalidateRender();
        }
        if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            pointer = -1;
            if (e.Type != PointerEventType.LostCapture) ReleasePointer(e.PointerId);
        }
    }

    protected override void RenderCore(IContext ctx)
    {
        ctx.SetFill(PaleBlue);
        ctx.FillRect(Frame);
        var accent = ((index - 1) % 4) switch
        {
            0 => new Color(0x157C83FF),
            1 => new Color(0xAA592AFF),
            2 => new Color(0x925087FF),
            _ => new Color(0x4F7837FF)
        };
        var y = Frame.Top + 35;
        var start = Frame.Left + 12;
        var thumb = start + Value * TrackWidth;
        ctx.SetFont(new Font(13, "Inter"));
        ctx.SetFill(accent);
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Left;
        ctx.FillText(title, new(start, Frame.Top + 12));
        ctx.TextAlign = TextAlign.Right;
        ctx.SetFill(Ink);
        string label = !fit.Accepted ? "Fit uncertain · original" : Value == 0 ? "Original" :
            Value == 1 ? $"{fit.Overlap:P0} overlap · {fit.ErrorMm:F1} mm RMS" : $"{Value:P0} aligned";
        ctx.FillText(label, new(Frame.Right - 12, Frame.Top + 12));
        ctx.SetFill(Muted);
        ctx.FillRect(new Rect(start, y - 1, TrackWidth, 2));
        if (fit.Accepted)
        {
            ctx.SetFill(accent);
            ctx.FillRect(new Rect(start, y - 2, thumb - start, 4));
        }
        ctx.BeginPath(); ctx.Arc(new(thumb, y), 7, 0, MathF.Tau); ctx.Fill();
    }
}
