using Xui.Apps.DemoApp.Pages.Archery;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class RangeStoryboardTest
{
    [Theory]
    [InlineData(RangeLevel.LoadingRamp)]
    [InlineData(RangeLevel.LastTrain)]
    [InlineData(RangeLevel.Switchyard)]
    [InlineData(RangeLevel.ParcelRelay)]
    [InlineData(RangeLevel.ParcelRelay, true)]
    [InlineData(RangeLevel.SignalWorks)]
    [InlineData(RangeLevel.SignalWorks, true)]
    [InlineData(RangeLevel.FreightDock)]
    [InlineData(RangeLevel.Siege)]
    [InlineData(RangeLevel.Cart)]
    [InlineData(RangeLevel.Cart, true)]
    [InlineData(RangeLevel.Bank)]
    [InlineData(RangeLevel.Needle)]
    [InlineData(RangeLevel.Quarry)]
    public void RenderRangeToSvgAndPng(RangeLevel level, bool finalStation = false)
    {
        const int width = 1600, height = 620;
        using var svg = new MemoryStream();
        using (var canvas = new SvgDrawingContext((width, height), svg, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
            Draw(canvas, level, finalStation);

        using var bitmap = new SoftwareContext(width, height) { Fonts = new(Xui.Core.Fonts.Inter.URIs) };
        Draw(bitmap, level, finalStation);
        using var png = new MemoryStream();
        bitmap.SavePng(png);
        png.Position = 0;
        var pixels = PngDecoder.LoadRGBA(png, out int w, out int h);
        Assert.Equal((width, height), (w, h));
        // At this height the gate interiors are clear of the signals and the arrow.
        for (int panel = 0; level == RangeLevel.Switchyard && panel < 3; panel++)
            for (int gate = 0; gate < 3; gate++)
            {
                int x = 33 + 528 * panel + 180 + 100 * gate;
                int index = (400 * width + x) * 4;
                bool solidGate = pixels[index] == 0x85 && pixels[index + 1] == 0x58 && pixels[index + 2] == 0x40;
                Assert.Equal(panel == 0 || (panel == 1 && gate > 0), solidGate);
            }
        if (level == RangeLevel.Needle)
        {
            for (int panel = 0; panel < 3; panel++)
            {
                int scanner = 4 * (400 * width + 221 + 528 * panel);
                Assert.Equal(panel == 2, pixels[scanner + 1] - pixels[scanner] > 60);
            }
            // In the impact panel, the stone stops at the lip and its unused travel extends beyond it.
            int stop = 4 * (383 * width + 669), beyond = 4 * (381 * width + 706);
            Assert.Equal(new byte[] { 189, 80, 58 }, pixels[stop..(stop + 3)]);
            Assert.Equal(new byte[] { 121, 89, 78 }, pixels[beyond..(beyond + 3)]);
        }
        string path = Path.Combine(AppContext.BaseDirectory, $"ArcherRange.{level}{(finalStation ? level == RangeLevel.Cart ? ".CargoHoist" : level == RangeLevel.ParcelRelay ? ".SwingDock" : ".ReturnStop" : "")}.Storyboard");
        File.WriteAllBytes(path + ".svg", svg.ToArray());
        File.WriteAllBytes(path + ".png", png.ToArray());
    }

    private static void Draw(IContext ctx, RangeLevel level, bool finalStation)
    {
        void Text(int x, int y, string value, int size, uint color = 0x193E38FF, bool bold = false)
        {
            ctx.SetFont(new Font(size, "Inter", bold ? FontWeight.Bold : FontWeight.Normal));
            ctx.TextBaseline = TextBaseline.Alphabetic;
            ctx.SetFill(new Color(color));
            ctx.FillText(value, (x, y));
        }

        ctx.SetFill(new Color(0xFAF6EAFF));
        ctx.FillRect((0, 0, 1600, 620));
        ctx.SetFill(new Color(0x193E38FF));
        ctx.FillRect((0, 0, 1600, 125));
        bool mail = level == RangeLevel.LastTrain;
        bool forklift = mail || level == RangeLevel.LoadingRamp;
        bool relay = level == RangeLevel.ParcelRelay;
        bool signal = level == RangeLevel.SignalWorks;
        bool swingDock = relay && finalStation;
        bool returnStop = signal && finalStation;
        bool dock = level == RangeLevel.FreightDock;
        bool rewind = level == RangeLevel.Siege;
        bool cart = level == RangeLevel.Cart;
        bool hoist = cart && finalStation;
        bool bank = level == RangeLevel.Bank;
        bool needle = level == RangeLevel.Needle;
        bool quarry = level == RangeLevel.Quarry;
        Text(35, 35, forklift ? "XUI   /   FORKLIFT PRO" : dock ? "XUI   /   PHYSICS FIELD NOTES     •     FREIGHT DOCK" : rewind ? "XUI   /   PHYSICS FIELD NOTES     •     SIEGE TOWER" : relay ? "XUI   /   PHYSICS FIELD NOTES     •     PARCEL RELAY" : signal ? "XUI   /   PHYSICS FIELD NOTES     •     SIGNAL WORKS" : cart ? "XUI   /   PHYSICS FIELD NOTES     •     CART RUN" : quarry ? "XUI   /   PHYSICS FIELD NOTES     •     SLEEPING QUARRY" : needle ? "XUI   /   PHYSICS FIELD NOTES     •     NEEDLE GATE" : bank ? "XUI   /   PHYSICS FIELD NOTES     •     BANK SHOT" : "XUI   /   PHYSICS FIELD NOTES     •     SWITCHYARD", 17, 0xB8D5BEFF);
        Text(33, 94, mail ? "The mail waits for one last forklift" : forklift ? "One crate, two wheels, no straps" : dock ? "Special delivery, springs attached" : rewind ? "One more shot at yesterday" : hoist ? "A lift across the yard" : returnStop ? "One stop, two encounters" : swingDock ? "A handoff on the turn" : relay ? "Catch the courier at the crossing" : signal ? "A quarter turn with a catch" : cart ? "Two sprung wheels, one rough delivery" : quarry ? "Let sleeping slate lie" : needle ? "Too fast for a single frame" : bank ? "Take the long way around" : "One arrow opens the Switchyard", 48, 0xFFF5DBFF, true);

        var game = new RangeGame(level);
        if (returnStop) { game.TurnSignal(true); game.TurnSignal(false); Assert.Equal(2, game.Score); }
        if (swingDock)
        {
            game.DispatchParcel(false);
            game.PrepareParcelDock();
            game.DispatchParcel(true);
            game.PrepareParcelDock();
            Assert.Equal(2, game.Score);
        }
        (string Title, string Caption)[] panels = mail ? [
            ("Wait for the tug", "Stop with the mail low until the light turns green."),
            ("Seal the manifest", "Cross the scanner with the forks raised."),
            ("Catch the last train", "Brake on the stripe. Keep the mail at rack height.")
        ] : forklift ? [
            ("Lift at dispatch", "Raise the forks before the ramp."),
            ("Climb under load", "Tyres pull uphill. Friction holds the crate."),
            ("Park at receiving", "Stop inside the stripe and lower the forks.")
        ] : dock ? [
            ("Raise the pallet", "The suspension takes the parcel up to rail height."),
            ("Cross the yard", "The drive hauls sideways. The clamp holds tight."),
            ("Set it down", "Three controls, one parcel delivered upright.")
        ] : rewind ? [
            ("Pick a tower", "Three crates, six stones and a settled world."),
            ("Make a dent", "The first stone knocks a crate off the plinth."),
            ("Rewind the shot", "The tower is back. So is your stone.")
        ] : hoist ? [
            ("Load up", "The cable hangs low. A welded latch holds the lid."),
            ("Reel it in", "Purple marks the anchors as the winch lifts."),
            ("Carry it across", "The trolley carries the load to the last flag.")
        ] : returnStop ? [
            ("Start at the stop", "Signal three rests against the red pin."),
            ("Swing too far", "The far tip swings back into the same pin."),
            ("Take the short turn", "A quarter turn clears the pin and opens the line.")
        ] : swingDock ? [
            ("Read the swing", "The parcel starts on the tip of the turning arm."),
            ("Too late", "The courier clears the arc before the tip arrives."),
            ("Meet mid-turn", "Swing sooner. The tip meets the courier in flight.")
        ] : relay ? [
            ("Read the crossing", "The parcel rides east. The courier heads north."),
            ("Wait too long", "The courier is already beyond the belt."),
            ("Dispatch on time", "One parcel delivered. Nobody missed a tick.")
        ] : signal ? [
            ("Inspect the arc", "The first red stop sits inside the upper arc."),
            ("Catch the tip", "The arm hits mid-turn. Both end poses fit."),
            ("Reverse the turn", "Take the lower arc. Signal one clears.")
        ] : cart ? [
            ("Release the cart", "Hit the signal to lift the barrier and start the cart."),
            ("Ride the first bump", "Each wheel can rise beneath the cargo bed."),
            ("Deliver the cargo", "Across the seams. Three flags and one safe parcel.")
        ] : quarry ? [
            ("Wait for quiet", "Both piles settle. All eighteen blocks sleep."),
            ("Lob a stone", "The stone arcs toward the near pocket."),
            ("Wake the neighbors", "The near pile stirs. The far nine sleep on.")
        ] : needle ? [
            ("Aim past the lip", "One tick would carry the stone past the gate."),
            ("Stop at impact", "The dots show the rest of the attempted step."),
            ("Flatten the angle", "The scanner logs the crossing. The stone scores.")
        ] : bank ? [
            ("Read the rebound", "The guide reflects off the underside of the rail."),
            ("Catch the bounce", "The stone turns back toward the first target."),
            ("Score off the rail", "One banked shot. One target down.")
        ] : [
            ("Line up the signals", "Three solid gates block the route."),
            ("Cross signal one", "Signal one starts the lift. The arrow flies on."),
            ("Clear the yard", "A crate jams lift three. The arrow slips under.")
        ];
        for (int i = 0; i < panels.Length; i++)
        {
            if (game.Yard is { } yard)
            {
                if (mail && i == 0)
                {
                    yard.Drive(1);
                    for (int tick = 0; tick < 900 && yard.LoadX < 7; tick++) game.Step();
                    yard.Drive(0);
                    for (int tick = 0; tick < 900 && !yard.ClearToPass; tick++) game.Step();
                    Assert.True(yard.ClearToPass);
                }
                else if (i == 0) yard.SetLift(1);
                if (mail && i == 1)
                {
                    yard.SetLift(1);
                    for (int tick = 0; tick < 300; tick++) game.Step();
                }
                if (i == 1) { yard.SetLift(0); yard.Drive(1); }
                if (i == 2)
                {
                    for (int tick = 0; tick < 2400 && yard.LoadX < (mail ? 19 : 18); tick++) game.Step();
                    yard.Drive(0);
                    yard.SetLift(mail ? 1 : -1);
                }
                for (int tick = 0; tick < 1800; tick++)
                {
                    game.Step();
                    if (i == 1 && yard.TruckX > (mail ? 13 : 11) || i == 0 && tick >= 300) break;
                }
                if (mail) Assert.Equal(i > 0, yard.Scanned);
                Assert.False(yard.Lost);
                Assert.Equal(i == 2, yard.Delivered);
            }
            if (dock)
            {
                game.DispatchFreight();
                for (int tick = 0; tick < 2400 && game.FreightMoving; tick++) game.Step();
                Assert.Equal(i+1,game.Score);
            }
            if (relay && i == 1) game.DispatchParcel(true);
            if (relay && i == 2) { game.PrepareParcelDock(); game.DispatchParcel(false); }
            if (relay) Assert.Equal((swingDock ? 2 : 0) + (i == 2 ? 1 : 0), game.Score);
            if (signal && i > 0) game.TurnSignal(clockwise: i == 2);
            if (signal && i == 1) Assert.InRange(game.LastTurnFraction, returnStop ? .55f : .3f, returnStop ? .7f : .5f);
            if (signal) Assert.Equal((returnStop ? 2 : 0) + (i == 2 ? 1 : 0), game.Score);
            if (!forklift && !relay && !signal && i == 1) game.Shoot(quarry ? new(3,10) : needle ? new(16, 3.55f) : bank ? new(8, 8) : new(16, 4.8f));
            if (rewind && i == 2) Assert.True(game.RewindShot());
            if (needle && i == 2) game.Shoot(new(16, .4f));
            int steps = i switch { 1 => cart ? 340 : bank ? 165 : level == RangeLevel.Switchyard ? 120 : 100, 2 => cart ? 1800 : quarry ? 1000 : 300, _ => quarry ? 900 : 0 };
            if (rewind) steps = i == 0 ? 120 : i == 1 ? 440 : 0;
            for (int tick = 0; tick < steps && !forklift; tick++) game.Step();
            if (rewind)
            {
                Assert.Equal(i == 1 ? 1 : 0,game.Shots);
                if (i == 2) Assert.Equal(0,game.Score);
            }
            if (hoist)
            {
                if (i > 0) game.TogglePhysics();
                if (i == 1) Assert.True(game.CableLength < 2);
                if (i == 2) Assert.True(game.TrolleyX > 17.5f);
            }
            if (cart && i == 2)
            {
                Assert.True(game.Cleared, $"Cart reached {game.Score} flags.");
                Assert.True(game.BumperReleased);
            }
            if (quarry)
            {
                Assert.Equal(9, game.SleepingSlate.Right);
                if (i == 0) Assert.Equal(9, game.SleepingSlate.Left);
                if (i == 2) { Assert.True(game.QuarryDisturbed); Assert.True(game.SleepingSlate.Left < 9); }
            }
            if (needle)
            {
                Assert.Equal(i == 1, game.ClippedGate);
                Assert.Equal(i == 2, game.PassedScanner);
            }
            if (needle || bank) Assert.Equal(i == 2 ? 1 : 0, game.Score);
            int x = 33 + 528 * i;
            Text(x, 181, $"0{i + 1}", 22, 0xAC4628FF, true);
            Text(x + 48, 181, panels[i].Title, 27, bold: true);
            ctx.Save();
            ctx.Translate((x, 210));
            var size = new Size(480, 300);
            var frame = new LayoutFrameContext(default, default, ctx, ctx, default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
                new ArrangeConstraints(size, default, (0, 0)));
            LayoutMeasurements measurements = default;
            PhysicsGamePage page = game.Yard != null || game.Level is RangeLevel.ParcelRelay or RangeLevel.FreightDock or RangeLevel.SignalWorks
                ? new ForkliftPro(game) : new ArcherRange(game);
            page.Update(in frame, in update, ref measurements);
            if (cart && !hoist && i == 1 && game.CartPosition is { } position)
            {
                float axleX = 20 * position.X, axleY = 242 - 20 * position.Y;
                ctx.SetStroke(new Color(0x35675AFF));
                ctx.LineWidth = 2;
                ctx.BeginPath(); ctx.MoveTo((axleX, axleY - 15)); ctx.LineTo((230, 154)); ctx.Stroke();
                ctx.Save();
                ctx.BeginPath(); ctx.Rect((183, 54, 211, 100)); ctx.Clip();
                ctx.Translate((288, 89)); ctx.Scale((2.5f, 2.5f)); ctx.Translate((-axleX, -axleY));
                page.Update(in frame, in update, ref measurements);
                ctx.Restore();
                ctx.SetStroke(new Color(0x35675AFF));
                ctx.StrokeRect((183, 54, 211, 100));
                Text(183, 49, "SUSPENSION   ×2.5", 12, 0x35675AFF, true);
            }
            ctx.Restore();
            ctx.SetStroke(new Color(0x193E38FF));
            ctx.LineWidth = 2;
            ctx.StrokeRect((x, 210, 480, 300));
            Text(x, 554, panels[i].Caption, 19);
            if (i == panels.Length - 1) continue;
            ctx.BeginPath();
            ctx.MoveTo((x + 488, 360)); ctx.LineTo((x + 516, 360));
            ctx.MoveTo((x + 508, 352)); ctx.LineTo((x + 516, 360)); ctx.LineTo((x + 508, 368));
            ctx.SetStroke(new Color(0x2B7567FF));
            ctx.LineWidth = 3;
            ctx.Stroke();
        }
    }
}
