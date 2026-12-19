using Xui.Apps.DemoApp.Pages.Gestures.Widgets;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;
using static Xui.Apps.DemoApp.Pages.Business.HousePage;

namespace Xui.Apps.DemoApp.Pages.Business;

internal sealed class Thermostat : ViewCollection
{
    private readonly Ruler ruler;
    public Thermostat(string name, NFloat initial, int min, int max, Action<NFloat> changed, Room[]? rooms = null)
    {
        ruler = new Ruler(min,max,changed,rooms) { Id = $"Home.{name}.1" };
        Set(initial);
        Tile Step(int sign) => new($"Home.{name}.{sign+1}",88,(c,w)=>
        {
            Oval(c,w/2,44,19,19,0x353B50FF);
            Text(c,sign<0 ? "−" : "+",w/2,43,24,Gold,TextAlign.Center,true);
        },()=>ruler.Step(sign),Gold);
        Add(Step(-1));
        Add(ruler);
        Add(Step(1));
    }

    internal void Set(NFloat value) => ruler.Set(value);

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        for (int i=0;i<3;i++) this[i].Measure((i==1 ? available.Width-112 : 56,88),context);
        return (available.Width,88);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        this[0].Arrange((rect.X,rect.Y,56,88),context);
        ruler.Arrange((rect.X+56,rect.Y,rect.Width-112,88),context);
        this[2].Arrange((rect.Right-56,rect.Y,56,88),context);
    }

    protected override void RenderCore(IContext c)
    {
        Box(c,Frame,18,Panel);
        base.RenderCore(c);
    }

    private sealed class Ruler(int min, int max, Action<NFloat> changed, Room[]? rooms = null) : TemperatureDial
    {
        protected override int Minimum => min;
        protected override int Maximum => max;
        protected override bool Elastic => true;
        private bool adjusting;
        private (NFloat low, NFloat high) Range()
        {
            if (rooms == null) return (Temperature, Temperature);
            var low = rooms[0].Temperature;
            var high = low;
            foreach (var room in rooms)
            {
                low = NFloat.Min(low,room.Temperature);
                high = NFloat.Max(high,room.Temperature);
            }
            return (low,high);
        }

        private NFloat Midpoint()
        {
            var (low,high) = Range();
            return NFloat.Round(low+high)/2;
        }

        internal void Step(int sign)
        {
            if (rooms == null) Set(Temperature+sign);
            else changed(NFloat.Clamp(Midpoint()+sign,min,max));
        }

        protected override void OnAdjustmentStarted()
        {
            if (rooms == null) return;
            adjusting = true;
            Set(Midpoint());
        }

        protected override void OnAdjustmentSettled(bool commit)
        {
            adjusting = false;
            if (rooms != null && commit) changed(Temperature);
        }

        protected override void OnTemperatureChanged()
        {
            if (rooms == null) changed(Temperature);
        }

        internal void Set(NFloat value) => ResetTemperature(value);
        protected override Size MeasureCore(Size available, IMeasureContext context) => available;
        protected override void RenderCore(IContext c)
        {
            c.Save();
            c.Translate(Frame.TopLeft);
            var mid = Frame.Width/2;
            var (low,high) = Range();
            bool overview = rooms != null && !adjusting;
            var center = overview ? (low+high)/2 : RulerPosition;
            var scale = NFloat.Min(32,(Frame.Width-24)/NFloat.Max(1,high-low));
            var label = overview && low != high ? $"{low:0.#}–{high:0.#}°C" : $"{(overview ? center : Temperature):0.#}°C";
            Text(c,label,mid,23,23,0xFFFFFFFF,TextAlign.Center,true);
            for (int tick=min*2; tick<=max*2; tick++)
            {
                var x = mid+(tick/2f-center)*scale;
                if (x<10 || x>Frame.Width-10) continue;
                bool major = tick%2==0;
                Stroke(c,major ? Gray : 0x666D85FF,2,(x,major ? 45 : 52),(x,60));
                if (tick%(scale<20 ? 8 : 4)==0) Text(c,(tick/2).ToString(),x,74,11,Gray,TextAlign.Center);
            }
            if (overview && low != high)
            {
                var span = (high-low)*scale/2;
                Stroke(c,Gold,3,(mid-span,53),(mid+span,53));
                foreach (var room in rooms!)
                {
                    var x = mid+(room.Temperature-center)*scale;
                    Oval(c,x,53,6,6,Panel);
                    Oval(c,x,53,4,4,Gold);
                }
            }
            else Stroke(c,Gold,3,(mid,40),(mid,63));
            c.Restore();
        }
    }
}
