using Xui.Apps.DemoApp.Desktop;
using Xui.Core.UI;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;

namespace Xui.Apps.DemoApp.Pages.Business;

public sealed class Reservations : Example, IBusinessExample, IDesktopFullPage
{
    Color? IBusinessExample.Surface => new(DiningPage.Paper);
    Color? IBusinessExample.BackColor => new(DiningPage.Ink);
    internal const string Name = "Hotel à la carte reservation";

    public Reservations() : this(new DiningPage()) { }

    internal Reservations(DiningPage page)
    {
        Title = Name;
        Content = page;
    }
}

internal sealed partial class DiningPage : ShopPage
{
    internal const uint Paper = 0xFFF8EEFF;
    internal const uint Ink=0x422820FF, Clay=0xAB3F22FF, Muted=0x80594BFF, Sand=0xF5E4D1FF;
    private sealed record Option(string Main, string Dessert, int Price);
    private sealed record Dinner(Option A, Option B);
    private sealed record Place(string Name, string Area, uint Cover, Dinner[] Menu);
    private static readonly Place[] Places =
    [
        new("Luna","Italian  ·  Pool terrace",0x733727FF,
        [
            new(new("Basil margherita","Lemon panna cotta",20), new("Porcini risotto","Tiramisu",24)),
            new(new("Pesto gnocchi","Peach gelato",21), new("Sea bass al limone","Ricotta cannoli",28)),
            new(new("Truffle ravioli","Pistachio gelato",25), new("Veal saltimbocca","Berry panna cotta",29))
        ]),
        new("Nori","Japanese  ·  Level 8",0x174B45FF,
        [
            new(new("Salmon maki","Matcha mochi",23), new("Chicken yakitori","Yuzu sorbet",22)),
            new(new("Prawn tempura","Sesame pudding",25), new("Miso aubergine","Mango mochi",20)),
            new(new("Tuna nigiri","Matcha roll",27), new("Teriyaki salmon","Ginger ice cream",26))
        ]),
        new("Soleil","French  ·  Garden wing",0xA95422FF,
        [
            new(new("Garden salad","Pear tart",20), new("Duck confit","Crème brûlée",28)),
            new(new("Trout amandine","Lemon tart",26), new("Ratatouille","Chocolate mousse",21)),
            new(new("Steak frites","Profiteroles",29), new("Leek quiche","Apple tarte tatin",22))
        ])
    ];
    private static readonly string[] Days=["Today","Tomorrow","Saturday"];
    private static readonly string[] Times=["18:00","19:30","21:00"];
    private int venue,day,time=1,party,table=-1;
    private Place PlaceInfo => Places[venue];
    private readonly DiningPage hotel;
    private sealed record Booking(int Venue, int Day, int Time, int Party, int Table);
    private readonly Booking?[] reservations = new Booking?[Days.Length];

    internal DiningPage() : base("Dining",Paper,White,Ink,Muted,Clay,White)
    {
        hotel = this;
        ShowRoot(Discover);
    }

    private DiningPage(DiningPage source) : base("Dining",Paper,White,Ink,Muted,Clay,White)
    {
        hotel = source.hotel;
        venue = source.venue;
        day = source.day;
        time = source.time;
        party = source.party;
        table = source.table;
    }

    private void Open(Action<DiningPage> build, int replaceCount = 0)
    {
        if (this.TryFindParent<MobileNavigation>(out var navigation))
        {
            var step = new DiningPage(this);
            build(step);
            navigation.Push(new MobileExamplePage<Reservations>(new Reservations(step)), replaceCount);
        }
        else if (replaceCount == 0) PushPage(() => build(this));
        else
        {
            ShowRoot(Discover);
            PushPage(() => build(this));
        }
    }

