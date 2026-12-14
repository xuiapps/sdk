using Xui.Core.Canvas;
using Xui.Apps.DemoApp.Pages.Gestures.Widgets;

namespace Xui.Apps.DemoApp.Pages.Asteroids;

public sealed partial class AsteroidRun
{
    private const uint Night = 0x0B1020FF, Panel = 0x19223AFF, Rail = 0x36405AFF,
        Mint = 0x70F2C1FF, Gold = 0xFFCA68FF, Paper = 0xF5F2DDFF, Muted = 0xAFBDD5FF,
        Coral = 0xFF795BFF, Violet = 0xAB8FFFFF;
    private static readonly string[] HullSprite =
        ["....w....","....w....","...sws...","...waw...","..swacws.","..wwcww..",
         ".swwwwws.","sswwawwss","s..asa..s","...f.f..."];
    private static readonly string[] Moth =
        ["v.......v","vv.....vv","vcv...vcv",".vvwvwvv.",".vvvcvvv.","v..vvv..v","...v.v..."];
    private static readonly string[] Ray =
        ["...f.f...","..fffff..",".ffwwfff.","fffcfcfff","f..fff..f","...f.f..."];
    private static readonly string[] Rock =
        ["..sss...","sswwwss.","swswwsss","sssssass",".ssaaaas","..ssaas."];
    private static readonly string[] Station =
        ["...wwwww...","..waaaacw..","..waccccw..","sswwwwwwwss","scsfffffscs","ssswwwwwsss","..w.....w.."];

    private static void Box(IContext c, float x, float y, float w, float h, uint color)
    {
        c.SetFill(new Color(color));
        c.FillRect((x, y, w, h));
    }

    private static void Label(IContext c, string text, float x, float y, float size, uint color, bool bold = false) =>
        InputDrawing.Text(c, text, (x, y), size, new(color), bold);

    private static void Sprite(IContext c, string[] rows, float x, float y, float pixel)
    {
        float left = MathF.Round(x - rows[0].Length * pixel / 2), top = MathF.Round(y - rows.Length * pixel / 2);
        for (int j = 0; j < rows.Length; j++)
        {
            var row = rows[j];
            for (int i = 0; i < row.Length;)
            {
                int start = i;
                char ink = row[i++];
                while (i < row.Length && row[i] == ink) i++;
                if (ink == '.') continue;
                uint color = ink switch { 'w' => Paper, 's' => 0x7388A5FF, 'a' => Rail, 'c' => Mint, 'v' => Violet, _ => Coral };
                Box(c, left + start * pixel, top + j * pixel, (i - start) * pixel, pixel, color);
            }
        }
    }

