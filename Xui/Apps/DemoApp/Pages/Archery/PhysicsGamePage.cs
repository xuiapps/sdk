using System.Numerics;
using Xui.Apps.DemoApp.Desktop;
using Xui.Apps.DemoApp.Examples;
using Xui.Apps.DemoApp.Pages.Gestures.Widgets;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

public abstract partial class PhysicsGamePage : Example, IDesktopFullPage, IMobileExamplePresentation
{
    private readonly PhysicsOverlay overlay = new();
    private RangeGame game;
    private const float TouchAimLift = 84;
    private Vector2 touchTarget;
    private Vector2 aim = new(11, 4);
    private int pointer = -1;
    private int firstTouch = -1, secondTouch = -1;
    private Vector2 firstPosition, secondPosition, pressPosition;
    private bool navigating, touchAiming;
    private float zoom = 1;
    private Vector2 pan;
    private bool mobilePresentation;
    bool IMobileExamplePresentation.DrawsUnderHeader => mobilePresentation;
    void IMobileExamplePresentation.UseMobilePresentation() => mobilePresentation = true;
    private double remainder;
    private byte completedStages;
    private int Stage => game.Yard?.Shift ?? (int)game.Level;

    private void RecordClear()
    {
        if (Stage < 8 && (game.Yard?.Delivered ?? game.Cleared))
            completedStages |= (byte)(1 << Stage);
    }

    private void DrawPennants(IContext c, float x, float y, float spacing)
    {
        for (int i = 0; i < 8; i++)
        {
            float left = x + spacing*i;
            uint color = (completedStages & (1 << i)) != 0 ? 0x397963FFu :
                i == Stage ? 0xAD5B37FFu : 0xCDBFA2FFu;
            c.BeginPath(); c.MoveTo((left,y)); c.LineTo((left+8,y)); c.LineTo((left+8,y+12));
            c.LineTo((left+4,y+9)); c.LineTo((left,y+12)); c.ClosePath();
            c.SetFill(new Color(color)); c.Fill();
        }
    }

    private static readonly string[] Signals = ["1", "2", "3"];
    private static readonly string[] Scores = ["0 / 3", "1 / 3", "2 / 3", "3 / 3"];
    private static readonly string[] Quiver = ["6 arrows", "5 arrows", "4 arrows", "3 arrows", "2 arrows", "1 arrow", "Empty quiver"];
    protected PhysicsGamePage(RangeGame game, string title)
    {
        this.game = game;
        if (game.Level == RangeLevel.Bank) aim = new(8, 8);
        if (game.Level == RangeLevel.Needle) aim = new(16, 3.55f);
        Title = title;
    }

    private static readonly string[] Stones = ["6 stones", "5 stones", "4 stones", "3 stones", "2 stones", "1 stone", "Empty pouch"];
    private RangeLevel OtherLevel => game.Yard is { } yard
        ? DeliveryJob.Shifts[(yard.Shift + 1) % DeliveryJob.Shifts.Length].Level : game.Level switch
    {
        RangeLevel.Orchard => RangeLevel.Workshop,
        RangeLevel.Workshop => RangeLevel.Siege,
        RangeLevel.Siege => RangeLevel.Quarry,
        RangeLevel.Quarry => RangeLevel.Switchyard,
        RangeLevel.Switchyard => RangeLevel.Bank,
        RangeLevel.Bank => RangeLevel.Needle,
        RangeLevel.Needle => RangeLevel.Cart,
        RangeLevel.Cart => RangeLevel.Orchard,
        RangeLevel.FreightDock => RangeLevel.LoadingRamp,
        RangeLevel.SignalWorks => RangeLevel.ParcelRelay,
        RangeLevel.ParcelRelay => RangeLevel.FreightDock,
        _ => RangeLevel.Orchard
    };
    private float Scale => Math.Min((float)Frame.Width / 480, (float)Frame.Height / 300);
    private float Left => (float)Frame.X + ((float)Frame.Width - Scale * 480) / 2;
    private float Top => (float)Frame.Y + ((float)Frame.Height - Scale * 300) / 2;
    private static float X(float metres) => metres * 20;
    private static float Y(float metres) => 242 - metres * 20;

    protected override void OnActivate()
    {
        base.OnActivate();
        if (game.InMotion) RequestAnimationFrame();
    }