    private void Discover()
    {
        Start("À la carte dining","HOTEL SOLANA    /    THURSDAY");
        for (int i=0;i<Places.Length;i++)
        {
            int index=i;
            Tap("Place."+i,136,(c,w)=>Cover(c,w,index,compact:true),()=>Open(step => { step.venue=index; step.Menu(); }), margin: (0,0,10,0), radius: 22);
        }

        if (reservations.All(b => b == null)) return;
        Heading("My reservations");
        foreach (var booking in reservations)
        {
            if (booking == null) continue;
            Tap("Reservation."+booking.Day,66,(c,w)=>
            {
                Box(c,(0,0,w,66),14,White);
                Text(c,Places[booking.Venue].Name,14,20,16,Ink,bold:true);
                Text(c,$"{Days[booking.Day]} at {Times[booking.Time]}",w-35,20,13,Clay,TextAlign.Right,true);
                Text(c,$"Table {booking.Table+1}  ·  {Guests(booking)}",14,44,13,Muted);
                Text(c,"›",w-17,32,22,Clay,TextAlign.Center,true);
            },()=>Open(step=>step.Receipt(booking)),margin:(0,0,8,0));
        }
    }

    private static void Cover(IContext c, NFloat w, int index, string badge = "Menu    ›", bool compact = false)
    {
        var p=Places[index];
        int height = compact ? 136 : 168;
        c.Save();
        c.BeginPath(); c.RoundRect((0,0,w,height),22); c.Clip();
        Box(c,(0,0,w,height),22,p.Cover);
        Text(c,p.Name,18,compact ? 30 : 40,compact ? 25 : 28,White,bold:true);
        Text(c,p.Area,18,compact ? 57 : 74,13,Sand);
        Box(c,(18,height-59,110,35),18,Sand);
        Text(c,badge,73,height-42,14,Ink,TextAlign.Center,true);
        c.Translate((w-65,height/2));
        if (compact) c.Scale((.8f,.8f));
        if (w<320) c.Scale((.8f,.8f));
        Oval(c,3,7,82,82,0x00000030);
        Oval(c,0,0,80,80,Sand); Oval(c,0,0,69,69,White);
        if (index==0)
        {
            Oval(c,0,0,62,62,0xEAA957FF); Oval(c,0,0,53,53,0xDE4928FF);
            for (int i=0;i<7;i++)
            {
                c.Rotate(.898f);
                Oval(c,0,-36,12,13,0xFFF2C7FF);
                Oval(c,11,-22,5,11,0x387039FF,.6f);
                Stroke(c,0xAE5029FF,2,(0,0),(-26,-55));
            }
        }
        else if (index==1)
        {
            for (int i=0;i<7;i++)
            {
                c.Rotate(NFloat.Pi/3);
                int y=i==6 ? 0 : -41;
                Oval(c,0,y,19,19,0x122F29FF); Oval(c,0,y,16,16,Sand);
                Box(c,(-9,y-9,15,16),5,0xFA8263FF); Oval(c,7,y+3,4,7,0x92AC46FF);
            }
        }
        else
        {
            for (int i=0;i<19;i++)
            {
                c.Rotate(2.4f);
                Oval(c,0,-36,14,25,i%2==0 ? 0x699632FFu : 0x245943FF,.35f);
                Oval(c,4,-21-i%4*8,8,7,i%3==0 ? 0xFFBB33FF : 0xDF5028FF);
                Box(c,(-6,-34,10,9),2,Sand);
            }
        }
        c.Restore();
    }

    private void Menu()
    {
        var p=PlaceInfo;
        Start(p.Name,p.Area,this == hotel ? PopPage : null);
        Row(183,(c,w)=>Cover(c,w,venue,"Dinner"));
        for (int i=0; i<Days.Length; i++)
        {
            string label = Days[i];
            var dinner = p.Menu[i];
            Row(120,(c,w)=>
            {
                Text(c,label,1,18,17,Ink,bold:true);
                var width = (w-8)/2;
                void Card(NFloat x, string title, Option option)
                {
                    Box(c,(x,36,width,82),14,White);
                    Text(c,title,x+10,53,11,Clay,bold:true);
                    Text(c,$"€{option.Price}",x+width-10,53,13,Clay,TextAlign.Right,true);
                    Text(c,option.Main,x+10,78,width<150 ? 12 : 14,Ink,bold:true);
                    Text(c,option.Dessert,x+10,99,width<150 ? 11 : 13,Muted);
                }
                Card(0,"OPTION A",dinner.A);
                Card(width+8,"OPTION B",dinner.B);
            });
        }
        Primary("Book","Choose a table",()=>Open(step => { step.day = Math.Max(0,Array.IndexOf(hotel.reservations,null)); step.table=-1; step.Plan(); }));
    }

