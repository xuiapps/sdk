using Xui.Apps.DemoApp.Pages.Archery;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class ArcherTouchTest
{
    [Fact]
    public void PinchPanThenAimAndHitOrchardTarget()
    {
        var game = new RangeGame();
        var page = new ArcherRange(game);
        var size = new Size(800,300);
        using var bitmap = new SoftwareContext(800,300) { Fonts = new(Xui.Core.Fonts.Inter.URIs) };
        var frame = new LayoutFrameContext(default, default, bitmap, bitmap, default);
        var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
            new MeasureConstraints(size,LayoutSizeMode.Exact,LayoutSizeMode.Exact),new ArrangeConstraints(size,default,(0,0)));
        LayoutMeasurements measures = default;
        page.Update(in frame,in update,ref measures);

        void Touch(PointerEventType type,int id,int x,int y)
        {
            var state = new PointerState((x,y),default,1,0,default,0,0,0,PointerType.Touch,default,default);
            var e = new PointerEventRef(type,id,0,id == 1,state,[],[]);
            page.OnPointerEvent(ref e,EventPhase.Bubble);
        }

        Touch(PointerEventType.Down,1,360,120);
        Touch(PointerEventType.Down,2,440,120);
        Touch(PointerEventType.Move,1,320,120);
        Touch(PointerEventType.Move,2,480,120);
        Touch(PointerEventType.Up,2,480,120);
        Touch(PointerEventType.Move,1,340,120);
        Touch(PointerEventType.Up,1,340,120);
        Assert.Equal(0,game.Shots);

        // The third orchard target is at (700,156) after the pinch and pan.
        Touch(PointerEventType.Down,1,680,246);
        Touch(PointerEventType.Move,1,700,240);
        page.Update(in frame,in update,ref measures);
        using var png = new MemoryStream();
        bitmap.SavePng(png);
        File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,"ArcherRange.TouchAim.png"),png.ToArray());
        png.Position = 0;
        var pixels = PngDecoder.LoadRGBA(png,out int width,out _);
        byte[] Pixel(int x,int y) => pixels[(4*(width*y+x))..(4*(width*y+x)+3)];
        Assert.Equal(new byte[]{245,233,206},Pixel(2,5));
        Assert.Equal(new byte[]{40,73,67},Pixel(2,290));
        Assert.Equal(new byte[]{255,245,219},Pixel(703,159));
        Touch(PointerEventType.Up,1,700,240);
        Assert.Equal(1,game.Shots);
        for (int i=0;i<245;i++) game.Step();
        Assert.Equal(1,game.Score);

        Touch(PointerEventType.Down,3,240,130);
        Touch(PointerEventType.Cancel,3,240,130);
        Assert.Equal(1,game.Shots);
    }
}