    protected override void OnDeactivate()
    {
        ReleaseCabControls();
        int held = pointer;
        pointer = -1;
        int first = firstTouch, second = secondTouch;
        firstTouch = secondTouch = -1;
        navigating = touchAiming = false;
        if (first >= 0) ReleasePointer(first);
        if (second >= 0) ReleasePointer(second);
        if (held >= 0 && held != first && held != second) ReleasePointer(held);
        remainder = 0;
        base.OnDeactivate();
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        if (!game.InMotion) return;
        remainder += Math.Clamp((current - previous).TotalSeconds, 0, .1);
        while (remainder >= RangeGame.Tick)
        {
            game.Step();
            remainder -= RangeGame.Tick;
        }
        RecordClear();
        InvalidateRender();
        if (game.InMotion) RequestAnimationFrame();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || Scale <= 0) return;
        float x = ((float)e.State.Position.X - Left) / Scale;
        float y = ((float)e.State.Position.Y - Top) / Scale;
        if (game.Yard is { } yard && HandleCabPointer(ref e, yard, x, y)) return;
        var position = new Vector2(x, y);
        if (e.State.PointerType == PointerType.Touch)
        {
            HandleTouch(ref e, position);
            return;
        }
        if (e.Type == PointerEventType.Down && pointer < 0 && firstTouch < 0 && x is >= 0 and <= 480 && y is >= 0 and <= 300)
        {
            if (HandleControl(x,y)) return;
            if (game.Shots == 6 || game.Cart is { Started: true }) return;
            pointer = e.PointerId;
            CapturePointer(pointer, PointerGestures.Drag);
        }
        if (pointer != e.PointerId) return;
        if (e.Type is PointerEventType.Down or PointerEventType.Move or PointerEventType.Up)
            AimAt(position);
        if (e.Type is PointerEventType.Cancel or PointerEventType.LostCapture or PointerEventType.Up)
        {
            pointer = -1;
            if (e.Type != PointerEventType.LostCapture) ReleasePointer(e.PointerId);
            if (e.Type == PointerEventType.Up) { game.Shoot(aim); RequestAnimationFrame(); }
        }
        InvalidateRender();
    }

    private bool HandleControl(float x, float y)
    {
        if (game.CanRewind && x is >= 180 and <= 290 && y is >= 10 and <= 34)
        {
            game.RewindShot();
            remainder = 0;
            InvalidateRender();
            RequestAnimationFrame();
            return true;
        }
        bool changeRange = game.Yard != null ? x is >= 387 and <= 480 && y is >= 0 and <= 32 : x >= 332 && y >= 248;
        if (changeRange || game.Finished)
        {
            RecordClear();
            ReleaseCabControls();
            bool advance = changeRange || game.Cleared;
            zoom = 1;
            pan = default;
            game = new(advance ? OtherLevel : game.Level);
            aim = new(11, 4);
            if (game.Level == RangeLevel.Bank) aim = new(8, 8);
            if (game.Level == RangeLevel.Needle) aim = new(16, 3.55f);
            if (game.InMotion) RequestAnimationFrame();
            remainder = 0;
            InvalidateRender();
            return true;
        }
        if (game.Yard != null)
        {
            if (x is >= 328 and < 387 && y is >= 0 and <= 32)
            {
                ReleaseCabControls();
                game = new(game.Level);
                remainder = 0;
                RequestAnimationFrame();
                InvalidateRender();
            }
            return true;
        }
        if (game.Dock != null)
        {
            if (y is >= 250 and <= 296 && x is >= 12 and <= 180)
            {
                game.DispatchFreight();
                RequestAnimationFrame();
                InvalidateRender();
            }
            return true;
        }
        if (game.Relay is { } relay)
        {
            if (y is >= 256 and <= 292 && (x is >= 12 and <= 157 || (!relay.Attempted && x is >= 162 and <= 307)))
            {
                if (relay.Attempted) game.PrepareParcelDock();
                else game.DispatchParcel(x >= 162);
                InvalidateRender();
            }
            return true;
        }
        if (game.Level == RangeLevel.SignalWorks)
        {
            if (y is >= 256 and <= 292 && x is >= 12 and <= 307 && (x <= 157 || x >= 162))
            {
                game.TurnSignal(clockwise: x >= 162);
                InvalidateRender();
            }
            return true;
        }
        return false;
    }

    private bool IsControl(Vector2 p) =>
        game.Yard != null || game.Finished || (p.Y >= 248 && p.X is >= 332 and <= 480) ||
        (game.CanRewind && p.X is >= 180 and <= 290 && p.Y is >= 10 and <= 34) ||
        game.Dock != null || game.Relay != null || game.Level == RangeLevel.SignalWorks;

    private Vector2 ToPhysicsPoint(Vector2 position)
    {
        var world = (position - pan) / zoom;
        return new Vector2(world.X / 20, (242 - world.Y) / 20);
    }

    private void AimAt(Vector2 position) =>
        aim = Vector2.Clamp(ToPhysicsPoint(position) - RangeGame.Bow, new(1, -3), new(21, 12));

    private void HandleTouch(ref PointerEventRef e, Vector2 position)
    {
        int id = e.PointerId;
        if (e.Type == PointerEventType.Down)
        {
            if (firstTouch < 0)
            {
                if (pointer >= 0) return;
                firstTouch = id;
                pressPosition = firstPosition = position;
                touchAiming = !IsControl(position) && game.Shots < 6 && game.Cart is not { Started: true };
                if (touchAiming) pointer = id;
            }
            else if (secondTouch < 0 && id != firstTouch)
            {
                secondTouch = id;
                secondPosition = position;
                navigating = true;
                touchAiming = false;
                pointer = -1;
            }
            else return;
            CapturePointer(id, PointerGestures.Drag);
        }
        if (id != firstTouch && id != secondTouch) return;

        if (e.Type == PointerEventType.Move && navigating)
        {
            if (secondTouch >= 0)
            {
                Vector2 midpoint = (firstPosition + secondPosition) / 2;
                float distance = Vector2.Distance(firstPosition, secondPosition);
                if (id == firstTouch) firstPosition = position;
                else secondPosition = position;
                float nextZoom = distance > .01f
                    ? Math.Clamp(zoom * Vector2.Distance(firstPosition,secondPosition) / distance, 1, 4) : zoom;
                pan = (firstPosition + secondPosition) / 2 - (midpoint - pan) * (nextZoom / zoom);
                zoom = nextZoom;
            }
            else
            {
                pan += position - firstPosition;
                firstPosition = position;
            }
            pan = Vector2.Clamp(pan, new Vector2(480,242) * (1 - zoom), Vector2.Zero);
        }
        else if (id == firstTouch)
        {
            firstPosition = position;
            if (touchAiming)
            {
                touchTarget = ToPhysicsPoint(position - new Vector2(0, TouchAimLift / Scale));
                // Choose the velocity that crosses the reticle after one second of free flight.
                const float flightTime = 1;
                aim = (touchTarget - RangeGame.Bow) / flightTime - .5f * game.World.Gravity * flightTime;
            }
        }

        if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            bool shoot = touchAiming && e.Type == PointerEventType.Up;
            bool tap = !navigating && !touchAiming && e.Type == PointerEventType.Up &&
                Vector2.Distance(pressPosition,position) * Scale <= 12;
            if (firstTouch == id)
            {
                firstTouch = secondTouch;
                firstPosition = secondPosition;
            }
            secondTouch = -1;
            pointer = -1;
            touchAiming = false;
            navigating = firstTouch >= 0;
            if (e.Type != PointerEventType.LostCapture) ReleasePointer(id);
            if (shoot) { game.Shoot(aim); RequestAnimationFrame(); }
            if (tap && IsControl(pressPosition)) HandleControl(position.X,position.Y);
        }
        InvalidateRender();
    }

    private void BeginWorld(IContext c, float top = 0)
    {
        c.Save();
        c.BeginPath();
        c.Rect((-(Left - (float)Frame.X)/Scale, top, (float)Frame.Width/Scale, 242 - top));
        c.Clip();
        c.Translate((pan.X,pan.Y));
        c.Scale((zoom,zoom));
    }

    protected override void RenderCore(IContext c)
    {
        var background = mobilePresentation && this.TryFindParent<RootView>(out var root)
            ? root.Window.DisplayArea : Frame;
        c.SetFill(new Color(0xF5E9CEFF));
        c.FillRect(background);
        if (Scale <= 0) return;
        c.Save();
        try
        {
            c.BeginPath(); c.Rect(background); c.Clip();
            c.Translate((Left, Top)); c.Scale((Scale, Scale));
            float width = (float)background.Width / Scale;
            float backgroundLeft = ((float)background.X - Left) / Scale;
            c.Save();
            c.Translate((backgroundLeft,0));
            c.Scale((width/480,1));
            if (game.Dock != null) Hills(c,178,22,0xBBD1B9FF);
            else if (game.Relay == null && game.Level != RangeLevel.SignalWorks)
            {
                Hills(c,167,35,0xC2D3BAFF);
                Hills(c,192,22,0x89B4A3FF);
            }
            c.Restore();
            Rect(c,backgroundLeft,242,width,(float)background.Height/Scale,0x284943FF);
            if (game.Yard is { } yard) { DrawYard(c, yard); return; }
            if (game.Dock is { } dock)
            {
                DrawFreight(c,dock);
                return;
            }
            if (game.Relay is { } relay)
            {
                DrawRelay(c, relay);
                return;
            }
            if (game.Level == RangeLevel.SignalWorks)
            {
                DrawSignalWorks(c);
                return;
            }
            BeginWorld(c);
            Disk(c, 371, 82, 22, 0xF4B46EFF);

            DrawRangeLandmarks(c);
            if (game.Level == RangeLevel.Switchyard)
                for (int i = 0; i < game.GateMotors.Count; i++)
                {
                    float x = X(game.Stands[i].Position.X) + 5;
                    Stroke(c, x, Y(10.2f), x, Y(0), 2, 0x73968AFF);
                    Stroke(c, x - 8, Y(10.2f), x + 3, Y(10.2f), 3, 0x284943FF);
                }
            foreach (var stand in game.Stands)
            {
                if (stand.IsChainSegment)
                {
                    var a = stand.Position + stand.Vertices[0];
                    var b = stand.Position + stand.Vertices[1];
                    Stroke(c, X(a.X), Y(a.Y), X(b.X), Y(b.Y), 3, 0x677C71FF);
                    Disk(c, X(b.X), Y(b.Y), 2, 0xB67A51FF);
                    continue;
                }
                if (stand.Radius > 0)
                {
                    c.BeginPath();
                    c.RoundRect((X(stand.Position.X - stand.HalfSize.X), Y(stand.Position.Y + stand.HalfSize.Y),
                        X(2 * stand.HalfSize.X), X(2 * stand.HalfSize.Y)), X(stand.Radius));
                    c.SetFill(new Color(0x677C71FF)); c.Fill();
                    continue;
                }
                if (game.Level == RangeLevel.Quarry)
                {
                    float left = X(stand.Position.X - stand.HalfSize.X + .3f);
                    float right = X(stand.Position.X + stand.HalfSize.X - .3f);
                    float deck = Y(stand.Position.Y);
                    Stroke(c, left, deck, left, 242, 4, 0x73968AFF);
                    Stroke(c, right, deck, right, 242, 4, 0x73968AFF);
                    Stroke(c, left, deck, right, 242, 2, 0x73968AFF);
                    Stroke(c, right, deck, left, 242, 2, 0x73968AFF);
                }
                Rect(c, X(stand.Position.X - stand.HalfSize.X), Y(stand.Position.Y + stand.HalfSize.Y),
                    X(2 * stand.HalfSize.X), X(2 * stand.HalfSize.Y), 0x855840FF);
            }
            if (game.Cart is { } cart)
            {
                DrawCart(c, cart);
            }
            DrawWorkshop(c);
            for (int i = 0; i < game.Targets.Length; i++)
            {
                Transform(c, game.Targets[i]);
                if (game.Level == RangeLevel.Switchyard)
                {
                    uint signal = game.Hits[i] ? 0x397963FF : 0xB55238FF;
                    Disk(c, 0, 0, 14, signal);
                    Disk(c, 0, 0, 10, 0xF5E9CEFF);
                    Text(c, Signals[i], -4, 4, 12, signal);
                    c.Restore();
                    continue;
                }
                Rect(c, -12, -12, 24, 24, 0x76513AFF);
                if (game.Level is RangeLevel.Orchard or RangeLevel.Workshop)
                {
                    uint face = game.Hits[i] ? 0x829A78FFu : 0xCD5138FFu;
                    Rect(c,-10,-10,20,20,0xF5D99EFF);
                    if (game.Level == RangeLevel.Orchard)
                    {
                        Disk(c,-3,1,6,face); Disk(c,3,1,6,face);
                        Stroke(c,0,-3,2,-8,2,0x53674DFF);
                        Stroke(c,2,-5,6,-7,2,0x64865DFF);
                    }
                    else
                    {
                        Rect(c,-6,-6,12,13,face);
                        Rect(c,-3,-4,6,9,game.Hits[i] ? 0xD6D7ABFFu : 0xFFC557FFu);
                        Stroke(c,-8,-7,8,-7,2,0x4C5947FF);
                        Stroke(c,-8,8,8,8,2,0x4C5947FF);
                    }
                    c.Restore();
                    continue;
                }
                if (game.UsesStones)
                {
                    Rect(c, -11, -11, 22, 22, game.Hits[i] ? 0x62917DFF : 0xBD8655FF);
                    Stroke(c, -9, 9, 9, -9, 2, 0x845C41FF);
                }
                Disk(c, 0, 0, game.UsesStones ? 8 : 11, game.Hits[i] ? 0x62917DFF : 0xC6543AFF);
                Disk(c, 0, 0, 7, 0xF9EBCCFF); Disk(c, 0, 0, 3, 0xD9933BFF);
                c.Restore();
            }

            // Archer silhouettes stay legible on a phone-sized range.
            Stroke(c, 21, 213, 14, 240, 5, 0x38483CFF);
            Stroke(c, 21, 213, 29, 240, 5, 0x38483CFF);
            c.BeginPath(); c.MoveTo((17,190)); c.LineTo((24,190)); c.LineTo((30,219));
            c.LineTo((11,219)); c.ClosePath(); c.SetFill(new Color(0x35675AFF)); c.Fill();
            Disk(c, 21, 184, 6, 0xB67A51FF);
            c.BeginPath(); c.MoveTo((12,184)); c.LineTo((20,174)); c.LineTo((29,183));
            c.ClosePath(); c.SetFill(new Color(0x35675AFF)); c.Fill();
            Stroke(c, 22, 195, 40, 194, 3, 0xB67A51FF);
            c.Save();
            c.Translate((X(RangeGame.Bow.X), Y(RangeGame.Bow.Y)));
            c.Rotate(-MathF.Atan2(aim.Y, aim.X));
            c.BeginPath(); c.MoveTo((-4,-18)); c.CurveTo((11,-9),(11,9),(-4,18));
            c.SetStroke(new Color(0x78462CFF)); c.LineWidth = 3; c.Stroke();
            c.BeginPath(); c.MoveTo((-4,-18)); c.LineTo((pointer >= 0 ? -12 : -4,0)); c.LineTo((-4,18));
            c.SetStroke(new Color(0x263F3AFF)); c.LineWidth = 1; c.Stroke();
            c.Restore();
            if (game.Level == RangeLevel.Needle && (pointer >= 0 || game.Shots == 0))
            {
                var delta = 22 * Vector2.Normalize(aim);
                var ray = game.NeedleGuide(delta, 0);
                var stone = game.NeedleGuide(delta, .32f);
                var end = RangeGame.Bow + delta * (ray.Hit ? ray.Fraction : 1);
                Stroke(c, X(RangeGame.Bow.X), Y(RangeGame.Bow.Y), X(end.X), Y(end.Y), 1.5f, 0x367568FF);
                if (stone.Hit)
                {
                    var center = RangeGame.Bow + stone.Fraction * delta;
                    Disk(c, X(center.X), Y(center.Y), X(.32f), 0xBD503AFF);
                    Disk(c, X(stone.Point.X), Y(stone.Point.Y), 2, 0xFFF4D9FF);
                }
            }
            else if (game.Level == RangeLevel.Bank && (pointer >= 0 || game.Shots == 0))
            {
                bool bank = game.BankGuide(aim, out var first, out var end);
                Stroke(c, X(RangeGame.Bow.X), Y(RangeGame.Bow.Y), X(first.X), Y(first.Y), 1.5f, 0x99693AFF);
                if (bank) Stroke(c, X(first.X), Y(first.Y), X(end.X), Y(end.Y), 1.5f, 0x367568FF);
                Disk(c, X(first.X), Y(first.Y), 3, 0xBF582EFF);
            }
            else if (pointer >= 0)
                for (int i = 1; i <= 24; i++)
                {
                    float t = i * .065f;
                    Vector2 p = RangeGame.Bow + aim * t + game.World.Gravity * (.5f * t * t);
                    if (p.Y <= 0) break;
                    Disk(c, X(p.X), Y(p.Y), 1.5f, 0x586F5DFF);
                }
            if (game.GateSensor is { } scanner)
            {
                float x = X(scanner.Position.X);
                uint ink = game.PassedScanner ? 0x218761FF : 0x85988AFF;
                for (int j = 0; j < 12; j++) Stroke(c, x, Y(.5f * j), x, Y(.5f * j + .25f), 1.5f, ink);
                Text(c, game.PassedScanner ? "PASS" : "SCAN", x - 14, Y(6.15f), 11, ink);
            }
            if (game.ClippedGate && game.GateTrace is { } trace)
            {
                // Ghost the rest of the attempted step and mark the physical stop.
                for (int i = 1; i <= 8; i++)
                {
                    var p = Vector2.Lerp(trace.Stop, trace.FreeEnd, i / 8f);
                    Disk(c, X(p.X), Y(p.Y), 1.4f, 0x79594EFF);
                }
                Disk(c, X(trace.Stop.X), Y(trace.Stop.Y), X(.32f), 0xBD503AFF);
            }
            foreach (var arrow in game.Arrows)
            {
                if (arrow == null) continue;
                Transform(c, arrow);
                if (game.UsesStones)
                {
                    Disk(c, 0, 0, X(arrow.Radius), 0x455754FF);
                    Disk(c, -X(arrow.Radius) / 3, -X(arrow.Radius) / 3, X(arrow.Radius) / 4, 0xC2D3BAFF);
                    c.Restore();
                    continue;
                }
                Rect(c, -10, -1, 19, 2, 0x563D32FF);
                Rect(c, -10, -2, 4, 4, 0xE28C41FF);
                c.BeginPath(); c.MoveTo((10,0)); c.LineTo((5,-3)); c.LineTo((5,3)); c.ClosePath();
                c.SetFill(new Color(0x284943FF)); c.Fill(); c.Restore();
            }

            if (touchAiming)
            {
                float x = X(touchTarget.X), y = Y(touchTarget.Y), unit = 1 / (Scale * zoom);
                Disk(c,x,y,8*unit,0x284943FF);
                Disk(c,x,y,6*unit,0xFFF5DBFF);
                Stroke(c,x-4*unit,y,x+4*unit,y,unit,0x284943FF);
                Stroke(c,x,y-4*unit,x,y+4*unit,unit,0x284943FF);
            }
            if (game.Cart != null && game.ShowPhysics) overlay.Render(c, game.World);
            c.Restore();
            if (game.CanRewind)
            {
                Rect(c,180,10,110,24,0x284943FF);
                Text(c,"Rewind shot",193,26,13,0xFFF5DBFF);
            }
            Text(c, game.Level switch { RangeLevel.Orchard => "ORCHARD RANGE", RangeLevel.Workshop => "THE WORKSHOP", RangeLevel.Siege => "SIEGE TOWER", RangeLevel.Quarry => "SLEEPING QUARRY", RangeLevel.Switchyard => "SWITCHYARD", RangeLevel.Bank => "BANK SHOT", RangeLevel.Cart => "CART RUN", _ => "NEEDLE GATE" }, 16, 22, 14, 0x24433EFF);
            Text(c, (game.UsesStones ? Stones : Quiver)[game.Shots], 16, 41, 12, 0x515C4AFF);
            if (game.Level == RangeLevel.Quarry)
            {
                var slate = game.SleepingSlate;
                Text(c, $"Slate intact   {slate.Left + slate.Right} / 18", 165, 26, 13, 0x31574EFF);
            }
            DrawPennants(c,305,13,13);
            Text(c, Scores[game.Score], 427, 26, 17, 0x24433EFF);
            string hint = game.QuarryDisturbed ? "Slate fell! Tap to try again."
                : game.Finished ? (game.Cleared ? (game.Level == RangeLevel.Cart ? "Trail complete! Tap to ride again." : "Cleared! Tap for next range.") : "Round over. Tap to try again.")
                : game.Cart is { } run ? (run.Started ? "Cart rolling · cross all three flags." : "Hit the green signal to start the cart.")
                : game.Level == RangeLevel.Needle ? (game.ClippedGate ? "Clipped the gate. Try a flatter shot." : "Thread the gap to hit all three targets.")
                : game.Level == RangeLevel.Bank ? "Bounce off the rail to hit each target."
                : game.Level == RangeLevel.Switchyard ? "Fly through signals 1, 2, 3 to clear gates."
                : game.Level == RangeLevel.Quarry ? "Clear the targets. Keep the slate still."
                : game.Shots == 6 ? "Last shot in flight…" : game.Level == RangeLevel.Workshop ? "Hit the three lanterns in the workshop."
                : game.UsesStones ? "Bring down the tower’s three marked blocks." : "Aim for the apples. Release to shoot.";
            Text(c, hint, 16, 274, 14, 0xF5E9CEFF);
            Rect(c, 334, 257, 134, 34, 0x41665EFF);
            Text(c, OtherLevel switch { RangeLevel.Workshop => "Workshop  →", RangeLevel.Siege => "Siege Tower  →", RangeLevel.Quarry => "Quarry  →", RangeLevel.Switchyard => "Switchyard  →", RangeLevel.Bank => "Bank Shot  →", RangeLevel.Needle => "Needle Gate  →", RangeLevel.Cart => "Cart Run  →", RangeLevel.SignalWorks => "Signal Works  →", _ => "Orchard  →" }, 345, 274, 14, 0xF5E9CEFF);
        }
        finally { c.Restore(); }
    }

    private void DrawRangeLandmarks(IContext c)
    {
        if (game.Level is RangeLevel.Siege or RangeLevel.Needle or RangeLevel.Switchyard)
        {
            // Ruined towers silhouette the gate courses behind the playable structures.
            for (int i = 0; i < 3; i++)
            {
                int x = 85 + 138*i, top = 143 + (i % 2)*18;
                Rect(c,x,top,29,242-top,0x9FB6A2FF);
                for (int k = 0; k < 3; k++) Rect(c,x+11*k,top-5,7,6,0x9FB6A2FF);
                Rect(c,x+12,top+14,4,9,0x839D8DFF);
            }
        }
        else
        {
            // Windbreaks mark the open orchard and the route into the hills.
            for (int i = 0; i < 12; i++)
            {
                int x = 65 + i*36, baseY = 201 + i%3*7, height = 21 + i%4*5;
                Stroke(c,x,baseY-14,x,baseY,3,0x899F87FF);
                c.BeginPath(); c.MoveTo((x,baseY-height)); c.LineTo((x+11,baseY-6));
                c.LineTo((x-11,baseY-6)); c.ClosePath(); c.SetFill(new Color(0x94AB90FF)); c.Fill();
            }
        }
    }

    private void DrawFreight(IContext c, FreightDock dock)
    {
        Text(c,"FREIGHT DOCK",16,25,16,0x24433EFF);
        string hint = dock.Stage switch
        {
            0 => "Raise the pallet above the loading bay.",
            1 => "Carry the parcel to the receiving platform.",
            2 => "Lower the parcel onto its delivery mark.",
            _ => "Delivery complete. The parcel stayed upright."
        };
        Text(c,hint,16,48,14,0x515C4AFF);
        Text(c,Scores[dock.Stage],427,26,17,0x24433EFF);
        BeginWorld(c, 52);
        for (int x=80;x<=360;x+=20) Stroke(c,x,236,x,244,2,0xB99158FF);
        Rect(c,323,229,74,8,0xAB6A41FF);
        Text(c,"RECEIVING",325,221,11,0x39584FFF);
        float px=X(dock.Carrier.Position.X), py=Y(dock.Carrier.Position.Y);
        Stroke(c,px,239,px,py,6,0x47786BFF);
        for (int y=(int)py+7;y<238;y+=8) Stroke(c,px-5,y,px+5,y+3,2,0xC68E47FF);
        Transform(c,dock.Carrier);
        Rect(c,-24,-4,48,8,0x35675AFF);
        c.Restore();
        Transform(c,dock.Parcel);
        Rect(c,-12,-12,24,24,0xAA6A40FF);
        Rect(c,-3,-12,6,24,0xE2B672FF);
        c.Restore();
        c.Restore();
        if (dock.Stage < 3)
        {
            Rect(c,12,255,164,34,dock.Running ? 0x426757FFu : 0x397963FFu);
            Text(c,dock.Running ? "In transit" : dock.Stage switch { 0 => "Raise pallet", 1 => "Move across", _ => "Lower pallet" },27,277,14,0xFFF5DBFF);
        }
        Rect(c,334,255,134,34,0x41665EFF);
        Text(c,"Loading ramp  →",345,277,14,0xFFF5DBFF);
    }

    private void DrawRelay(IContext c, ParcelRelay relay)
    {
        Text(c, relay.SwingDock ? "PARCEL RELAY   /   SWING DOCK" : "PARCEL RELAY", 16, 25, 16, 0x24433EFF);
        Text(c, Scores[game.Score], 427, 26, 17, 0x24433EFF);
        string hint = game.Cleared ? "All parcels delivered! Tap for the next range."
            : relay.Delivered ? "Handoff complete. Both stopped at the crossing."
            : relay.Attempted ? "Missed the courier. Try the other dispatch time."
            : relay.SwingDock ? "Time the arm so its tip meets the moving courier."
            : "Send the parcel when the courier will cross its belt.";
        Text(c, hint, 16, 49, 14, 0x515C4AFF);
        BeginWorld(c, 52);
        float lane = X(relay.Start.X), belt = Y(5);
        Rect(c, lane - 16, 60, 32, 174, 0xBDCDC0FF);
        if (relay.SwingDock)
        {
            Disk(c, X(13), belt, 72, 0xD4DCC7FF);
            Disk(c, X(13), belt, 67, 0xF5E9CEFF);
            for (int j = -6; j <= 6; j++)
            {
                float angle = j * ParcelRelay.SwingHalfAngle / 6;
                uint ink = relay.Attempted && angle <= relay.Parcel.Angle ? 0xB06439FF : 0x879F8FFF;
                Disk(c, X(13) + 62 * MathF.Cos(angle), belt - 62 * MathF.Sin(angle), 2, ink);
            }
        }
        else
        {
            Rect(c, 44, belt - 14, 388, 28, 0x657D74FF);
            Rect(c, 44, belt - 10, 388, 20, 0xD4DCC7FF);
            for (int x = 56; x < 432; x += 16) Stroke(c, x, belt - 9, x, belt + 9, 1, 0xA4B5A7FF);
        }
        for (int i = 1; i <= 2; i++)
        {
            // Where the courier will be when the parcel reaches the crossing.
            float arrival = (relay.SwingDock ? .5f : .75f) + (i - 1) * .5f;
            float y = Y((relay.Start + relay.Route * arrival).Y);
            Stroke(c, lane + 20, y, lane + 35, y, 2, 0x57776AFF);
            Text(c, i == 1 ? "Now" : "Later", lane + 39, y + 4, 12, 0x31574EFF);
        }
        // Centre-line trails show both paths up to their actual end poses.
        if (relay.Attempted)
        {
            for (float x = X(4) + 10; !relay.SwingDock && x < X(relay.Parcel.Position.X) - 8; x += 11)
                Stroke(c, x - 4, belt, x, belt, 2, 0xB06439FF);
            float length = MathF.Abs(relay.Courier.Position.Y - relay.Start.Y);
            for (float d = .45f; d < length - .4f; d += .45f)
                Disk(c, lane, Y(relay.Start.Y + MathF.CopySign(d, relay.Route.Y)), 1.8f, 0x35675AFF);
        }
        // A chevron at the entrance of each lane shows its direction before dispatch.
        if (!relay.SwingDock)
        {
            Stroke(c, 46, belt - 4, 51, belt, 2, 0x657D74FF);
            Stroke(c, 51, belt, 46, belt + 4, 2, 0x657D74FF);
        }
        float entrance = relay.Route.Y > 0 ? 230 : 64;
        float tip = entrance - MathF.CopySign(5, relay.Route.Y);
        Stroke(c, lane - 5, entrance, lane, tip, 2, 0x35675AFF);
        Stroke(c, lane, tip, lane + 5, entrance, 2, 0x35675AFF);
        var courier = relay.Courier.Position;
        float cx = X(courier.X), cy = Y(courier.Y);
        for (int side = -1; side <= 1; side += 2)
        {
            Rect(c, cx + 10 * side - 2, cy - 9, 4, 5, 0x284943FF);
            Rect(c, cx + 10 * side - 2, cy + 4, 4, 5, 0x284943FF);
        }
        Rect(c, cx - 12, cy - 8, 24, 16, 0x35675AFF);
        Rect(c, cx - 8, cy - 5, 16, 10, 0xA5C9AEFF);
        if (relay.SwingDock)
        {
            Transform(c, relay.Parcel);
            Rect(c, -62, -2.5f, 124, 5, 0x35675AFF);
            Disk(c, 0, 0, 7, 0x284943FF);
            Rect(c, 49, -4, 13, 8, 0xB06439FF);
            Rect(c, 53, -4, 3, 8, 0xF5CD83FF);
            c.Restore();
        }
        else
        {
            var parcel = relay.Parcel.Position;
            Rect(c, X(parcel.X)-8, Y(parcel.Y)-6.5f, 16, 13, 0xB06439FF);
            Rect(c, X(parcel.X)-2, Y(parcel.Y)-6.5f, 4, 13, 0xF5CD83FF);
        }
        c.Restore();
        if (!game.Cleared)
        {
            Rect(c, 12, 256, 145, 36, 0x41665EFF);
            Text(c, relay.Attempted ? (relay.Delivered ? "Next dock" : "Retry dock") : relay.SwingDock ? "Swing now" : "Dispatch now", 29, 279, 14, 0xF5E9CEFF);
            if (!relay.Attempted)
            {
                Rect(c, 162, 256, 145, 36, 0x41665EFF);
                Text(c, relay.SwingDock ? "Swing later" : "Dispatch later", 179, 279, 14, 0xF5E9CEFF);
            }
        }
        Rect(c, 334, 257, 134, 34, 0x41665EFF);
        Text(c, "Freight Dock  →", 345, 279, 14, 0xF5E9CEFF);
    }

    private void DrawSignalWorks(IContext c)
    {
        Text(c, "SIGNAL WORKS", 16, 25, 16, 0x24433EFF);
        Text(c, Scores[game.Score], 427, 26, 17, 0x24433EFF);
        string hint = game.Cleared ? "Line clear! Tap for the next range."
            : game.Score == 2 ? (game.LastTurnFraction < 1 ? "Left the stop, then hit it again. Try the shorter turn."
                : "The last arm starts against its stop. Choose its travel.")
            : game.LastTurnFraction < 1 ? "The red stop caught the arm. Turn the other way."
            : "Set each signal upright without striking its red stop.";
        Text(c, hint, 16, 48, 14, 0x515C4AFF);
        BeginWorld(c, 52);
        for (int i = 0; i < game.Targets.Length; i++)
        {
            var arm = game.Targets[i];
            float x = X(arm.Position.X), y = Y(arm.Position.Y);
            uint ink = game.Hits[i] ? 0x397963FF : i == game.Score ? 0xB45E37FF : 0x869187FF;
            Disk(c, x, y, 62, 0xD4DCC7FF);
            Disk(c, x, y, 56, 0xF5E9CEFF);
            // The ticks follow the tip's path. Both possible final poses clear the stop.
            for (int j = -6; j <= 6; j++)
            {
                float angle = j * MathF.PI / 12;
                Disk(c, x + 49 * MathF.Cos(angle), y - 49 * MathF.Sin(angle), 1.6f, 0x819F8FFF);
            }
            Transform(c, arm);
            Rect(c, -50, -2, 100, 4, ink);
            Rect(c, 33, -2, 7, 4, 0xFFF4D8FF);
            Disk(c, 0, 0, 6, 0x284943FF);
            c.Restore();
            var stop = game.Stands[i];
            Disk(c, X(stop.Position.X), Y(stop.Position.Y), X(stop.Radius), 0xAD422CFF);
            Text(c, Signals[i], x - 4, y + 80, 16, ink);
        }
        c.Restore();
        if (!game.Cleared)
        {
            Rect(c, 12, 256, 145, 36, 0x41665EFF);
            Text(c, game.Score == 2 ? "Long turn" : "Counterclockwise", 25, 279, 14, 0xF5E9CEFF);
            Rect(c, 162, 256, 145, 36, 0x41665EFF);
            Text(c, game.Score == 2 ? "Quarter turn" : "Clockwise", 196, 279, 14, 0xF5E9CEFF);
        }
        Rect(c, 334, 257, 134, 34, 0x41665EFF);
        Text(c, "Parcel Relay  →", 345, 279, 14, 0xF5E9CEFF);
    }

    private sealed class PhysicsOverlay : IPhysicsDebugDraw
    {
        private IContext canvas = null!;
        public void Render(IContext context, World world)
        {
            canvas = context;
            canvas.Save();
            try
            {
                canvas.BeginPath();
                canvas.Rect((0, 48, 480, 194));
                canvas.Clip();
                world.Draw(this, DebugLayers.Shapes | DebugLayers.Contacts | DebugLayers.Joints);
            }
            finally
            {
                canvas.Restore();
                canvas = null!;
            }
        }

        public void Shape(BodyId id, BodyType type, bool sensor, ReadOnlySpan<Vector2> vertices, float radius)
        {
            uint color = sensor ? 0xA044AEFF : 0x146B85FF;
            var first = vertices[0];
            canvas.BeginPath();
            if (vertices.Length == 1)
                canvas.Arc((X(first.X), Y(first.Y)), X(radius), 0, MathF.Tau);
            else
            {
                canvas.MoveTo((X(first.X), Y(first.Y)));
                foreach (var vertex in vertices[1..]) canvas.LineTo((X(vertex.X), Y(vertex.Y)));
                if (vertices.Length > 2) canvas.ClosePath();
            }
            canvas.SetStroke(new Color(color));
            canvas.LineWidth = 1.4f;
            canvas.Stroke();
        }

        public void Bounds(BodyId id, Aabb bounds) { }
        public void Joint(Vector2 a, Vector2 b)
        {
            Stroke(canvas, X(a.X), Y(a.Y), X(b.X), Y(b.Y), 2, 0xA044AEFF);
            Disk(canvas, X(b.X), Y(b.Y), 2.5f, 0xA044AEFF);
        }

        public void Contact(Vector2 point, Vector2 normal, float normalImpulse)
        {
            var end = point + .42f * normal;
            Stroke(canvas, X(point.X), Y(point.Y), X(end.X), Y(end.Y), 2, 0xFFCA40FF);
        }
    }

    private void DrawCart(IContext c, CartRun cart)
    {
        for (int i = 0; i < CartRun.Flags.Length; i++)
        {
            float x = X(CartRun.Flags[i]);
            Stroke(c, x, Y(0), x, Y(3), 2, 0x57776AFF);
            Rect(c, x, Y(3), 16, 11, i < game.Score ? 0x397963FF : 0xC58042FF);
            Text(c, Signals[i], x + 5, Y(3) + 9, 9, 0xFFF5DBFF);
        }
        Stroke(c, X(16.8f), Y(5.1f), X(19.2f), Y(5.1f), 3, 0x73968AFF);
        var top = cart.Hoist.AnchorA;
        var hook = cart.Hoist.AnchorB;
        Stroke(c, X(top.X), Y(top.Y), X(hook.X), Y(hook.Y), 2, 0x41665EFF);
        Disk(c, X(top.X), Y(top.Y), 5, 0x41665EFF);
        Transform(c, cart.Cargo);
        c.BeginPath();
        c.RoundRect((-9, -9, 18, 18), 2.2f);
        c.SetFill(new Color(0x98633DFF));
        c.Fill();
        Rect(c, -2, -9, 4, 18, 0xE2B672FF);
        c.Restore();
        Transform(c, cart.Latch);
        Rect(c, -1.6f, -3.2f, 3.2f, 6.4f, 0x355B54FF);
        c.Restore();
        var pivot = CartRun.BarrierAnchor;
        Stroke(c, X(pivot.X), Y(0), X(pivot.X), Y(pivot.Y), 3, 0x73968AFF);
        Transform(c, cart.Barrier);
        Rect(c, -25, -2, 50, 4, 0xAA5941FF);
        for (int stripe = -14; stripe < 25; stripe += 13) Rect(c, stripe, -2, 5, 4, 0xFFF4D8FF);
        c.Restore();
        Disk(c, X(pivot.X), Y(pivot.Y), 3, 0x284943FF);
        float sx = X(cart.Signal.Position.X), sy = Y(cart.Signal.Position.Y);
        Stroke(c, sx, sy, sx, Y(0), 2, 0x73968AFF);
        Disk(c, sx, sy, 14, 0x326653FF);
        Disk(c, sx, sy, 9, cart.Started ? 0xB4CDA2FF : 0xF5E9CEFF);
        for (int i = 0; i < cart.Tires.Length; i++)
        {
            var tire = cart.Tires[i];
            var mount = cart.Chassis.Origin + Vector2.Transform(new Vector2(i == 0 ? -1.05f : 1.05f, 0),
                Matrix3x2.CreateRotation(cart.Chassis.Angle));
            var previous = mount;
            for (int j = 1; j <= 6; j++)
            {
                var point = Vector2.Lerp(mount, tire.Position, j / 6f);
                if (j < 6) point.X += j % 2 == 0 ? .12f : -.12f;
                Stroke(c, X(previous.X), Y(previous.Y), X(point.X), Y(point.Y), 2, 0xAC633CFF);
                previous = point;
            }
            Transform(c, tire);
            Disk(c, 0, 0, X(tire.Radius), 0x284943FF);
            Disk(c, 0, 0, 6, 0xE2B672FF);
            Stroke(c, -5, 0, 5, 0, 2, 0x6E5542FF);
            c.Restore();
        }
        c.Save();
        c.Translate((X(cart.Chassis.Origin.X),Y(cart.Chassis.Origin.Y)));
        c.Rotate(-cart.Chassis.Angle);
        if (cart.ReleasedBumper == null) Disk(c,33,0,4,0xC65336FF);
        Rect(c, -33, -6, 66, 12, 0x35675AFF);
        Rect(c, -22, -14, 30, 8, 0xB47846FF);
        c.Restore();
        if (cart.ReleasedBumper is { } bumper) Disk(c,X(bumper.Position.X),Y(bumper.Position.Y),4,0xC65336FF);
    }

    private void DrawWorkshop(IContext c)
    {
        foreach (var crate in game.Crates)
        {
            Transform(c, crate);
            float w = X(crate.HalfSize.X), h = X(crate.HalfSize.Y);
            if (game.Level == RangeLevel.Quarry)
            {
                Rect(c, -w, -h, 2*w, 2*h, 0x3D5959FF);
                Rect(c, 1-w, 1-h, 2*w-2, 2*h-2, crate.IsAwake ? 0xD18B54FF : 0x75908BFF);
                Stroke(c, 2-w, 1, w-2, -2, 1, 0xA4BAB1FF);
            }
            else if (crate.Vertices.IsEmpty)
            {
                Rect(c, -w, -h, 2*w, 2*h, 0x875739FF);
                Rect(c, 1-w, 1-h, 2*w-2, 2*h-2, 0xCAA16FFF);
                Stroke(c, 2-w, h-2, w-2, 2-h, 1.5f, 0xA67A50FF);
            }
            else
            {
                c.BeginPath();
                var vertices = crate.Vertices;
                c.MoveTo((X(vertices[0].X), -X(vertices[0].Y)));
                foreach (var v in vertices[1..]) c.LineTo((X(v.X), -X(v.Y)));
                c.ClosePath(); c.SetFill(new Color(0xB7754BFF)); c.Fill();
                c.SetStroke(new Color(0x875739FF)); c.LineWidth = 1.2f; c.Stroke();
            }
            c.Restore();
        }
        foreach (var link in game.Links)
        {
            Transform(c, link);
            c.BeginPath(); c.RoundRect((-2.2f,-6.8f,4.4f,13.6f), 2.2f);
            c.SetStroke(new Color(0x455754FF)); c.LineWidth = 1.7f; c.Stroke();
            c.Restore();
        }
        if (game.SpringTop is not { } top) return;
        Vector2 start = top.Position, end = game.Targets[2].Position;
        Vector2 delta = end - start;
        if (delta.LengthSquared() < 1e-8f) return;
        Vector2 side = new Vector2(-delta.Y, delta.X) * (.13f / delta.Length());
        c.BeginPath(); c.MoveTo((X(start.X), Y(start.Y)));
        for (int i = 1; i < 12; i++)
        {
            Vector2 v = start + delta * (i / 12f) + (i % 2 == 0 ? side : -side);
            c.LineTo((X(v.X), Y(v.Y)));
        }
        c.LineTo((X(end.X), Y(end.Y))); c.SetStroke(new Color(0x455754FF)); c.LineWidth = 1.6f; c.Stroke();
    }

    private static void Transform(IContext c, Body b)
    {
        c.Save(); c.Translate((X(b.Position.X), Y(b.Position.Y))); c.Rotate(-b.Angle);
    }

    private static void Rect(IContext c, float x, float y, float w, float h, uint color)
    {
        c.SetFill(new Color(color)); c.FillRect((x, y, w, h));
    }

    private static void Disk(IContext c, float x, float y, float radius, uint color)
    {
        c.BeginPath(); c.Arc((x,y), radius, 0, 2 * MathF.PI); c.SetFill(new Color(color)); c.Fill();
    }

    private static void Stroke(IContext c, float x1, float y1, float x2, float y2, float width, uint color)
    {
        c.BeginPath(); c.MoveTo((x1, y1)); c.LineTo((x2, y2));
        c.LineWidth = width; c.SetStroke(new Color(color)); c.Stroke();
    }

    private static void Hills(IContext c, int horizon, int height, uint color)
    {
        c.BeginPath(); c.MoveTo((0,242)); c.LineTo((0,horizon));
        c.CurveTo((80,horizon-height*2),(135,horizon+height),(230,horizon-height));
        c.CurveTo((315,horizon-height*2),(410,horizon+height),(480,horizon-height));
        c.LineTo((480,242)); c.ClosePath(); c.SetFill(new Color(color)); c.Fill();
    }

    private static void Text(IContext c, string text, float x, float y, float size, uint color) =>
        InputDrawing.Text(c, text, (x, y), size, new(color), true);
}
