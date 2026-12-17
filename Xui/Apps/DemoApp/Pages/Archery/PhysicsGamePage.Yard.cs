using Xui.Core.Canvas;
using Xui.Core.UI.Input;

namespace Xui.Apps.DemoApp.Pages.Archery;

public abstract partial class PhysicsGamePage
{
    private void DrawYard(IContext c, ForkliftYard yard)
    {
        var job = yard.Job;
        DrawPennants(c,236,14,11);
        Text(c,"Reset",339,23,12,0x39584FFF);
        Text(c,yard.Shift == 7 ? "First job  →" : "Next job  →",397,23,12,0x39584FFF);
        Text(c,$"SHIFT {yard.Shift+1:00}/08   /   {job.Name.ToUpperInvariant()}",16,25,16,0x24433EFF);
        Text(c,completedStages == byte.MaxValue && yard.Delivered ? "Manifest complete. Eight deliveries signed for!" :
            yard.Delivered ? (yard.Shift == 7 ? "Mail delivered. The last train can roll!" : "Delivery accepted. Ready for the next shift!") :
            yard.Lost ? "Load lost. Reset to try another run." : job.Brief,16,48,13,0x39584FFF);
        BeginWorld(c,54);
        float centre = X((job.BayLeft + job.BayRight) / 2);
        float ground = Y(job.BayHeight);
        // A gantry and striped loading apron mark the same bay the simulation scores.
        if (job.Level == RangeLevel.LastTrain)
        {
            // The postal wagon straddles the gantry. Its bogies sit on the rail.
            Stroke(c,centre-116,ground-1,centre+80,ground-1,3,0x405955FF);
            Rect(c,centre-110,ground-68,137,55,0x934E42FF);
            Rect(c,centre-114,ground-72,143,6,0x354A48FF);
            for (int i=0;i<2;i++)
            {
                Rect(c,centre-101+i*23,ground-59,17,14,0xBDD2C6FF);
                Disk(c,centre-94+i*23,ground-8,7,0x394E4AFF);
            }
            Text(c,"POST",centre-99,ground-22,13,0xFAE6B9FF);
        }
        else if (job.Level == RangeLevel.Ferry)
        {
            Rect(c,centre+24,ground-57,70,26,0xECE2C7FF);
            Rect(c,centre+62,ground-81,12,24,0x995E48FF);
            for (int i=0;i<4;i++) Disk(c,centre+37+i*12,ground-44,3,0x426E71FF);
            c.BeginPath(); c.MoveTo((centre+14,ground-29)); c.LineTo((centre+114,ground-29));
            c.LineTo((centre+95,ground-7)); c.LineTo((centre+28,ground-7)); c.ClosePath();
            c.SetFill(new Color(0x446B6AFF)); c.Fill();
        }
        else if (job.Level is RangeLevel.Foundry or RangeLevel.Glassworks)
        {
            for (int i=0;i<2;i++)
            {
                float chimney = job.Reverse ? centre+54+i*19 : centre-81+i*19;
                Rect(c,chimney,ground-114-i*16,11,101+i*16,0x947D6AFF);
                Rect(c,chimney-2,ground-116-i*16,15,5,0x6E6860FF);
            }
        }
        Rect(c,centre-45,ground-81,90,81,0x70938AFF);
        Rect(c,centre-38,ground-71,76,71,0x304C4AFF);
        for (int y=14; y<70; y+=8) Stroke(c,centre-37,ground-y,centre+37,ground-y,1,0x506D65FF);
        Rect(c,centre-45,ground-99,90,18,0x284943FF);
        Text(c,job.Dock,centre-38,ground-86,11,0xFFF3D6FF);
        for (int i=0; i<3; i++)
        {
            float x = job.Reverse ? 310+i*32 : 24+i*32;
            Rect(c,x,201-i%2*13,29,41+i%2*13,0x93ABA0FF);
            for (int rib=4;rib<28;rib+=6) Stroke(c,x+rib,204-i%2*13,x+rib,240,1,0x789688FF);
        }
        c.BeginPath(); c.MoveTo((X(job.RampStart),Y(0))); c.LineTo((X(job.RampEnd),Y(job.Rise)));
        c.LineTo((X(23),Y(job.Rise))); c.LineTo((X(23),Y(0))); c.ClosePath();
        c.SetFill(new Color(0x596C63FF)); c.Fill();
        float left = X(job.BayLeft), right = X(job.BayRight);
        Stroke(c,left,ground-2,right,ground-2,4,0xF5C561FF);
        for (float mark=left+2;mark<right-3;mark+=9)
            Stroke(c,mark,ground-1,mark+3,ground-4,2,0x624E39FF);
        if (job.NeedsScan)
        {
            float gate = X(job.ScannerX), baseY = Y(job.Rise / 2);
            Stroke(c,gate-14,baseY,gate-14,baseY-69,4,0x405955FF);
            Stroke(c,gate-14,baseY-69,gate+13,baseY-69,4,0x405955FF);
            uint lamp = yard.Scanned ? 0x38795FFF : 0xC07637FF;
            for (int i=0; i<5; i++) Stroke(c,gate,baseY-63+i*8,gate,baseY-60+i*8,2,lamp);
            Text(c,yard.Scanned ? "SEALED" : "SCAN",gate-15,baseY-77,10,lamp);
        }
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
        Rect(c,-8,-8,16,16,job.Paint);
        switch (job.Level)
        {
            case RangeLevel.LastTrain:
                Stroke(c,-8,-6,0,1,1.5f,0xFFF0CFFF);
                Stroke(c,0,1,8,-6,1.5f,0xFFF0CFFF);
                break;
            case RangeLevel.ColdStore:
                for (int i=0;i<3;i++)
                {
                    Stroke(c,0,-6,0,6,1.5f,0xE2F8ECFF);
                    c.Rotate(MathF.PI/3);
                }
                break;
            case RangeLevel.PrintWorks:
                Disk(c,0,0,7,0xEFE2C8FF);
                Disk(c,0,0,3,0x766550FF);
                break;
            case RangeLevel.Glassworks:
                Stroke(c,-5,2,1,-5,2,0xDBF5F3FF);
                Stroke(c,-1,5,4,-1,1,0xDBF5F3FF);
                break;
            default:
                Stroke(c,-7,7,7,-7,3,0x805939FF);
                break;
        }
        c.Restore();
        c.Restore();
        // A sill separates the cab from the yard. The controls pivot against it.
        Rect(c,0,242,480,58,0x243937FF);
        Stroke(c,0,244,480,244,2,0x769082FF);
        Pedal(c,52,-1,yard.Direction < 0);
        Pedal(c,126,1,yard.Direction > 0);
        Text(c,job.HighShelf ? "HIGH RACK" : "GROUND BAY",190,270,11,0xDAE6D6FF);
        Text(c,job.Reverse ? "←  DISPATCH" : "RECEIVING  →",190,287,11,0xEDAF52FF);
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
        Text(c,direction < 0 ? "REV" : "FWD",x-12,292,10,0xDAE6D6FF);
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
