using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.Apps.DemoApp.Examples.DesignSystem;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Core.Abstract.Events;
using Xui.Apps.DemoApp.Desktop;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;

namespace Xui.Apps.DemoApp.Pages.Business;

public sealed class SmartHome : Example, IBusinessExample, IDesktopFullPage
{
    Color? IBusinessExample.Surface => new(HousePage.Night);
    Color? IBusinessExample.BottomSurface => Content is TabView ? new Color(HousePage.Panel) : null;
    Color? IBusinessExample.BackColor => Colors.White;

    private readonly House house;
    private Room Current => house.Rooms[house.Selected];
    public int Brightness => Current.Brightness;
    public int BlindsOpen => Current.Open;
    public int TargetTemperature => (int)NFloat.Round(Current.Temperature);
    public int Watts => house.Watts;
    public bool Locked => house.Locked;
    public bool VacuumRunning => house.Vacuum;

    public SmartHome() : this(new House()) { }
    private SmartHome(House house) : this(house,new Dashboard(house)) { }

    internal SmartHome(House house, View content)
    {
        this.house = house;
        Title = "Smart Home";
        Content = content;
    }
}

internal sealed class Room(string name, int temperature, int light, int blinds)
{
    internal readonly string Name = name;
    internal NFloat Temperature = temperature;
    internal int Open = blinds;
    internal readonly ColorWheelView.Selection Tint = new() { Brightness = light };
    private int lastOn = light;
    internal int Brightness
    {
        get => Tint.Brightness;
        set
        {
            Tint.Brightness = value;
            RememberBrightness();
        }
    }
    internal void RememberBrightness()
    {
        if (Brightness > 0) lastOn = Brightness;
    }

    internal bool Powered
    {
        get => Brightness > 0;
        set => Brightness = value ? lastOn : 0;
    }

    internal uint Color
    {
        get
        {
            var c = Tint.Color;
            return ((uint)(c.Red*255)<<24) | ((uint)(c.Green*255)<<16) | ((uint)(c.Blue*255)<<8) | 255;
        }
    }

    internal void SetNight(bool night)
    {
        Powered = night;
        Open = night ? 0 : 100;
    }
}

internal sealed class House
{
    internal readonly Room[] Rooms = [new("Lounge",22,80,70),new("Bedroom",19,30,10),new("Study",21,100,100)];
    internal int Selected;
    internal bool Locked, Vacuum;
    internal NFloat Water = 55;
    // Simulated demand relative to ambient room and tank temperatures.
    internal int Heating => Locked ? 0 : Rooms.Sum(r => (int)NFloat.Max(0,(r.Temperature-18)*65));
    internal int Lighting => Rooms.Sum(r => (r.Brightness*18+50)/100);
    internal int Boiler => Locked ? 0 : (int)(Water-35)*32;
    internal int Cleaning => Vacuum ? 45 : 0;
    internal int Watts => Heating + Lighting + Boiler + Cleaning;

    internal void Lock()
    {
        Locked = true;
        Vacuum = false;
        foreach (var room in Rooms)
        {
            room.Powered = false;
            room.Open = 0;
        }
    }
}

