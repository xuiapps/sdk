using System.Globalization;
using System.Text.RegularExpressions;
using Xui.Apps.DemoApp.Pages.Archery;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class ForkliftCabTest
{
    private static string Render(ForkliftPro page)
    {
        var size = new Size(480, 300);
        using var buffer = new MemoryStream();
        using (var canvas = new SvgDrawingContext(size, buffer, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
        {
            var frame = new LayoutFrameContext(default, default, canvas, canvas, default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
                new ArrangeConstraints(size, default, (0, 0)));
            LayoutMeasurements measures = default;
            page.Update(in frame, in update, ref measures);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    [Theory]
    [InlineData(RangeLevel.Foundry, 1)]
    [InlineData(RangeLevel.Glassworks, -1)]
    [InlineData(RangeLevel.LastTrain, 1)]
    public void DrivingThroughRedFailsTheShift(RangeLevel level, int direction)
    {
        var game = new RangeGame(level);
        var yard = game.Yard!;
        yard.Drive(direction);
        for (int i = 0; i < 1800 && !yard.Lost; i++) game.Step();
        Assert.True(yard.RanRed);
        Assert.True(yard.Lost);
        Assert.Contains("Red line crossed", Render(new ForkliftPro(game)));
    }

    [Theory]
    [InlineData(RangeLevel.LoadingRamp, 19, false)]
    [InlineData(RangeLevel.ColdStore, 15.5f, true)]
    [InlineData(RangeLevel.ReturnLoad, 5.5f, false)]
    [InlineData(RangeLevel.PrintWorks, 18f, true)]
    [InlineData(RangeLevel.Ferry, 5.7f, false)]
    [InlineData(RangeLevel.Foundry, 19, false)]
    [InlineData(RangeLevel.Glassworks, 4.8f, true)]

    public void ShiftCanBeDeliveredWithTheCabControls(RangeLevel level, float brakeAt, bool high) =>
        Deliver(level, brakeAt, high, null);

    [Fact]
    public void LastTrainStoryboard() =>
        Storyboard.Verify("Forklift.LastTrain", 480, 300, 2, 4,
            board => Deliver(RangeLevel.LastTrain, 19, true, board), NormalizeParkingPoses);

    // Small differences in the physics solver accumulate on the ramp across platforms.
    // Only the five body transforms in the final panel may differ by subpixel amounts.
    private static string NormalizeParkingPoses(string expected, string actual)
    {
        const string caption = "Park high at the mail platform";
        var pose = new Regex("""<g transform="translate\(([-.\d]+),([-.\d]+)\)">\s*<g transform="matrix\(([-.\d]+),([-.\d]+),([-.\d]+),([-.\d]+),0,0\)">""");
        var reference = pose.Matches(expected, expected.IndexOf(caption, StringComparison.Ordinal));
        int body = 0;
        var result = pose.Replace(actual, match =>
        {
            var target = reference[body];
            // The two rolling wheels rotate slightly more than the chassis, fork and load.
            decimal rotationTolerance = body is 1 or 2 ? 0.05m : 0.01m;
            for (int i = 1; i <= 6; i++)
            {
                decimal a = decimal.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture);
                decimal b = decimal.Parse(target.Groups[i].Value, CultureInfo.InvariantCulture);
                decimal tolerance = i <= 2 ? 0.5m : rotationTolerance;
                Assert.True(Math.Abs(a - b) <= tolerance,
                    $"Parking body {body} exceeded tolerance {tolerance}. Expected {target.Value}, got {match.Value}");
            }
            body++;
            return target.Value;
        }, 5, actual.IndexOf(caption, StringComparison.Ordinal));
        Assert.Equal(5, body);
        return result;
    }

    private static void Deliver(RangeLevel level, float brakeAt, bool high, Storyboard? board)
    {
        var game = new RangeGame(level);
        var yard = game.Yard!;
        board?.Panel("Approach the yellow marks", new ForkliftPro(game),
            new TextBubble("Yield to the tug", (193,89), (208,191)));
        int direction = Math.Sign(brakeAt - yard.LoadX);
        yard.SetLift(1);
        for (int i = 0; i < 300; i++) game.Step();
        yard.SetLift(0);
        yard.Drive(direction);
        if (!yard.ClearToPass)
        {
            float approach = level switch
            {
                RangeLevel.Foundry => 10,
                RangeLevel.Glassworks => 17.5f,
                _ => 7
            };
            for (int i = 0; i < 1500 && (approach - yard.LoadX)*direction > 0; i++) game.Step();
            yard.Drive(0);
            if (level == RangeLevel.LastTrain)
            {
                for (int i = 0; i < 300; i++) game.Step();
                Assert.False(yard.ClearToPass);
                board?.Panel("Brake and lower the mail", new ForkliftPro(game),
                    new Highlight((392,247,68,50)));
                yard.SetLift(-1);
            }
            for (int i = 0; i < 900 && !yard.ClearToPass; i++) game.Step();
            board?.Panel("Wait for green, then lift to scan", new ForkliftPro(game),
                new Highlight((155,140,50,50)));
            Assert.True(yard.ClearToPass, $"{level} x={yard.LoadX}, red={yard.RanRed}, lift={yard.ForkHeight}");
            yard.SetLift(1);
            for (int i = 0; i < 300; i++) game.Step();
            yard.SetLift(0);
            yard.Drive(direction);
        }
        for (int i = 0; i < 4800 && (brakeAt - yard.LoadX)*direction > 0 && !yard.Lost; i++)
            game.Step();
        yard.Drive(0);
        yard.SetLift(high ? 1 : -1);
        for (int i = 0; i < 1200 && !yard.Delivered; i++) game.Step();
        board?.Panel("Park high at the mail platform", new ForkliftPro(game),
            new TextBubble("Scan complete", (174,80), (255,138)));
        Assert.True(yard.Delivered, $"{level} x={yard.LoadX:F2}, lift={yard.ForkHeight:F2}, lost={yard.Lost}");
    }

    [Theory]
    [InlineData(PointerType.Mouse)]
    [InlineData(PointerType.Touch)]
    public void PedalsBrakeOnReleaseAndLeverHoldsIntermediateHeight(PointerType device)
    {
        var game = new RangeGame(RangeLevel.LoadingRamp);
        var yard = game.Yard!;
        var page = new ForkliftPro(game);
        Render(page);

        void Send(PointerEventType type, int id, int x, int y)
        {
            var state = new PointerState((x,y), default, 1, 0, default, 0, 0, 0, device, default, default);
            var e = new PointerEventRef(type, id, 0, id == 1, state, [], []);
            page.OnPointerEvent(ref e, EventPhase.Bubble);
        }
        Send(PointerEventType.Down,1,52,268);
        Assert.Equal(-1, yard.Direction);
        Send(PointerEventType.Up,1,0,180);
        Assert.Equal(0, yard.Direction);

        Send(PointerEventType.Down,1,414,268);
        Send(PointerEventType.Move,1,414,259);
        Assert.Equal(.5f, yard.LiftInput);
        if (device == PointerType.Touch)
        {
            Send(PointerEventType.Down,2,126,268);
            Assert.Equal(1, yard.Direction);
            Assert.Equal(.5f, yard.LiftInput);
            Send(PointerEventType.Cancel,2,126,268);
            Assert.Equal(0, yard.Direction);
        }
        for (int i=0; i<180; i++) game.Step();
        Send(PointerEventType.Up,1,414,259);
        float height = yard.ForkHeight;
        Assert.InRange(height,.15f,.8f);
        for (int i=0; i<240; i++) game.Step();
        Assert.InRange(yard.ForkHeight,height-.03f,height+.03f);
        Send(PointerEventType.Down,1,414,268);
        Send(PointerEventType.Move,1,414,292);
        Assert.Equal(-1, yard.LiftInput);
        Send(PointerEventType.LostCapture,1,414,292);
        Assert.Equal(0, yard.LiftInput);
    }
}
