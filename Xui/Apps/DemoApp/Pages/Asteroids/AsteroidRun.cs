using Xui.Apps.DemoApp.Desktop;
using Xui.Apps.DemoApp.Examples;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.Asteroids;

public sealed partial class AsteroidRun : Example, IDesktopFullPage, IMobileExamplePresentation
{
    private bool mobile;
    private Frame insets;
    void IMobileExamplePresentation.SetControlInsets(Frame value) => insets = value;
    bool IMobileExamplePresentation.OverlayBackButton => true;
    void IMobileExamplePresentation.UseMobilePresentation() => mobile = true;
    private Flight game;
    private double remainder;
    private int pointer = -1;
    public override bool Focusable => true;
    public AsteroidRun() : this(new Flight()) { }
    public AsteroidRun(Flight flight) { game = flight; Title = "Asteroid Run"; }

    private float FlightZoom => Math.Min((float)Frame.Width / 300, (float)Frame.Height / 360);
    private Rect Controls => Frame - insets;
    private bool Wide => Controls.Width > Controls.Height * 1.45f;
    private float Zoom => game.Phase == FlightPhase.Flying ? FlightZoom
        : Math.Min((float)Controls.Width / (Wide ? 560 : 300), (float)Controls.Height / (Wide ? 240 : 360));
    private float WorldWidth => game.Phase == FlightPhase.Flying ? game.Width : (float)Controls.Width / Zoom;
    private float WorldHeight => game.Phase == FlightPhase.Flying ? game.Height : (float)Controls.Height / Zoom;
    private float ListLeft => Wide ? WorldWidth / 2 + 6 : 20;
    private float ListTop => Wide ? 26 : WorldHeight * 152 / 360;
    private float LaunchTop => WorldHeight - 51;
    private float RowHeight => (LaunchTop - 7 - ListTop) / Names.Length;

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        base.ArrangeCore(rect, context);
        if (FlightZoom > 0) game.Resize((float)rect.Width / FlightZoom, (float)rect.Height / FlightZoom);
    }

    protected override void OnDeactivate()
    {
        if (pointer >= 0) ReleasePointer(pointer);
        pointer = -1;
        remainder = 0;
        base.OnDeactivate();
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        if (game.Phase == FlightPhase.Flying) RequestAnimationFrame();
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        if (game.Phase != FlightPhase.Flying) return;
        remainder += Math.Clamp((current - previous).TotalSeconds, 0, .1);
        while (remainder >= 1d / 60)
        {
            game.Step(1f / 60);
            remainder -= 1d / 60;
        }
        InvalidateRender();
        if (game.Phase == FlightPhase.Flying) RequestAnimationFrame();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || Zoom <= 0) return;
        var bounds = game.Phase == FlightPhase.Flying ? Frame : Controls;
        float x = ((float)e.State.Position.X - (float)bounds.X) / Zoom;
        float y = ((float)e.State.Position.Y - (float)bounds.Y) / Zoom;
        if (e.Type == PointerEventType.Down && pointer < 0 && x >= 0 && x <= WorldWidth && y >= 0 && y <= WorldHeight)
        {
            Focus();
            if (game.Phase == FlightPhase.Flying)
            {
                pointer = e.PointerId;
                CapturePointer(pointer, PointerGestures.Drag);
                Aim(x, y);
            }
            else if (x >= ListLeft && x <= WorldWidth - 20)
            {
                if (y >= LaunchTop && y < LaunchTop + 38) Depart();
                else if (game.Phase == FlightPhase.Hangar && y >= ListTop && y < LaunchTop - 7)
                    game.Fit((Mount)((int)((y - ListTop) / RowHeight)));
            }
            InvalidateRender();
        }
        else if (pointer == e.PointerId)
        {
            if (e.Type == PointerEventType.Move && game.Phase == FlightPhase.Flying) Aim(x, y);
            if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                pointer = -1;
                if (e.Type != PointerEventType.LostCapture) ReleasePointer(e.PointerId);
            }
        }
    }

    private void Aim(float x, float y)
    {
        game.TargetX = Math.Clamp(x, 0, game.Width);
        game.TargetY = Math.Clamp(y, 40 + (float)insets.Top / FlightZoom, game.Height - 20);
    }

    private void Depart()
    {
        if (game.Phase == FlightPhase.Lost)
        {
            var next = new Flight();
            next.Resize(game.Width, game.Height);
            game = next;
        }
        else { game.Launch(); remainder = 0; RequestAnimationFrame(); }
    }

    public override void OnKeyDown(ref KeyEventRef e)
    {
        if (game.Phase == FlightPhase.Flying && e.Key is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down)
        {
            float dx = e.Key == VirtualKey.Left ? -15 : e.Key == VirtualKey.Right ? 15 : 0;
            float dy = e.Key == VirtualKey.Up ? -15 : e.Key == VirtualKey.Down ? 15 : 0;
            Aim(game.X + dx, game.Y + dy);
        }
        else if (game.Phase != FlightPhase.Flying && e.Key == VirtualKey.Return) Depart();
        else if (game.Phase == FlightPhase.Hangar && e.Key is >= VirtualKey.D1 and <= VirtualKey.D5)
            { if (!e.IsRepeat) game.Fit((Mount)(e.Key - VirtualKey.D1)); }
        else { base.OnKeyDown(ref e); return; }
        e.Handled = true;
        InvalidateRender();
    }
}