internal sealed class HousePage : ShopPage
{
    internal const uint Night=0x10131FFF, Panel=0x222737FF, Gold=0xFFC573FF, Gray=0xB9BFD3FF;
    private readonly Room Current;
    private readonly int index;
    private NFloat glow, opening;
    private int Brightness => Current.Brightness;
    internal HousePage(House house, int index, Action? back) : base("Home",Night,Panel,White,Gray,Gold,Night)
    {
        this.index = index;
        Current = house.Rooms[index];
        glow = Brightness;
        opening = Current.Open;
        Start(Current.Name,"WILLOW HOUSE    /    ROOM CONTROLS",back);
        Row(188,Scene);
        var thermostat = new Thermostat("Climate",Current.Temperature,16,30,v=>Current.Temperature=v);
        Heading("Quick scenes","This room");
        Group("Scene",3,48,(c,w,i)=>
        {
            Box(c,(0,0,w,48),16,Panel);
            Text(c,i switch { 0=>"Reading",1=>"Movie",_=>"Sleep" },w/2,24,14,Gold,TextAlign.Center,true);
        },i=>
        {
            (Current.Brightness,Current.Open,Current.Temperature)=i switch { 0=>(100,60,22),1=>(20,0,21),_=>(30,0,18) };
            Current.Powered=i!=2;
            thermostat.Set(Current.Temperature);
            UpdateRoom();
        }, margin: (0,0,7,0), radius: 16);
        Group("Mode",2,48,(c,w,i)=>
        {
            Box(c,(0,0,w,48),16,Panel);
            Text(c,i==0 ? "Daily" : "Night",w/2,24,14,Gold,TextAlign.Center,true);
        },i=>{ Current.SetNight(i==1); UpdateRoom(); },radius:16);
        Heading("Temperature");
        Control(thermostat);
        Tap("Lamp",54,(c,w)=>
        {
            Text(c,"Lights",0,26,18,White,bold:true);
            Box(c,(w-54,10,54,32),16,Current.Powered ? Gold : Panel);
            Oval(c,w-(Current.Powered ? 16 : 38),26,12,12,Current.Powered ? Night : White);
        },()=>{ Current.Powered=!Current.Powered; UpdateRoom(); });
        Control(new Level("Light","Brightness",()=>Brightness,v=>
        {
            Current.Brightness=v;
            UpdateRoom();
        }));
        Control(new Level("Blinds","Blinds open",()=>Current.Open,v=>{ Current.Open=v; UpdateRoom(); }));
        Row(42,(c,w)=>
        {
            Text(c,"Light tint",0,21,17,White,bold:true);
            Oval(c,w-16,21,12,12,Current.Color);
        });
        Control(new ColorWheelView
        {
            Id="Home.Wheel", Local=Current.Tint,
            Changed=()=>
            {
                Current.RememberBrightness();
                UpdateRoom();
            }
        });
    }