    private void Ship(IContext c, float x, float y, float p)
    {
        if (game.Utility == Mount.Shield)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Box(c, x + side * 8 * p, y - 3 * p, p, 6 * p, Mint);
                Box(c, x + side * 7 * p, y - 4 * p, p, p, Mint);
                Box(c, x + side * 7 * p, y + 3 * p, p, p, Mint);
            }
        }
        if (game.Primary == Mount.Fork)
            foreach (int side in Sides)
            {
                Box(c, x + side * 5 * p, y, 3 * p, 2 * p, Paper);
                Box(c, x + side * 5 * p, y - 4 * p, p, 5 * p, Coral);
            }
        if (game.Primary == Mount.Lance) Box(c, x - p / 2, y - 9 * p, p, 7 * p, Violet);
        Sprite(c, HullSprite, x, y, p);
        if (game.Utility == Mount.Sentinel)
            foreach (int side in Sides) Box(c, x + side * 6 * p, y + p, 2 * p, 2 * p, Gold);
    }

    private static readonly int[] Sides = [-1, 1];
    private static readonly string[] Names = ["Pulse cannon", "Fork guns", "Ion lance", "Sentinel pods", "Flux shield"];
    private static readonly string[] Notes = ["Single forward bolt", "Twin spread shot", "Heavy piercing core", "Intercept incoming fire", "Longer hit protection"];

    protected override void RenderCore(IContext c)
    {
        c.SetFill(new Color(Night));
        c.FillRect(Frame);
        if (Zoom <= 0) return;
        c.Save();
        try
        {
            c.Translate((Left, Top));
            c.Scale((Zoom, Zoom));
            c.BeginPath(); c.Rect((0, 0, 300, 360)); c.Clip();
            for (int i = 0; i < 80; i++)
            {
                int x = i * 127 % 299;
                float y = (i * 73 + (int)(game.Distance * (.3f + i % 3 * .2f))) % 360;
                Box(c, x, y, i % 9 == 0 ? 2 : 1, 1, i % 9 == 0 ? Paper : Rail);
            }
            if (game.Phase == FlightPhase.Flying) DrawFlight(c);
            else DrawHangar(c);
        }
        finally { c.Restore(); }
    }

    private void DrawHangar(IContext c)
    {
        bool lost = game.Phase == FlightPhase.Lost;
        Label(c, lost ? "FLIGHT RECORDER" : "SHIP OUTFITTER", 20, 19, 9, Mint, true);
        Label(c, lost ? "Signal lost" : "Asteroid Run", 19, 41, 28, Paper, true);
        Box(c, 20, 63, 260, 74, Panel);
        for (int i = 0; i < 8; i++) Box(c, 29 + i * 30, 128, 12, 1, Rail);
        Ship(c, 69, 98, 4);
        Label(c, lost ? $"Score  {game.Score}" : $"Bay  {game.Sector + 1:00}", 120, 84, 15, Paper, true);
        Label(c, lost ? $"Sector  {game.Sector:00}" : $"Salvage  {game.Credits} cr", 120, 104, 11, Gold);
        Label(c, game.Sector > 0 && !lost ? "Repaired • refueled • rearmed" : "Courier / light chassis", 120, 120, 8, Muted);
        if (!lost)
        {
            Label(c, "LOADOUT", 20, 145, 8, Mint, true);
            for (int i = 0; i < Names.Length; i++)
            {
                var mount = (Mount)i;
                float y = 152 + i * 30;
                Box(c, 20, y, 260, 28, Panel);
                Box(c, 20, y, 3, 28, game.Equipped(mount) ? Mint : Rail);
                Label(c, (i + 1).ToString(), 30, y + 14, 11, Muted);
                Label(c, Names[i], 47, y + 9, 11, Paper, true);
                Label(c, Notes[i], 47, y + 21, 8, Muted);
                string status = game.Equipped(mount) ? "MOUNTED" : game.Owns(mount) ? "EQUIP" : $"{Flight.Price(mount)} CR";
                Label(c, status, 220, y + 14, 9, game.Equipped(mount) ? Mint : Gold, true);
            }
        }
        else Label(c, game.Fuel <= 0 ? "Fuel exhausted. Dock at the amber beacon." : "Hull breached in the asteroid lane.", 20, 177, 12, Paper);
        Box(c, 20, 309, 260, 38, Mint);
        Label(c, lost ? "Return to hangar" : "Launch courier   →", 32, 328, 15, Night, true);
        Label(c, "Drag or use arrows to steer  •  Weapons fire automatically", 20, 354, 9, Muted);
    }

    private void DrawFlight(IContext c)
    {
        for (int y = 0; y < 360; y += 6)
        {
            float l = MathF.Round(game.Wall(y, false)), r = MathF.Round(game.Wall(y, true));
            Box(c, 0, y, l, 6, Panel); Box(c, l, y, 2, 6, Rail);
            Box(c, 300 - r, y, r, 6, Panel); Box(c, 298 - r, y, 2, 6, Rail);
        }
        if (game.Beacon)
        {
            Sprite(c, Station, game.DockX, game.DockY, 3);
            Label(c, "DOCK", game.DockX - 12, game.DockY + 19, 9, Gold, true);
        }
        foreach (var b in game.Objects)
            switch (b.Kind)
            {
                case Contact.Moth: Sprite(c, Moth, b.X, b.Y, 2); break;
                case Contact.Ray: Sprite(c, Ray, b.X, b.Y, 2); break;
                case Contact.Rock: Sprite(c, Rock, b.X, b.Y, 2); break;
                case Contact.Spark:
                    for (int j = 0; j < 8; j++)
                        Box(c, b.X + MathF.Cos(j * MathF.PI / 4) * (3 + b.Age * 36), b.Y + MathF.Sin(j * MathF.PI / 4) * (3 + b.Age * 36), 2, 2, Gold);
                    break;
                case Contact.Salvage or Contact.Overdrive:
                    Box(c, b.X - 5, b.Y - 5, 10, 10, b.Kind == Contact.Salvage ? Mint : Violet);
                    Label(c, b.Kind == Contact.Salvage ? "+" : "×", b.X - 3, b.Y, 10, Night, true);
                    break;
                default:
                    bool shot = b.Kind == Contact.Shot;
                    Box(c, b.X - 1, b.Y - 3, b.Kind == Contact.Missile ? 4 : 2, shot ? 6 : 4, shot ? Mint : Coral);
                    break;
            }
        if (!game.Flash) Ship(c, game.X, game.Y, 2);
        Box(c, 0, 0, 300, 26, Panel);
        Label(c, $"HULL {game.Hull}", 9, 13, 10, Paper, true);
        Label(c, $"FUEL {(int)Math.Max(0, game.Fuel)}", 62, 13, 10, Gold, true);
        Label(c, $"AMMO {game.Ammo}", 127, 13, 10, Mint, true);
        Label(c, $"SCORE {game.Score}", 213, 13, 10, Paper, true);
        if (game.Beacon || game.Boost > 0)
            Label(c, game.Beacon ? "Fly onto the fuel dock" : "Overdrive active", 91, 347, 11, Gold, true);
    }
}