    private void Plan()
    {
        Start(PlaceInfo.Name,"HOTEL SOLANA    /    BOOK A TABLE",this == hotel ? PopPage : null);
        var footer = new VerticalStack();
        void Select(int index)
        {
            if (index >= 0 && !Available(index)) return;
            table = index;
            footer.Clear();
            if (hotel.reservations[day] is { } existing)
                footer.Add(new Drawing(60,(c,w)=>
                {
                    Text(c,$"Already booked at {Places[existing.Venue].Name} at {Times[existing.Time]}",w/2,18,14,Ink,TextAlign.Center,true);
                    Text(c,"One reservation per day",w/2,39,13,Muted,TextAlign.Center);
                }));
            else if (index < 0)
                footer.Add(new Drawing(60,(c,w)=>Text(c,"Tap an available table",w/2,29,15,Muted,TextAlign.Center)));
            else
                footer.Add(new Tile("Dining.Confirm",50,(c,w)=>
                {
                    Box(c,(0,0,w,50),16,Clay);
                    Text(c,$"Reserve table {index+1}",w/2,25,16,White,TextAlign.Center,true);
                },Confirm,White) { Margin = (4,0,6,0), CornerRadius = 16 });
            Invalidate();
        }

        void Label(string title) => Row(21,(c,w)=>Text(c,title,1,11,12,Muted,bold:true));
        Row(21,(c,w)=>
        {
            Text(c,"DAY",1,11,12,Muted,bold:true);
            if (hotel.reservations[day] is { } existing)
                Text(c,$"Booked · {Places[existing.Venue].Name} at {Times[existing.Time]}",w,11,12,Clay,TextAlign.Right,true);
        });
        Choices("Day",Days,()=>day,i=>{ day=i; Select(-1); });
        Row(44,(c,w)=>
        {
            var dinner = PlaceInfo.Menu[day];
            void Line(string label, Option option, int y)
            {
                Text(c,label,2,y,12,Clay,bold:true);
                Text(c,$"{option.Main}  ·  {option.Dessert}",22,y,w<310 ? 12 : 13,Muted);
            }
            Line("A",dinner.A,10);
            Line("B",dinner.B,28);
        });
        Label("TIME");
        Choices("Time",Times,()=>time,i=>{ time=i; Select(-1); });
        Label("GUESTS");
        Choices("Party",["1","2","3","4"],()=>party,i=>{ party=i; Select(-1); });
        Row(26,(c,w)=>
        {
            Text(c,"TABLE",1,13,12,Muted,bold:true);
            Oval(c,w-174,13,4,4,Ink);
            Text(c,"Available",w-164,13,12,Muted);
            Oval(c,w-88,13,4,4,Unavailable);
            Text(c,"Unavailable",w-78,13,12,Muted);
        });
        Control(new FloorPlan(this,Select));
        Control(footer);
        Select(table);
    }

    private void Confirm()
    {
        if (table < 0 || !Available(table)) return;
        var booking = new Booking(venue,day,time,party,table);
        hotel.reservations[day] = booking;
        // Replace the menu and table picker with the receipt after booking.
        Open(step =>
        {
            if (step != hotel) hotel.Discover();
            step.Receipt(booking);
        }, replaceCount: 2);
    }

    private static string Guests(Booking booking) => (booking.Party+1)+(booking.Party==0 ? " guest" : " guests");

    private void Receipt(Booking booking)
    {
        Start("Table reserved","HOTEL SOLANA   /   DEMO BOOKING",this == hotel ? PopPage : null);
        Row(183,(c,w)=>Cover(c,w,booking.Venue,"Confirmed"));
        Heading("When",Days[booking.Day]+" at "+Times[booking.Time]);
        Heading("Party",Guests(booking));
        Heading("Table",$"{booking.Table+1}  ·  "+Tables[booking.Table].Area);
        Primary("Cancel","Cancel reservation",() =>
        {
            hotel.reservations[booking.Day] = null;
            if (this.TryFindParent<MobileNavigation>(out var navigation))
            {
                hotel.Discover();
                navigation.Pop();
            }
            else ShowRoot(Discover);
        });
    }
}
