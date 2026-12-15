using System.Numerics;
using Xui.Apps.DemoApp.Desktop;
using Xui.Apps.DemoApp.Pages.Gestures.Widgets;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Physics.Box2D;

namespace Xui.Apps.DemoApp.Pages.Archery;

public sealed class ArcherRange : Example, IDesktopFullPage
{
    private RangeGame game;
    private Vector2 aim = new(11, 4);
    private int pointer = -1;
    private double remainder;
    private static readonly string[] Scores = ["0 / 3", "1 / 3", "2 / 3", "3 / 3"];
    private static readonly string[] Quiver = ["6 arrows", "5 arrows", "4 arrows", "3 arrows", "2 arrows", "1 arrow", "Empty quiver"];
    public ArcherRange() : this(new RangeGame()) { }
    public ArcherRange(RangeGame game) { this.game = game; Title = "Archer Range"; }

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
        int held = pointer;
        pointer = -1;
        if (held >= 0) ReleasePointer(held);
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
        InvalidateRender();
        if (game.InMotion) RequestAnimationFrame();
    }

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble || Scale <= 0) return;
        float x = ((float)e.State.Position.X - Left) / Scale;
        float y = ((float)e.State.Position.Y - Top) / Scale;
        if (e.Type == PointerEventType.Down && pointer < 0 && x is >= 0 and <= 480 && y is >= 0 and <= 300)
        {
            if (game.Finished)
            {
                game = new();
                remainder = 0;
                InvalidateRender();
                return;
            }
            if (game.Shots == 6) return;
            pointer = e.PointerId;
            CapturePointer(pointer, PointerGestures.Drag);
        }
        if (pointer != e.PointerId) return;
        if (e.Type is PointerEventType.Down or PointerEventType.Move or PointerEventType.Up)
            aim = Vector2.Clamp(new Vector2(x / 20, (242 - y) / 20) - RangeGame.Bow, new(1, -3), new(21, 12));
        if (e.Type is PointerEventType.Cancel or PointerEventType.LostCapture or PointerEventType.Up)
        {
            pointer = -1;
            if (e.Type != PointerEventType.LostCapture) ReleasePointer(e.PointerId);
            if (e.Type == PointerEventType.Up) { game.Shoot(aim); RequestAnimationFrame(); }
        }
        InvalidateRender();
    }

    protected override void RenderCore(IContext c)
    {
        c.SetFill(new Color(0x162E32FF));
        c.FillRect(Frame);
        if (Scale <= 0) return;
        c.Save();
        try
        {
            c.Translate((Left, Top)); c.Scale((Scale, Scale));
            c.BeginPath(); c.Rect((0, 0, 480, 300)); c.Clip();
            Rect(c, 0, 0, 480, 300, 0xF5E9CEFF);
            Disk(c, 371, 82, 22, 0xF4B46EFF);
            Hills(c, 167, 35, 0xC2D3BAFF);
            Hills(c, 192, 22, 0x89B4A3FF);
            Rect(c, 0, 242, 480, 58, 0x284943FF);

            foreach (var stand in game.Stands)
                Rect(c, X(stand.Position.X - stand.HalfSize.X), Y(2 * stand.HalfSize.Y),
                    X(2 * stand.HalfSize.X), X(2 * stand.HalfSize.Y), 0x855840FF);
            for (int i = 0; i < game.Targets.Length; i++)
            {
                Transform(c, game.Targets[i]);
                Rect(c, -12, -12, 24, 24, 0x76513AFF);
                Disk(c, 0, 0, 11, game.Hits[i] ? 0x62917DFF : 0xC6543AFF);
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
            if (pointer >= 0)
                for (int i = 1; i <= 24; i++)
                {
                    float t = i * .065f;
                    Vector2 p = RangeGame.Bow + aim * t + game.World.Gravity * (.5f * t * t);
                    if (p.Y <= 0) break;
                    Disk(c, X(p.X), Y(p.Y), 1.5f, 0x586F5DFF);
                }
            foreach (var arrow in game.Arrows)
            {
                if (arrow == null) break;
                Transform(c, arrow);
                Rect(c, -10, -1, 19, 2, 0x563D32FF);
                Rect(c, -10, -2, 4, 4, 0xE28C41FF);
                c.BeginPath(); c.MoveTo((10,0)); c.LineTo((5,-3)); c.LineTo((5,3)); c.ClosePath();
                c.SetFill(new Color(0x284943FF)); c.Fill(); c.Restore();
            }

            Text(c, "ORCHARD RANGE", 16, 22, 14, 0x24433EFF);
            Text(c, Quiver[game.Shots], 16, 41, 12, 0x515C4AFF);
            Text(c, Scores[game.Score], 427, 26, 17, 0x24433EFF);
            string hint = game.Finished ? (game.Score == 3 ? "Range cleared! Tap to play again." : "Round over. Tap to try again.")
                : game.Shots == 6 ? "Last arrow in flight…" : "Hold to aim  ·  Release to shoot";
            Text(c, hint, 16, 274, 15, 0xF5E9CEFF);
        }
        finally { c.Restore(); }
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
