using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Mobile.Navigation;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;
using static Xui.Apps.DemoApp.Pages.Business.HousePage;

namespace Xui.Apps.DemoApp.Pages.Business;

internal sealed class Dashboard : ShopPage
{
    private readonly House house;
    private const uint Mint=0x75DECAFF, Blue=0x93AEFFFF, Pink=0xEC9EBDFF;

    internal Dashboard(House house) : base("Home",Night,Panel,White,Gray,Gold,Night)
    {
        this.house=house;
        ShowRoot(Overview);
    }

    private void OpenRoom(int index)
    {
        house.Selected=index;
        TabView Rooms(Action? back)
        {
            const int height = 66;
            var footer = new Strip(height,0);
            var pages = new HousePage[house.Rooms.Length];
            for (int i=0; i<pages.Length; i++) pages[i]=new HousePage(house,i,back);
            var tabs = new TabView(pages.Length,i=>pages[i],footer) { MaximumWidth=500 };
            for (int i=0; i<pages.Length; i++)
            {
                int room = i;
                footer.Add(new Tile($"Home.Room.{room}",height,(c,w)=>
                {
                    bool selected = tabs.SelectedIndex==room;
                    uint color = selected ? Gold : Gray;
                    Box(c,(0,0,w,height),0,Panel);
                    var focus = NFloat.Max(0,1-NFloat.Abs(tabs.PagePosition-room));
                    if (focus>0) Box(c,((w-44*focus)/2,0,44*focus,3),1,Gold);
                    c.Save();
                    c.Translate((w/2,24));
                    RoomIcon(c,room,color);
                    c.Restore();
                    Text(c,house.Rooms[room].Name,w/2,49,13,color,TextAlign.Center,selected);
                },()=>tabs.SelectTab(room),Gold));
            }
            tabs.SelectionChanged += i=>house.Selected=i;
            tabs.SelectTab(index,false);
            return tabs;
        }
        if (this.TryFindParent<MobileNavigation>(out var navigation))
            navigation.PushExamplePage(new SmartHome(house,Rooms(null)));
        else PushPage(()=>
        {
            Clear();
            Add(Rooms(PopPage));
            Invalidate();
        });
    }

    private static void RoomIcon(IContext c,int room,uint color)
    {
        switch (room)
        {
            case 0: // Sofa
                Stroke(c,color,2,(-10,-2),(-10,-8),(10,-8),(10,-2));
                Stroke(c,color,2,(-13,6),(-13,-2),(-8,-2),(-8,2),(8,2),(8,-2),(13,-2),(13,6),(-13,6));
                Stroke(c,color,2,(-10,6),(-10,9));
                Stroke(c,color,2,(10,6),(10,9));
                break;
            case 1: // Bed
                Stroke(c,color,2,(-13,8),(-13,-9));
                Stroke(c,color,2,(-13,4),(13,4),(13,8));
                Stroke(c,color,2,(-13,0),(13,0),(13,-5),(-2,-5),(-2,0));
                Oval(c,-8,-4,2.5f,2.5f,color);
                break;
            default: // Monitor
                Box(c,(-12,-10,24,16),3,color);
                Box(c,(-10,-8,20,12),1,Panel);
                Stroke(c,color,2,(0,6),(0,10));
                Stroke(c,color,2,(-6,10),(6,10));
                break;
        }
    }

