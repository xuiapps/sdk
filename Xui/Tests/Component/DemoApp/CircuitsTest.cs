using Circuits;
using Xui.Apps.DemoApp.Pages.Circuits;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class CircuitsTest
{
    private static void Send(GameView game, PointerEventType type, Point p)
    {
        var state = new PointerState(p,default,1,0,default,0,0,0,PointerType.Touch,default,default);
        var e = new PointerEventRef(type,1,0,true,state,[],[]);
        game.OnPointerEvent(ref e,EventPhase.Bubble);
    }

    private static void Drag(GameView game, Point a, Point b)
    {
        Send(game,PointerEventType.Down,a);
        Send(game,PointerEventType.Move,b);
        Send(game,PointerEventType.Up,b);
    }

    private static void Advance(GameView game, int frames)
    {
        for (int i = 0; i < frames; i++)
            game.Animate(TimeSpan.FromMilliseconds(i*16),TimeSpan.FromMilliseconds((i+1)*16));
    }

    private static string Render(View view)
    {
        Size size = (480,520);
        using var buffer = new MemoryStream();
        using (var c = new SvgDrawingContext(size,buffer,Xui.Core.Fonts.Inter.URIs,keepOpen:true))
        {
            var frame = new LayoutFrameContext(default,default,c,c,default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size,LayoutSizeMode.Exact,LayoutSizeMode.Exact),
                new ArrangeConstraints(size,default,(0,0)));
            LayoutMeasurements measurements = default;
            view.Update(in frame,in update,ref measurements);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static GameView Wiring()
    {
        var page = new CircuitsExample();
        Assert.Contains("The first circuit",Render(page));
        var game = Assert.IsType<GameView>(page.Content);
        Send(game,PointerEventType.Down,(450,29));
        Assert.Contains("Connect with wires",Render(game));
        return game;
    }

    [Fact]
    public void RepairShort() => Storyboard.Verify("Circuits.Repair",480,520,2,4,board =>
    {
        var game = Wiring();
        Drag(game,(120,222),(120,366));
        Advance(game,20);
        Assert.Contains("Short circuit!",Render(game));
        board.Panel("Spot the battery bypass",game);
        Send(game,PointerEventType.Down,(14,295));
        Send(game,PointerEventType.Move,(85,295));
        board.Panel("Swipe across the hot wire",game);
        Send(game,PointerEventType.Up,(85,295));
        Advance(game,20);
        Assert.DoesNotContain("Short circuit!",Render(game));
        Drag(game,(120,222),(360,222));
        board.Panel("Connect the upper terminals",game);
        Drag(game,(120,366),(360,366));
        Advance(game,11);
        string lit = Render(game);
        Assert.Contains("Level solved",lit);
        board.Panel("Close the loop to light the lamp",game);
        Advance(game,2);
        Assert.NotEqual(lit,Render(game));
    });

    [Fact]
    public void CompareLamps() => Storyboard.Verify("Circuits.Lamps",480,520,2,2,board =>
    {
        var game = Wiring();
        for (int i = 0; i < 2; i++) Send(game,PointerEventType.Down,(450,29));
        foreach (bool parallel in new[] { false, true })
        {
            Send(game,PointerEventType.Down,(450,29));
            Drag(game,(240,465),(240,251));
            Advance(game,15);
            Drag(game,(240,465),(372,336));
            Advance(game,15);
            Drag(game,(108,209),(240,209));
            Drag(game,(108,379),(372,379));
            if (parallel)
            {
                Drag(game,(240,209),(372,294));
                Drag(game,(240,294),(372,379));
            }
            else Drag(game,(240,294),(372,294));
            Advance(game,9);
            var svg = Render(game);
            Assert.Contains("Level solved",svg);
            Assert.Contains(parallel ? "0.88 A per lamp" : "0.48 A per lamp",svg);
            board.Panel(parallel ? "Parallel lamps split the supply current" : "Series lamps share one current",game);
        }
    });

    [Fact]
    public void SwipeCutsBothRailsAndCancelLeavesThemIntact()
    {
        var game = Wiring();
        Drag(game,(120,222),(360,222));
        Drag(game,(120,366),(360,366));
        Send(game,PointerEventType.Down,(240,172));
        Send(game,PointerEventType.Move,(240,390));
        Send(game,PointerEventType.Cancel,(240,390));
        Assert.Contains("Level solved",Render(game));
        Drag(game,(240,172),(240,390));
        Drag(game,(120,222),(360,222));
        Assert.DoesNotContain("Level solved",Render(game));
        Drag(game,(120,366),(360,366));
        Assert.Contains("Level solved",Render(game));
        Drag(game,(240,222),(240,222));
        Assert.DoesNotContain("Level solved",Render(game));
    }

    [Fact]
    public void ToolboxDragsEaseAndSettleAndLockedWiresSurvive()
    {
        var game = new GameView();
        Render(game);
        Send(game,PointerEventType.Down,(180,465));
        Send(game,PointerEventType.Move,(120,294));
        var initial = Render(game);
        Advance(game,3);
        Assert.NotEqual(initial,Render(game));
        Send(game,PointerEventType.Up,(120,294));
        var drop = Render(game);
        Advance(game,16);
        var settled = Render(game);
        Assert.NotEqual(drop,settled);
        Advance(game,2);
        Assert.Equal(settled,Render(game));
        Drag(game,(240,172),(240,390));
        Drag(game,(240,465),(360,294));
        Advance(game,16);
        Assert.Contains("Level solved",Render(game));
    }
}
