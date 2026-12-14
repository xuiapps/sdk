using Xui.Apps.DemoApp.Desktop;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.Asteroids;

public sealed partial class AsteroidRun : Example, IDesktopFullPage
{
    private Flight game;
    private double remainder;
    private int pointer = -1;
    public override bool Focusable => true;
    public AsteroidRun() : this(new Flight()) { }
    public AsteroidRun(Flight flight) { game = flight; Title = "Asteroid Run"; }

    private float Zoom => Math.Min((float)Frame.Width / 300, (float)Frame.Height / 360);
    private float Left => (float)Frame.X + ((float)Frame.Width - 300 * Zoom) / 2;
    private float Top => (float)Frame.Y + ((float)Frame.Height - 360 * Zoom) / 2;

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
        float x = ((float)e.State.Position.X - Left) / Zoom;
        float y = ((float)e.State.Position.Y - Top) / Zoom;
        if (e.Type == PointerEventType.Down && pointer < 0 && x is >= 0 and <= 300 && y is >= 0 and <= 360)
        {
            Focus();
            if (game.Phase == FlightPhase.Flying)
            {
                pointer = e.PointerId;
                CapturePointer(pointer, PointerGestures.Drag);
                Aim(x, y);
            }
            else if (x is >= 20 and <= 280)
            {
                if (y is >= 309 and < 347) Depart();
                else if (game.Phase == FlightPhase.Hangar && y is >= 152 and < 302)
                    game.Fit((Mount)((int)(y - 152) / 30));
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
        game.TargetX = Math.Clamp(x, 0, 300);
        game.TargetY = Math.Clamp(y, 40, 340);
    }

    private void Depart()
    {
        if (game.Phase == FlightPhase.Lost) game = new();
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
