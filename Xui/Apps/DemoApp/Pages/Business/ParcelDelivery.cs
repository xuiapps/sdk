using Xui.Core.UI;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.Apps.DemoApp.Desktop;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;

namespace Xui.Apps.DemoApp.Pages.Business;

public sealed class ParcelDelivery : Example, IBusinessExample, IDesktopFullPage
{
    Color? IBusinessExample.Surface => new(ParcelPage.Paper);
    Color? IBusinessExample.BackColor => new(ParcelPage.Ink);

    public ParcelDelivery() : this(ParcelPage.CreateList()) { }

    internal ParcelDelivery(ParcelPage page)
    {
        Title = "Parcel Delivery";
        Content = page;
    }
}

internal sealed class ParcelPage : ShopPage
{
    internal const uint Paper = 0xF2F5FBFF;
    internal const uint Ink=0x192644FF, Blue=0x324FDBFF, Gray=0x566580FF, Mint=0xBFF4DFFF;
    private static readonly string[] Stages = ["Sorted at depot","Out for delivery","Ready for pickup","Collected"];
    private static readonly string[] Times = ["08:15","10:40","14:20"];
    private enum Status { EnRoute = 1, Ready, Collected }

    private sealed record Locker(string Name, string Address, int MapY);
    private static readonly Locker River = new("River Park","14 Willow St",34);
    private static readonly Locker Market = new("Market Hall","8 East St",111);

    private sealed class Order(string id, string merchant, Locker locker, string day,
        Status status, LockerPass? pass, string pickupTime, params string[] products)
    {
        public readonly string Id = id, Merchant = merchant, Day = day;
        public readonly Locker Locker = locker;
        public readonly LockerPass? Pass = pass;
        public readonly string[] Products = products;
        public string TimeAt(int step) => step == (int)Status.Collected ? pickupTime : Times[step];
        public string ItemCount => Products.Length == 1 ? "1 item" : $"{Products.Length} items";
        public Status State = status;
        public string Timing => State switch
        {
            Status.EnRoute => "Expected today by " + Times[2],
            Status.Ready => "Pick up by tomorrow, 18:00",
            _ => $"Collected {Day} at {pickupTime}"
        };
    }

    private ParcelPage() : base("Parcel",Paper,White,Ink,Gray,Blue,White) { }

    internal static ParcelPage CreateList()
    {
        Order[] orders =
        [
            new("PD 826 392","Chapter Books",River,"today",Status.EnRoute,LockerPass.Books,"16:05","Field guide to trees","Pocket sketchbook","Graphite pencil set"),
            new("PD 359 107","Stride Shoes",Market,"today",Status.Ready,LockerPass.Shoes,"17:30","Trail runners","Merino socks"),
            new("PD 740 216","North Studio",River,"yesterday",Status.Collected,null,"15:12","Ceramic vase","Linen runner"),
            new("PD 613 802","Field Supply",Market,"yesterday",Status.Collected,null,"18:45","Canvas tote"),
            new("PD 590 843","Chapter Books",River,"Mon 14 Dec",Status.Collected,null,"17:26","City atlas","Travel journal"),
            new("PD 482 371","Alpine Gear",Market,"Fri 11 Dec",Status.Collected,null,"15:32","Water bottle","Day pack"),
            new("PD 384 215","North Studio",River,"Wed 9 Dec",Status.Collected,null,"19:07","Desk lamp"),
            new("PD 253 109","Stride Shoes",River,"Tue 8 Dec",Status.Collected,null,"16:14","Walking shoes","Cotton laces"),
            new("PD 195 086","Field Supply",Market,"Fri 4 Dec",Status.Collected,null,"18:21","Gardening gloves","Hand rake","Seed packets"),
            new("PD 108 433","Alpine Gear",River,"Tue 1 Dec",Status.Collected,null,"17:08","Fleece jacket","Beanie")
        ];
        var page = new ParcelPage();
        page.ShowRoot(() => page.ListOrders(orders));
        return page;
    }

    private void ListOrders(Order[] orders)
    {
        Start("My deliveries","PARCEL   /   ORDERS");
        string? group = null;
        foreach (var order in orders)
        {
            var section = order.Day == "today" ? "Today" : "Earlier";
            if (group != section) Heading(section);
            group = section;
            Tap("Order." + order.Id.Replace(" ", ""),100,(c,w) =>
            {
                Box(c,(0,0,w,100),18,White);
                uint color = order.State switch { Status.EnRoute => Blue, Status.Ready => 0x087457FF, _ => Gray };
                Box(c,(14,14,40,40),13,order.State == Status.Ready ? Mint : Paper);
                c.Save(); c.Translate((34,34));
                if (order.State == Status.EnRoute) Van(c,color,color);
                else if (order.State == Status.Ready) LockerIcon(c,color);
                else
                {
                    c.SetStroke(new Color(color)); c.LineWidth=2;
                    c.BeginPath(); c.Arc((0,0),11,0,2*NFloat.Pi); c.Stroke();
                    Stroke(c,color,2,(-5,0),(-1,4),(6,-4));
                }
                c.Restore();
                Text(c,order.Id,66,23,17,Ink,bold:true);
                Text(c,$"{order.Merchant}  ·  {order.ItemCount}",66,45,13,Gray);
                Stroke(c,Gray,2,(w-25,27),(w-20,32),(w-25,37));
                Text(c,order.Timing,16,78,14,color,bold:true);
            }, () => Open((page,back) => page.Track(order,back)),margin:(0,0,12,0),radius:18);
        }
    }

    private void Open(Action<ParcelPage,Action?> build)
    {
        if (this.TryFindParent<MobileNavigation>(out var navigation))
        {
            var page = new ParcelPage();
            page.ShowRoot(() => build(page,null));
            navigation.PushExamplePage(new ParcelDelivery(page));
        }
        else PushPage(() => build(this,PopPage));
    }