    private void UpdateRoom()
    {
        InvalidateRender();
        RequestAnimationFrame();
    }
    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        base.AnimateCore(previous,current);
        if (glow==Brightness && opening==Current.Open) return;
        var step=(NFloat)Math.Max(0,(current-previous).TotalSeconds)*260;
        glow+=NFloat.Clamp(Brightness-glow,-step,step);
        opening+=NFloat.Clamp(Current.Open-opening,-step,step);
        InvalidateRender();
        if (glow!=Brightness || opening!=Current.Open) RequestAnimationFrame();
    }

    private void Scene(IContext c, NFloat w)
    {
        c.Save();
        c.BeginPath(); c.RoundRect((0,10,w,168),20); c.Clip();
        c.Translate((0,10));
        Box(c,(0,0,w,168),0,0x282639FF);
        var tint=Current.Color & 0xFFFFFF00u;
        Box(c,(0,0,w,168),0,tint+(uint)(glow*.85f));
        Box(c,(0,134,w,36),0,0x171929FF);
        NFloat x=w-128;
        Box(c,(x,14,106,96),5,0x6868A8FF);
        Oval(c,x+74,37,11,11,0xFFF4C7FF);
        for (int i=0;i<8;i++)
        {
            int y=50+i*17%32;
            Box(c,(x+i*13,y,14,110-y),1,0x353853FF);
            if (i%2==0) Box(c,(x+i*13+3,y+5,4,6),0,Gold);
        }
        Box(c,(x+50,14,5,96),1,Night);
        for (int i=0;i<10;i++)
            Box(c,(x-2,14+i*(100-opening)*.09f,110,8),2,0x49465AFF);
        for (int i=3;i>0;i--) Oval(c,47,63,29+i*18,34+i*18,tint+(uint)(glow*.35f));
        Stroke(c,Night,3,(47,0),(47,35));
        Oval(c,47,56,10,10,glow>0 ? White : Gray);
        Box(c,(23,33,48,25),11,glow>0 ? Current.Color : Panel);
        Oval(c,w/2,147,w*.38f,13,0x464050FF);
        c.Translate((w/2,0));
        if (index==2)
        {
            Box(c,(-84,104,168,9),3,0xC48460FF);
            foreach (int side in new[]{-1,1}) Box(c,(side*72,111,6,36),2,InkWood);
            Box(c,(-38,62,76,45),4,Night); Box(c,(-34,66,68,36),2,0x719AC8FF);
            Box(c,(-24,74,44,4),2,White); Box(c,(-24,84,29,4),2,Gray);
        }
        else
        {
            bool bed=index==1;
            foreach (int leg in new[]{-86,80}) Box(c,(leg,131,7,17),2,InkWood);
            Box(c,(-98,80,196,58),12,bed ? InkWood : 0x276263FF);
            foreach (int left in new[]{-80,4}) Box(c,(left,87,76,32),10,bed ? White : 0x458983FF);
            Box(c,(-101,111,202,26),10,bed ? 0x787EB2FFu : 0x377977FF);
            if (!bed)
            {
                foreach (int left in new[]{-104,81}) Box(c,(left,97,23,41),9,0x245654FF);
                c.Translate((-56,104)); c.Rotate(.22f); Box(c,(-14,-14,28,28),6,Gold);
            }
        }
        c.Restore();
    }
    private const uint InkWood=0x633F38FF;

    private sealed class Level : View
    {
        private readonly string label;
        private readonly Func<int> read;
        private readonly Action<int> write;
        private Point origin;
        private int pointer=-1;
        private bool dragging;

        internal Level(string name,string label,Func<int> read,Action<int> write)
        {
            Id="Home."+name;
            this.label=label;
            this.read=read;
            this.write=write;
        }
        public override bool Focusable => true;
        protected override void OnFocus() => InvalidateRender();
        protected override void OnBlur() => InvalidateRender();
        public override void OnKeyDown(ref KeyEventRef e)
        {
            if (e.Key is VirtualKey.Left or VirtualKey.Right)
            {
                write(Math.Clamp(read()+(e.Key==VirtualKey.Left ? -5 : 5),0,100));
                e.Handled=true;
            }
        }

        public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
        {
            if (phase==EventPhase.Tunnel && e.Type==PointerEventType.Down)
                e.PushPotentialGesture(this,PointerGestures.DragHorizontalTentative);
            if (phase!=EventPhase.Bubble) return;
            var pos=e.State.Position;
            if (e.Type==PointerEventType.Down && pointer==-1)
            {
                pointer=e.PointerId;
                origin=pos;
                CapturePointer(pointer,PointerGestures.DragHorizontalTentative);
                return;
            }
            if (pointer!=e.PointerId) return;
            if (e.Type is PointerEventType.Move or PointerEventType.Up)
            {
                if (!dragging)
                {
                    if (e.Type==PointerEventType.Move && NFloat.Abs(pos.Y-origin.Y)>NFloat.Abs(pos.X-origin.X)) return;
                    if (e.Type==PointerEventType.Move)
                    {
                        if (NFloat.Abs(pos.X-origin.X)<6) return;
                        dragging=true;
                        CapturePointer(pointer,PointerGestures.Drag);
                    }
                }
                write(Math.Clamp((int)NFloat.Round((pos.X-Frame.X-20)*100/(Frame.Width-40)),0,100));
            }
            if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
            {
                pointer=-1;
                if (e.Type!=PointerEventType.LostCapture) ReleasePointer(e.PointerId);
                dragging=false;
            }
        }

        protected override Size MeasureCore(Size available, IMeasureContext context) => (available.Width,78);
        protected override void RenderCore(IContext c)
        {
            var w=Frame.Width;
            c.Save(); c.Translate(Frame.TopLeft);
            Box(c,(0,0,w,70),16,Panel);
            Text(c,label,16,19,14,White,bold:true);
            Text(c,read()+"%",w-16,19,14,Gold,TextAlign.Right,true);
            var length=(w-40)*read()/100;
            Stroke(c,0x44495CFF,7,(20,47),(w-20,47));
            Stroke(c,Gold,7,(20,47),(20+length,47));
            if (IsFocused) Oval(c,20+length,47,14,14,Gold);
            Oval(c,20+length,47,10,10,White);
            c.Restore();
        }
    }
}
