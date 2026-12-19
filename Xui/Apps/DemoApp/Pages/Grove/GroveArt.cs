using static Xui.Apps.DemoApp.Pages.Business.Art;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Pages.Grove;

internal static class GroveArt
{
    internal const uint Ink = 0x143C32FF, Pine = 0x084C39FF, Green = 0x147456FF,
        Muted = 0x546D65FF, Lime = 0xD5F48FFF, Mint = 0xE0F2E6FF,
        Paper = 0xF5F6F0FF, White = 0xFFFFFFFF, Orange = 0xFFAC40FF;

    internal static void Flower(IContext c, NFloat x, NFloat y, NFloat radius, uint color, uint center)
    {
        c.Save(); c.Translate((x,y));
        for (int i = 0; i < 8; i++)
        {
            Oval(c,0,-radius*.6f,radius*.32f,radius*.49f,color);
            c.Rotate(NFloat.Pi/4);
        }
        Oval(c,0,0,radius*.33f,radius*.33f,center);
        c.Restore();
    }

    internal static void Barcode(IContext c, Membership member, NFloat width, NFloat height)
    {
        var bits = MemberBarcode.Encode(member.Number);
        // Keep equal-width modules, integer edges and clear space on both sides.
        NFloat module = NFloat.Floor(width / 117);
        NFloat start = NFloat.Round((width-bits.Length*module)/2);
        c.SetFill(Colors.Black);
        for (int i = 0; i < bits.Length; i++)
            if (bits[i] == '1') c.FillRect((start+i*module,0,module,height));
        string id = member.Number;
        Text(c,$"{id[..4]}  {id[4..8]}  {id[8..]}",width/2,height+16,13,Ink,TextAlign.Center);
    }

    // Product illustrations use a 64-point local canvas.
    internal static void ProductArt(IContext c, Product product, Point origin, NFloat size)
    {
        c.Save(); c.Translate(origin); c.Scale((size/64,size/64));
        uint background = product switch
        {
            Product.Coffee => 0xF6DFD2FF, Product.Milk => 0xD7ECF5FF, Product.Pear => 0xE8F0C7FF,
            Product.Voucher => Mint, _ => 0xFFEAC3FF
        };
        Box(c,(0,0,64,64),14,background);
        Oval(c,32,51,21,4,0x563C2419);
        switch (product)
        {
            case Product.Orange:
                Oval(c,26,34,18,18,0xF67E1DFF);
                Oval(c,23,31,15,15,Orange);
                Oval(c,16,25,2,4,0xFFDA8CFF,.6f);
                Oval(c,34,13,11,4,Green,-.5f);
                Oval(c,42,41,15,15,0xF69020FF);
                Oval(c,42,41,13,13,White);
                Oval(c,42,41,11,11,Orange);
                c.Translate((42,41));
                for (int i = 0; i < 8; i++)
                {
                    Stroke(c,White,1,(0,0),(0,11)); c.Rotate(NFloat.Pi/4);
                }
                break;
            case Product.Coffee:
                Box(c,(18,15,28,37),5,White);
                Box(c,(16,24,32,21),3,0x9E4931FF);
                Flower(c,32,34,7,0xFFE0A6FF,Orange);
                Box(c,(15,12,34,6),2,Ink);
                Box(c,(18,9,28,5),2,Pine);
                break;
            case Product.Bread:
                Oval(c,32,35,25,16,0xAF5528FF,-.4f);
                Oval(c,31,32,24,15,0xE49238FF,-.4f);
                for (int i = 0; i < 3; i++)
                    Oval(c,19+10*i,32-4*i,3,9,0xFFE7AAFF,-.55f);
                break;
            case Product.Milk:
                Box(c,(21,10,22,10),2,0x497FA3FF);
                Box(c,(18,17,28,38),3,White);
                Box(c,(18,24,28,23),1,0x347DABFF);
                Text(c,"OAT",32,36,10,White,TextAlign.Center,true);
                break;
            case Product.Pear:
                Stroke(c,Ink,3,(32,23),(34,9));
                Oval(c,24,13,9,4,Green,.38f);
                Oval(c,33,30,11,15,0xAEC144FF);
                Oval(c,32,40,17,14,0xAEC144FF);
                Oval(c,23,38,3,6,0xE4EA75FF,.4f);
                break;
            case Product.Voucher:
                c.Translate((32,32)); c.Rotate(-.2f);
                Box(c,(-24,-15,48,30),5,Pine);
                Oval(c,-24,0,4,4,background); Oval(c,24,0,4,4,background);
                for (int y = -12; y <= 10; y += 5) Stroke(c,Mint,1,(11,y),(11,y+2));
                Text(c,"€",-4,0,20,Lime,TextAlign.Center,true);
                break;
        }
        c.Restore();
    }

    internal static void Icon(IContext c, int tab, uint color)
    {
        c.SetStroke(new Color(color)); c.LineWidth = 2;
        c.LineCap = LineCap.Round; c.LineJoin = LineJoin.Round;
        switch (tab)
        {
            case 0:
                c.BeginPath(); c.RoundRect((-11,-8,22,16),3); c.Stroke();
                Stroke(c,color,2,(-10,-3),(10,-3)); Stroke(c,color,2,(-7,3),(-3,3));
                break;
            case 1:
                Stroke(c,color,2,(-10,1),(1,-10),(10,-10),(10,-1),(-1,10),(-10,1));
                Oval(c,5,-5,2,2,color);
                break;
            case 2:
                c.BeginPath(); c.RoundRect((-9,-3,18,13),2); c.Stroke();
                Stroke(c,color,2,(-10,1),(10,1)); Stroke(c,color,2,(0,10),(0,-3));
                Stroke(c,color,2,(0,-3),(-6,-6),(-5,-10),(-2,-9),(0,-3),(2,-9),(5,-10),(6,-6),(0,-3));
                break;
            case 3:
                c.BeginPath(); c.Arc((0,0),10,0,NFloat.Pi*2); c.Stroke();
                Stroke(c,color,2,(0,-6),(0,0),(5,3));
                break;
        }
    }
}
