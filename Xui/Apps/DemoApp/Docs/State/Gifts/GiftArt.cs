using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using N = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Docs.State.Gifts;

// Original vector illustrations. All coordinates in Draw are in a 76 by 54 artboard.
internal static class GiftArt
{
    public static readonly Color Plum = new(0x513161FF), Violet = new(0x9142DAFF), Lilac = new(0xD9B6F7FF),
        Cream = new(0xFFF9F1FF), Peach = new(0xFFC7ABFF), Gold = new(0xFFCE69FF), Paper = new(0xF5EDFCFF);
    public static void Panel(IContext c, Rect r, N radius, Color fill)
    {
        c.BeginPath(); c.RoundRect(r, radius); c.SetFill(fill); c.Fill();
    }
    private static void Oval(IContext c, N x, N y, N w, N h, Color fill)
    {
        c.BeginPath(); c.Ellipse((x, y), w, h, 0, 0, (N)Math.Tau); c.SetFill(fill); c.Fill();
    }
    public static void Star(IContext c, N x, N y, N radius)
    {
        c.BeginPath();
        for (int i = 0; i < 10; i++)
        {
            var angle = i * Math.PI / 5 - Math.PI / 2;
            var length = i % 2 == 0 ? radius : radius * 0.43f;
            Point point = (x + length * (N)Math.Cos(angle), y + length * (N)Math.Sin(angle));
            if (i == 0) c.MoveTo(point); else c.LineTo(point);
        }
        c.ClosePath(); c.SetFill(Gold); c.Fill();
    }
    public static void Draw(IContext c, Gift g, N x, N y, N scale)
    {
        c.Save(); c.Translate((x,y)); c.Scale((scale,scale));
        void Box(int px,int py,int w,int h,int radius,Color color) => Panel(c,new(px,py,w,h),radius,color);
        switch (g)
        {
            case Gift.Candle:
                Box(10,17,56,28,8,Plum); Box(12,17,52,25,7,Violet);
                Oval(c,38,17,28,10,Plum); Oval(c,38,17,25,8,Cream); Oval(c,38,15,2,4,Gold); Star(c,38,32,8); break;
            case Gift.Jar:
                Box(19,12,38,38,7,Plum); Box(21,14,34,32,6,Cream);
                for(int i=0;i<4;i++){Box(26+i*7,23,3,18,1,Peach); Oval(c,27+i*7,23,3,4,Violet);}
                Box(21,6,34,9,3,Lilac); break;
            case Gift.Prompts: case Gift.Cards: case Gift.Postcards: case Gift.Stamps:
                Box(17,5,49,32,3,Plum); Box(19,7,45,28,2,Peach);
                Box(8,16,50,32,3,Plum); Box(10,18,46,28,2,g == Gift.Postcards ? Cream : Lilac);
                if(g == Gift.Postcards){Oval(c,43,25,4,4,Gold); c.BeginPath();c.MoveTo((10,44));c.LineTo((28,27));c.LineTo((54,44));c.ClosePath();c.SetFill(Violet);c.Fill();}
                else Star(c,33,32,11); break;
            case Gift.Notebook: case Gift.Story: case Gift.Matches:
                Box(15,5,46,44,5,Plum); Box(17,7,42,38,3,g == Gift.Matches ? Peach : Violet);
                Box(48,6,5,40,1,Gold); Box(19,45,38,2,1,Cream); Star(c,33,25,8);break;
            case Gift.Pencil: case Gift.Honey:
                for(int i=0;i<3;i++){Box(19+i*12,7+i*2,8,38,3,i==1?Violet:Gold);Box(20+i*12,8+i*2,6,5,1,Peach);}break;
            case Gift.Mask: case Gift.Socks:
                Oval(c,27,27,18,12,Lilac); Oval(c,49,27,18,12,Violet);
                if(g==Gift.Mask)Box(25,21,26,6,2,Plum);else {Oval(c,26,25,10,7,Plum);Oval(c,49,25,10,7,Plum);}break;
            case Gift.Biscuits:
                for(int i=0;i<2;i++){Oval(c,25+25*i,27,17,17,Peach);for(int j=0;j<3;j++)Oval(c,18+i*25+j*6,24+j%2*8,2,2,Plum);}break;
            case Gift.Tea: case Gift.Infuser:
                Oval(c,55,24,12,10,Plum);Oval(c,55,24,8,6,Cream);Box(10,13,44,28,9,Lilac);
                Oval(c,32,14,22,6,Plum);Star(c,32,28,7);break;
        }
        c.Restore();
    }
}

internal sealed class GiftTile : Button
{
    private Gift? item;
    public Gift? Item { get => item; set => SetViewRenderProperty(ref item, value); }
    private int slot;
    public int Slot { get => slot; set => SetViewProperty(ref slot, value); }
    private bool compact;
    public bool Compact { get => compact; set => SetViewProperty(ref compact, value); }
    private bool conflict;
    public bool Conflict { get => conflict; set => SetViewRenderProperty(ref conflict, value); }
    private bool available = true;
    public bool Available { get => available; set => SetViewRenderProperty(ref available, value); }
    private string caption = "";
    public string Caption { get => caption; set => SetViewRenderProperty(ref caption, value); }
    private string detail = "";
    public string Detail { get => detail; set => SetViewRenderProperty(ref detail, value); }
    public override void OnPointerEvent(ref Xui.Core.UI.Input.PointerEventRef e, Xui.Core.UI.Input.EventPhase phase)
    {
        if (Available) base.OnPointerEvent(ref e, phase);
    }

    public GiftTile() { HorizontalAlignment = HorizontalAlignment.Stretch; }
    protected override Size MeasureCore(Size size, IMeasureContext c) => (size.Width, Compact ? 89 : 80);
    protected override void RenderCore(IContext c)
    {
        var r = Frame;
        var bg = Conflict ? GiftArt.Peach : Compact ? GiftArt.Cream : GiftArt.Paper;
        GiftArt.Panel(c, new(r.X+1,r.Y+2,r.Width-3,r.Height-5),8,bg);
        if(Item is { } g)
        {
            GiftArt.Draw(c,g,Compact ? r.Center.X-38 : r.X+5,r.Y+(Compact?4:11),1);
            if(Compact) Write(GiftBox.Name(g),r.Center.X,r.Y+63,13,true);
            else
            {
                Write(GiftBox.Name(g),r.X+86,r.Y+10,16,false);
                Write(Detail,r.X+86,r.Y+32,12,false);
                Write(Caption,r.X+86,r.Y+50,13,false,Available ? GiftArt.Violet : GiftArt.Plum);
            }
        }
        else { Write("+",r.Center.X,r.Y+10,29,true); Write(Text,r.Center.X,r.Y+55,13,true); }
        void Write(string text,N x,N y,int size,bool center,Color? ink=null)
        {
            c.SetFont(new Font(size,"Inter",FontWeight.Medium)); c.TextBaseline=TextBaseline.Top;
            c.TextAlign=center?TextAlign.Center:TextAlign.Left; c.SetFill(ink??GiftArt.Plum); c.FillText(text,(x,y));
        }
    }
}