    private void Overview()
    {
        Start("My home","WILLOW HOUSE    /    20:45");
        Row(140,Power);
        if (house.Locked)
            Primary("Unlock","Unlock home",()=>{ house.Locked=false; Overview(); });
        else
        {
            var safety = new VerticalStack { Margin=(6,0,6,0) };
            Control(safety);
            void LockPrompt()
            {
                safety.Clear();
                safety.Add(new Tile("Home.Lock",52,(c,w)=>
                {
                    Box(c,(0,0,w,52),16,Gold);
                    var x = w/2-91;
                    c.BeginPath();
                    c.Arc((x,24),6,NFloat.Pi,2*NFloat.Pi);
                    c.SetStroke(new Color(Night));
                    c.LineWidth=2;
                    c.Stroke();
                    Box(c,(x-9,23,18,14),4,Night);
                    Oval(c,x,29,2,2,Gold);
                    Stroke(c,Gold,2,(x,29),(x,32));
                    Text(c,"Switch off and lock",w/2+14,26,16,Night,TextAlign.Center,true);
                },()=>Ask(safety,"Switch off, lower blinds and lock?","",LockPrompt,
                    ()=>{ house.Lock(); Overview(); }),Night) { Margin=(18,0,18,0), CornerRadius=16 });
                Invalidate();
            }
            LockPrompt();
            Group("Mode",2,60,(c,w,i)=>
            {
                Box(c,(0,0,w,60),15,Panel);
                Text(c,i==0 ? "Daily" : "Night",w/2,20,16,White,TextAlign.Center,true);
                Text(c,i==0 ? "Lights off · Blinds up" : "Lights on · Blinds down",w/2,42,w<150 ? 11 : 12,Gray,TextAlign.Center);
            },i=>
            {
                foreach (var room in house.Rooms) room.SetNight(i==1);
                InvalidateRender();
            },margin:(10,0,0,0));
        }

        Heading("Rooms",house.Locked ? "Locked" : "Room controls");
        for (int i=0;i<house.Rooms.Length;i++)
        {
            int index=i;
            var room=house.Rooms[i];
            void Summary(IContext c,NFloat w)
            {
                Box(c,(0,0,w,64),16,Panel);
                var color=room.Powered ? room.Color : Gray;
                Oval(c,29,32,20,20,room.Powered ? (color&0xFFFFFF00u)|0x30u : Night);
                Oval(c,29,29,8,8,color);
                Stroke(c,color,3,(26,40),(32,40));
                Text(c,room.Name,60,21,16,White,bold:true);
                var light=room.Powered ? $"Lights {room.Brightness}%" : "Lights off";
                Text(c,$"{light}  ·  Blinds {room.Open}%",60,44,12,Gray);
                if (!house.Locked)
                {
                    Text(c,$"{room.Temperature:0.#}°",w-36,22,16,Gold,TextAlign.Right,true);
                    Text(c,"›",w-17,31,23,Gray,TextAlign.Center,true);
                }
            }
            if (house.Locked) Row(72,Summary);
            else Tap("Room."+index,64,Summary,()=>OpenRoom(index),margin:(0,0,8,0),radius:16);
        }
        if (house.Locked) return;
        Heading("All rooms","Temperature");
        var climate = new VerticalStack();
        Control(climate);
        void ShowRuler()
        {
            climate.Clear();
            climate.Add(new Thermostat("All",house.Rooms[0].Temperature,16,30,Propose,house.Rooms));
            Invalidate();
        }

        void Propose(NFloat target)
        {
            void Apply()
            {
                foreach (var room in house.Rooms) room.Temperature=target;
                InvalidateRender();
            }
            if (house.Rooms.All(r=>r.Temperature==house.Rooms[0].Temperature)) Apply();
            else Ask(climate,$"Set all rooms to {target:0.#}°C?","All.",ShowRuler,()=>{ Apply(); ShowRuler(); });
        }
        ShowRuler();
        Heading("Appliances");
        Tap("Vacuum",64,(c,w)=>
        {
            Box(c,(0,0,w,64),16,Panel);
            Oval(c,30,32,19,19,house.Vacuum ? Mint : Gray);
            Oval(c,30,32,16,16,Night);
            Oval(c,30,27,6,6,house.Vacuum ? Mint : Gray);
            Text(c,"Robot vacuum",60,22,15,White,bold:true);
            Text(c,house.Vacuum ? "Cleaning · 45 W" : "Docked",60,43,12,Gray);
            Box(c,(w-86,14,72,36),18,house.Vacuum ? Mint : Gold);
            Text(c,house.Vacuum ? "Stop" : "Run",w-50,32,14,Night,TextAlign.Center,true);
        },()=>{ house.Vacuum=!house.Vacuum; InvalidateRender(); },radius:16);
        Heading("Boiler","Water temperature");
        Control(new Thermostat("Water",house.Water,35,75,v=>{ house.Water=v; InvalidateRender(); }));
    }

    // Both the resting control and its confirmation occupy 88 points.
    private void Ask(VerticalStack slot,string question,string prefix,Action no,Action yes)
    {
        slot.Clear();
        var prompt = new Prompt();
        prompt.Add(new Drawing(40,(c,w)=>Text(c,question,w/2,19,w<310 ? 14 : 16,White,TextAlign.Center,true)));
        var actions = new Strip(48,8);
        Tile Answer(string id,string label,uint fill,uint ink,Action click) =>
            new("Home."+prefix+id,48,(c,w)=>
            {
                Box(c,(0,0,w,48),14,fill);
                Text(c,label,w/2,24,16,ink,TextAlign.Center,true);
            },click,ink);
        actions.Add(Answer("Cancel","No",Panel,White,no));
        actions.Add(Answer("Confirm","Yes",Gold,Night,yes));
        prompt.Add(actions);
        slot.Add(prompt);
        Invalidate();
    }

    private sealed class Prompt : VerticalStack
    {
        private NFloat progress;
        protected override void OnActivate()
        {
            base.OnActivate();
            RequestAnimationFrame();
        }
        protected override void AnimateCore(TimeSpan previous,TimeSpan current)
        {
            base.AnimateCore(previous,current);
            progress=NFloat.Clamp(progress+(NFloat)(current-previous).TotalSeconds*6,0,1);
            InvalidateRender();
            if (progress<1) RequestAnimationFrame();
        }
        protected override void RenderCore(IContext c)
        {
            c.Save();
            c.GlobalAlpha=progress;
            c.Translate((0,(1-progress)*6));
            base.RenderCore(c);
            c.Restore();
        }
    }

    private void Power(IContext c,NFloat w)
    {
        Box(c,(0,0,w,130),20,Panel);
        int total=house.Watts;
        Text(c,$"{total} W",16,29,29,White,bold:true);
        Text(c,house.Locked ? "Locked" : "Estimated power",w-16,29,13,Mint,TextAlign.Right,true);
        Box(c,(16,54,w-32,8),4,Night);
        NFloat x=16;
        void Load(string name,int watts,uint color,NFloat left,int y)
        {
            if (watts>0)
            {
                var width=(w-32)*watts/total;
                Box(c,(x,54,width,8),NFloat.Min(3,width/2),color);
                x+=width;
            }
            Oval(c,left,y,4,4,color);
            Text(c,$"{name}  {watts} W",left+11,y,w<310 ? 11 : 12,Gray);
        }
        Load("Heating",house.Heating,Gold,20,85);
        Load("Boiler",house.Boiler,Blue,w/2+6,85);
        Load("Lights",house.Lighting,Mint,20,108);
        Load("Vacuum",house.Cleaning,Pink,w/2+6,108);
    }
}
