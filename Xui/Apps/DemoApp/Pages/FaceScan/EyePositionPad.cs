using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

internal sealed class EyePositionPad(EyeOffset initial, Action<EyeOffset> changed) : View
{
    private EyeOffset offset = initial;
    private int pointer = -1;
    private Rect Track => new(Frame.Left + 12, Frame.Top + 28,
        NFloat.Max(1, Frame.Width - 24), NFloat.Max(1, Frame.Height - 72));

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(140, 150);

    public void Reset() => SetOffset(default);

    private void SetOffset(EyeOffset value)
    {
        if (offset == value) return;
        offset = value;
        changed(value);
        InvalidateRender();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble) return;
        var p = e.State.Position;
        var track = Track;
        if (e.Type == PointerEventType.Down && pointer < 0)
        {
            if (p.Y < track.Top - 10 || p.Y > track.Bottom + 10) return;
            pointer = e.PointerId;
            CapturePointer(pointer, PointerGestures.Drag);
        }
        if (pointer != e.PointerId) return;
        if (e.Type is PointerEventType.Down or PointerEventType.Move or PointerEventType.Up)
        {
            var x = NFloat.Clamp((p.X - track.Left) / track.Width, 0, 1);
            var y = NFloat.Clamp((track.Bottom - p.Y) / track.Height, 0, 1);
            SetOffset(new((float)NFloat.Round(x * 30) / 2 - 10, (float)NFloat.Round(y * 20) / 2 - 5));
        }
        if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            pointer = -1;
            if (e.Type != PointerEventType.LostCapture) ReleasePointer(e.PointerId);
        }
    }

    protected override void RenderCore(IContext ctx)
    {
        var track = Track;
        ctx.SetFill(PaleBlue); ctx.FillRect(Frame);
        ctx.SetFont(new Font(13, "Inter")); ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Left; ctx.SetFill(Blue);
        ctx.FillText("Eye position", new(track.Left, Frame.Top + 12));
        ctx.SetFill(Colors.White); ctx.FillRect(track);
        NFloat X(NFloat mm) => track.Left + (mm + 10) * track.Width / 15;
        NFloat Y(NFloat mm) => track.Bottom - (mm + 5) * track.Height / 10;
        ctx.BeginPath();
        for (int x = -10; x <= 5; x++)
        {
            ctx.MoveTo(new(X(x), track.Top)); ctx.LineTo(new(X(x), track.Bottom));
        }
        for (int y = -5; y <= 5; y++)
        {
            ctx.MoveTo(new(track.Left, Y(y))); ctx.LineTo(new(track.Right, Y(y)));
        }
        ctx.SetStroke(new Color(0xD6DCF0FF)); ctx.LineWidth = .7f; ctx.Stroke();
        ctx.BeginPath();
        ctx.MoveTo(new(X(0), track.Top)); ctx.LineTo(new(X(0), track.Bottom));
        ctx.MoveTo(new(track.Left, Y(0))); ctx.LineTo(new(track.Right, Y(0)));
        ctx.SetStroke(Muted); ctx.LineWidth = 1; ctx.Stroke();
        ctx.BeginPath();
        ctx.Arc(new(X(offset.ForwardMm), Y(offset.UpMm)), 7, 0, MathF.Tau);
        ctx.SetFill(Blue); ctx.Fill();
        ctx.SetStroke(Colors.White); ctx.LineWidth = 1.5f; ctx.Stroke();
        ctx.SetFont(new Font(12, "Inter"));
        void Readout(string label, float mm, NFloat y)
        {
            ctx.TextAlign = TextAlign.Left; ctx.SetFill(Blue);
            ctx.FillText(label, new(track.Left, y));
            ctx.TextAlign = TextAlign.Right; ctx.SetFill(Ink);
            ctx.FillText($"{Math.Abs(mm):F1} mm", new(track.Right, y));
        }
        Readout(offset.ForwardMm < 0 ? "Back" : "Forward", offset.ForwardMm, Frame.Bottom - 25);
        Readout(offset.UpMm < 0 ? "Down" : "Up", offset.UpMm, Frame.Bottom - 10);
    }
}