    private static void Van(IContext c, uint body, uint cab)
    {
        Box(c,(-14,-8,17,14),2,body); Box(c,(5,-4,9,10),2,cab);
        foreach (int a in new[]{-8,9}) Oval(c,a,8,3,3,body);
    }

    private static void LockerIcon(IContext c, uint color)
    {
        for (int i=0;i<4;i++) Box(c,(-11+i%2*12,-12+i/2*13,10,11),2,color);
    }

    private void Track(Order p, Action? back)
    {
        Start(p.Id,p.Merchant,back);
        Row(235,(c,w) =>
        {
            Box(c,(0,0,w,228),21,Ink);
            Text(c,p.Timing,16,22,14,Mint,bold:true);
            Text(c,Stages[(int)p.State],16,53,23,White,bold:true);
            Map(c,w,p);
        });
        Row(75,(c,w) =>
        {
            Box(c,(0,0,w,67),15,White);
            Box(c,(14,12,42,42),12,Mint);
            c.Save(); c.Translate((35,33)); LockerIcon(c,Ink); c.Restore();
            Text(c,p.Locker.Name+" locker",68,22,16,Ink,bold:true);
            Text(c,p.Locker.Address+"  ·  Open 24 h",68,45,13,Gray);
        });
        if (p.State == Status.EnRoute)
            Primary("Arrive","Simulate arrival",()=>{ p.State=Status.Ready; Track(p,back); });
        if (p.State == Status.Ready && p.Pass is { } pass)
            Primary("Pass","Show pickup code",()=>Open((page,goBack) =>
                page.Pass(p,pass,goBack,() => Track(p,back))));
        Heading("Order contents",p.ItemCount);
        foreach (var product in p.Products)
            Row(38,(c,w) =>
            {
                Text(c,product,0,16,15,Ink);
                Text(c,"× 1",w,16,14,Gray,TextAlign.Right);
            });
        Heading("Tracking history",p.Day);
        for (int i=(int)p.State; i>=0; i--)
        {
            int step=i;
            Row(42,(c,w) =>
            {
                if (step>0) Stroke(c,0xC8D1E6FF,2,(10,18),(10,56));
                Oval(c,10,16,6,6,step==(int)p.State ? Blue : Gray);
                Text(c,Stages[step],29,16,14,Ink,bold:step==(int)p.State);
                Text(c,p.TimeAt(step),w,16,13,Gray,TextAlign.Right);
            });
        }
    }

    private static void Map(IContext c, NFloat w, Order order)
    {
        c.Save();
        c.BeginPath(); c.RoundRect((0,79,w,149),18); c.Clip();
        c.Translate((0,79));
        Box(c,(0,0,w,149),0,0xDFE5F2FF);
        Box(c,(w-128,19,107,79),9,0xB2E5CEFF);
        Stroke(c,0x9CCFF4FF,36,(w*.35f,-15),(w*.48f,58),(w*.45f,115),(w*.55f,170));
        for (int i=0;i<6;i++) Stroke(c,White,7,(i*w/5-31,-10),(i*w/5+26,162));
        foreach (int y in new[]{24,70,120}) Stroke(c,White,9,(-5,y+9),(w+5,y-9));
        NFloat x=w-50, yEnd=order.Locker.MapY;
        Stroke(c,White,11,(32,114),(w*.28f,114),(w*.28f,70),(x,70),(x,yEnd));
        Stroke(c,Blue,6,(32,114),(w*.28f,114),(w*.28f,70),(x,70),(x,yEnd));
        Oval(c,32,114,8,8,Blue); Oval(c,32,114,4,4,White);
        Oval(c,x,yEnd,18,18,Ink);
        Stroke(c,Mint,3,(x-8,yEnd),(x-2,yEnd+6),(x+8,yEnd-5));
        if (order.State==Status.EnRoute)
        {
            c.Translate((w*.55f,70));
            Oval(c,0,0,23,23,Blue);
            Van(c,White,Mint);
        }
        c.Restore();
    }

    private void Pass(Order p, LockerPass pass, Action? back, Action refresh)
    {
        Start("Pickup code",p.Merchant+"   /   "+p.Id,back);
        Row(382,(c,w) =>
        {
            Box(c,(0,0,w,370),20,White);
            Text(c,p.Locker.Name+" locker",w/2,36,19,Ink,TextAlign.Center,true);
            // Fill all runs together so fractional page translations only antialias
            // the outer edges of the ink, never the boundaries between modules.
            const int modules = 21, unit = 8;
            var left = NFloat.Floor(w/2) - modules*unit/2;
            c.SetFill(Colors.Black);
            c.BeginPath();
            for (int y = 0; y < modules; y++)
            {
                var row = pass.Rows[y];
                for (int x = 0; x < modules;)
                {
                    int start = x;
                    while (x < modules && (row & (1 << (modules-1-x))) != 0) x++;
                    if (x > start)
                        c.Rect((left + start*unit, 88 + y*unit, (x-start)*unit, unit));
                    x++; // Skip the white module that ended the run.
                }
            }
            c.Fill();
            Text(c,pass.Pin,w/2,300,32,Blue,TextAlign.Center,true);
            Text(c,"Demo pass  ·  Scan or enter the PIN",w/2,340,13,Gray,TextAlign.Center);
        });
        Primary("Collect","Simulate pickup",()=>
        {
            p.State=Status.Collected;
            if (this.TryFindParent<MobileNavigation>(out var navigation))
            {
                refresh();
                navigation.Pop();
            }
            else PopPage();
        });
    }
}
