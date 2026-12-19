using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public abstract class ScanSlider(int maximum, int initial, Action<int> changed) : View
{
    private int pointer = -1;
    protected abstract string Caption { get; }
    protected abstract string Readout { get; }

    private Point startPosition;
    private bool dragging;
    public NFloat Value { get; private set; } = initial;
    private NFloat TrackWidth => NFloat.Max(1, Frame.Width - 24);

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(140, 50);

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble) return;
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
            var radius = NFloat.Round(NFloat.Clamp((e.State.Position.X - Frame.Left - 12) / TrackWidth, 0, 1)
                * maximum);
            if (Value != radius)
            {
                Value = radius;
                changed((int)Value);
            }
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
        var y = Frame.Top + 35;
        var start = Frame.Left + 12;
        var thumb = start + Value / maximum * TrackWidth;
        ctx.SetFont(new Font(Frame.Width < 178 ? 11 : 13, "Inter"));
        ctx.SetFill(Blue);
        ctx.TextBaseline = TextBaseline.Middle;
        ctx.TextAlign = TextAlign.Left;
        ctx.FillText(Caption, new(start, Frame.Top + 12));
        ctx.TextAlign = TextAlign.Right;
        ctx.SetFill(Ink);
        ctx.FillText(Readout, new(Frame.Right - 12, Frame.Top + 12));
        ctx.SetFill(Muted);
        ctx.FillRect(new Rect(start, y - 1, TrackWidth, 2));
        ctx.SetFill(Blue);
        ctx.FillRect(new Rect(start, y - 2, thumb - start, 4));
        ctx.BeginPath(); ctx.Arc(new(thumb, y), 7, 0, MathF.Tau); ctx.Fill();
    }
}


public sealed class SmoothingSlider(Action<int> changed, int initial = CloudSmoothing.DefaultRadiusPixels) : ScanSlider(CloudSmoothing.MaxRadiusPixels, initial, changed)
{
    public bool Estimated { get; set; }
    public bool Updating { get; set; }
    public float RmsShiftMm { get; set; }
    protected override string Caption => Estimated ? $"Smooth all · ≈{Value:F0} px" : $"Smooth all · {Value:F0} px";
    protected override string Readout => Updating ? "Applying…" : $"RMS shift {RmsShiftMm:F2} mm";
}

internal sealed class RefinementSlider(Action<int> changed, int initial) : ScanSlider(100, initial, changed)
{
    protected override string Caption => "Purple and orange relaxation";
    protected override string Readout => $"{Value:F0}%";
}

internal sealed class MeshSmoothingSlider(Action<int> changed, int initial) : ScanSlider(200, initial, changed)
{
    protected override string Caption => "Mesh smooth";
    protected override string Readout => $"{Value:F0}%";
}

internal sealed class ThicknessSlider(Action<int> changed, int initial) : ScanSlider(12, initial, changed)
{
    protected override string Caption => "Thickness";
    protected override string Readout => $"{(Value + 1) / 2:F1} mm";
}

internal sealed class GazeSlider(Action<int> changed, int downDegrees)
    : ScanSlider(40, downDegrees + 10, value => changed(value - 10))
{
    protected override string Caption => "Gaze";
    protected override string Readout => Value == 10 ? "Straight ahead" :
        Value < 10 ? $"{10 - Value:F0}° up" : $"{Value - 10:F0}° down";
}

internal sealed class LensDistanceSlider(Action<float> changed, float distanceMm)
    : ScanSlider(40, (int)(distanceMm * 2), value => changed(value * .5f))
{
    protected override string Caption => "Pupil to lens";
    protected override string Readout => $"{Value / 2:F1} mm";
}

internal sealed class LensDiameterSlider(Action<int> changed, int diameterMm)
    : ScanSlider(LensPlan.MaxDiameterMm, diameterMm, changed)
{
    protected override string Caption => "Lens diameter";
    protected override string Readout => $"{Value / 10:F1} cm";
}
