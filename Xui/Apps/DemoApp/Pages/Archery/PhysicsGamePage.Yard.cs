using Xui.Core.Canvas;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.Archery;

public abstract partial class PhysicsGamePage
{
    private void DrawYard(IContext c, ForkliftYard yard)
    {
        Text(c,"Reset",339,23,12,0x39584FFF);
        Text(c,"Next job  →",397,23,12,0x39584FFF);
        Text(c,"FORKLIFT PRO   /   RAMP DELIVERY",16,25,16,0x24433EFF);
        Text(c,yard.Delivered ? "Delivery accepted. Ready for the next shift!" :
            yard.Lost ? "Load lost. Reset to try another run." :
            "Hold a pedal to drive. Drag the lever to lift or lower. Park in the bay.",16,48,13,0x39584FFF);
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
        // A sill separates the cab from the yard. The controls pivot against it.
        Rect(c,0,242,480,58,0x243937FF);
        Stroke(c,0,244,480,244,2,0x769082FF);
        Pedal(c,52,-1,yard.Direction < 0);
        Pedal(c,126,1,yard.Direction > 0);
        Text(c,"LIFT",369,275,11,0xDAE6D6FF);
        Stroke(c,422,252,422,290,8,0x152824FF);
        Disk(c,422,289,9,0x739185FF);
        Disk(c,422,289,5,0x263933FF);
        float knobY = 268 - 18 * yard.LiftInput;
        Stroke(c,422,289,414,knobY,5,0xB7C7B9FF);
        Disk(c,414,knobY+1,8,0x192E29FF);
        Disk(c,414,knobY,7,0xEDAF52FF);
        Disk(c,412,knobY-2,2,0xFFDC98FF);
        Text(c,"+",444,259,13,0xDAE6D6FF);
        Text(c,"−",444,291,13,0xDAE6D6FF);
    }

    private static void Pedal(IContext c, int x, int direction, bool pressed)
    {
        c.Save();
        c.Translate((x,283));
        c.Rotate(direction * .13f);
        Disk(c,0,0,7,0x142824FF);
        Stroke(c,0,0,0,-13,6,0x9EADA0FF);
        c.Translate((0,pressed ? -10 : -16));
        c.Scale((1,pressed ? .70f : 1));
        void Pad(float y, uint ink)
        {
            c.BeginPath();
            c.RoundRect((-16,y,32,28),6);
            c.SetFill(new Color(ink)); c.Fill();
        }
        Pad(-11,0x132421FF);
        Pad(-14,pressed ? 0xD29A48FFu : 0x8B9F91FFu);
        for (int rib=-8; rib<=8; rib+=4)
            Stroke(c,-10,rib,10,rib,2,0x344D43FF);
        c.Restore();
        Text(c,direction < 0 ? "REV" : "FWD",x-12,297,10,0xDAE6D6FF);
    }

    private int pedalId = -1, leverId = -1;
    private float leverGrabY;

    private bool HandleCabPointer(ref PointerEventRef e, ForkliftYard yard, float x, float y)
    {
        int id = e.PointerId;
        if (e.Type == PointerEventType.Down)
        {
            if (y is < 242 or > 300 || yard.Lost || yard.Delivered) return false;
            if (x is >= 17 and <= 161 && pedalId < 0)
            {
                pedalId = id;
                yard.Drive(x < 89 ? -1 : 1);
            }
            else if (x is >= 384 and <= 459 && leverId < 0)
            {
                leverId = id;
                leverGrabY = y;
            }
            else return false;
            CapturePointer(id, PointerGestures.Drag);
        }
        else if (id != pedalId && id != leverId) return false;
        else if (e.Type == PointerEventType.Move && id == leverId)
        {
            float delta = leverGrabY - y;
            yard.SetLift(MathF.Abs(delta) < 2 ? 0 : delta / 18);
        }
        else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            if (id == pedalId) { pedalId = -1; yard.Drive(0); }
            else { leverId = -1; yard.SetLift(0); }
            if (e.Type != PointerEventType.LostCapture) ReleasePointer(id);
        }
        InvalidateRender();
        RequestAnimationFrame();
        return true;
    }

    private void ReleaseCabControls()
    {
        int pedal = pedalId, lever = leverId;
        pedalId = leverId = -1;
        if (pedal >= 0) { game.Yard?.Drive(0); ReleasePointer(pedal); }
        if (lever >= 0) { game.Yard?.SetLift(0); ReleasePointer(lever); }
    }
}
