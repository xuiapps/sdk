using Xui.Core.Canvas;

namespace Xui.Apps.DemoApp.Pages.Archery;

public abstract partial class PhysicsGamePage
{
    private void DrawYard(IContext c, ForkliftYard yard)
    {
        Text(c,"FORKLIFT PRO   /   RAMP DELIVERY",16,25,16,0x24433EFF);
        Text(c,yard.Delivered ? "Delivery accepted. Ready for the next shift!" :
            yard.Lost ? "Load lost. Reset to try another run." :
            "Raise the load. Drive up the ramp. Stop and lower in the bay.",16,48,13,0x39584FFF);
        BeginWorld(c,54);
        Rect(c,333,135,90,81,0x70938AFF);
        Rect(c,340,145,76,71,0x304C4AFF);
        for (int y=151; y<214; y+=8) Stroke(c,341,y,415,y,1,0x506D65FF);
        Text(c,"RECEIVING",344,132,12,0x284943FF);
        c.BeginPath(); c.MoveTo((X(8),Y(0))); c.LineTo((X(14),Y(1.2f)));
        c.LineTo((X(23),Y(1.2f))); c.LineTo((X(23),Y(0))); c.ClosePath();
        c.SetFill(new Color(0x596C63FF)); c.Fill();
        Stroke(c,X(17),Y(1.2f),X(21),Y(1.2f),3,0xF5C561FF);
        Transform(c,yard.Truck);
        Rect(c,-26,-8,50,16,0xD39738FF);
        Rect(c,-25,-14,16,10,0xCE8032FF);
        Stroke(c,-9,-9,-9,-33,3,0x284943FF);
        Stroke(c,13,-8,10,-33,3,0x284943FF);
        Rect(c,-14,-36,30,4,0x284943FF);
        Rect(c,22,-36,4,51,0x314C49FF);
        c.Restore();
        foreach (var wheel in yard.Wheels)
        {
            Transform(c,wheel);
            Disk(c,0,0,9,0x293F3CFF); Disk(c,0,0,4,0xA4B5A7FF);
            Stroke(c,-3,0,3,0,1.5f,0x293F3CFF);
            c.Restore();
        }
        Transform(c,yard.Fork); Rect(c,-17,-2,34,4,0x435855FF); c.Restore();
        Transform(c,yard.Load);
        Rect(c,-10,-10,20,20,0x9D623CFF);
        Rect(c,-8,-8,16,16,0xD69D60FF);
        Stroke(c,-7,7,7,-7,3,0x9D623CFF);
        c.Restore();
        c.Restore();
        void Button(int x,int width,string label,bool active=false)
        {
            Rect(c,x,254,width,36,active ? 0xAD6834FFu : 0x41665EFFu);
            Text(c,label,x+7,277,12,0xFFF5DBFF);
        }
        Button(10,58,"Reverse",yard.Direction < 0);
        Button(70,58,"Stop",yard.Direction == 0);
        Button(130,58,"Drive",yard.Direction > 0);
        Button(190,64,yard.Raised ? "Lower" : "Raise");
        Button(256,68,"Reset");
        Button(334,134,"Signal Works  →");
    }
}
