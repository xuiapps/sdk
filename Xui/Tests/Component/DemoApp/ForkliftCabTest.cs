using Xui.Apps.DemoApp.Pages.Archery;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class ForkliftCabTest
{
    [Theory]
    [InlineData(PointerType.Mouse)]
    [InlineData(PointerType.Touch)]
    public void PedalsBrakeOnReleaseAndLeverHoldsIntermediateHeight(PointerType device)
    {
        var game = new RangeGame(RangeLevel.LoadingRamp);
        var yard = game.Yard!;
        var page = new ForkliftPro(game);
        var size = new Size(480, 300);
        using var buffer = new MemoryStream();
        using var canvas = new SvgDrawingContext(size, buffer, Xui.Core.Fonts.Inter.URIs, keepOpen: true);
        var frame = new LayoutFrameContext(default, default, canvas, canvas, default);
        var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
            new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
            new ArrangeConstraints(size, default, (0, 0)));
        LayoutMeasurements measures = default;
        page.Update(in frame, in update, ref measures);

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
