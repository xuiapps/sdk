using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.Apps.DemoApp.Pages.Business;
using static Xui.Apps.DemoApp.Pages.Business.Art;
using Xui.Apps.DemoApp.Desktop;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Grove.GroveArt;

namespace Xui.Apps.DemoApp.Pages.Grove;

public sealed class GroveClub : Example, IMobileBusinessLayout, IDesktopFullPage
{
    Color? IBusinessExample.Surface => new(Paper);
    View IMobileBusinessLayout.CreateHeader() => ((ClubView)Content!).CreateHeader();
    void IMobileBusinessLayout.SetBottomInset(NFloat bottom) => ((ClubView)Content!).SetBottomInset(bottom);

    public GroveClub()
    {
        Title = "Grove Club";
        Content = new ClubView();
    }
}

internal sealed partial class ClubView : ViewCollection
{
    private enum Section { Card, Offers, Rewards, Activity }
    private static readonly string[] Labels = ["My card", "Offers", "Rewards", "Activity"];
    private readonly Membership[] members =
        [new("Mira Vale", "200040719362", 760), new("Theo Bell", "200050792417", 1250)];
    private int profile;
    private Membership Member => members[profile];
    private readonly TabView tabs;
    private readonly Strip strip = new(Footer, 0);
    private ClubHeader? mobileHeader;
    private VerticalStack page = null!;
    private const int Footer = 66;

    private sealed class ClubSection : PageHost
    {
        private readonly ClubView owner;
        private readonly Section section;

        public ClubSection(ClubView owner, Section section)
        {
            this.owner = owner;
            this.section = section;
            Reset();
        }

        public void Reset() => ShowRoot(() => Build(null));
        public void Open(Action detail) => PushPage(() => Build(detail));
        public void Back() => PopPage();

        private void Build(Action? detail)
        {
            Clear();
            Add(owner.CreatePage(section, detail));
        }
    }

    private sealed class ClubDetail : Example, IMobileBusinessLayout
    {
        Color? IBusinessExample.Surface => new(Paper);
        View IMobileBusinessLayout.CreateHeader() => new ClubHeader();
        void IMobileBusinessLayout.SetBottomInset(NFloat bottom)
        {
            if (Content is ScrollView { Content: { } stack })
                stack.Margin = (0,16,20 + bottom,16);
        }
    }

    private void Open(Action<Action<Section>> build)
    {
        if (!this.TryFindParent<MobileNavigation>(out var navigation))
        {
            // The desktop gallery has no mobile navigation stack.
            Current.Open(() => { Back(); build(Show); });
            return;
        }

        // The club is detached once the push completes. Keep the parent for the return trip.
        void ReturnTo(Section destination)
        {
            if ((int)destination == tabs.SelectedIndex) Current.Reset();
            else tabs.SelectTab((int)destination, animated: false);
            navigation.Pop();
        }

        var detail = new ClubDetail
        {
            Content = CreatePage((Section)tabs.SelectedIndex, () => build(ReturnTo))
        };
        navigation.PushExamplePage(detail);
    }

    private ClubSection Current => (ClubSection)tabs.SelectedPage;

    internal ClubView()
    {
        tabs = new TabView(Labels.Length, i => new ClubSection(this, (Section)i), strip);
        Add(tabs);
        for (int i = 0; i < Labels.Length; i++)
        {
            var tab = (Section)i;
            strip.Add(new Tile($"Grove.Tab.{tab}", Footer, (c,w) =>
            {
                bool active = (int)tab == tabs.SelectedIndex;
                uint color = active ? Pine : Muted;
                if (active && !tabs.IsMoving) Box(c,(w/2-24,6,48,30),15,Mint);
                c.Save(); c.Translate((w/2,21)); Icon(c,(int)tab,color); c.Restore();
                Text(c,Labels[(int)tab],w/2,48,12,color,TextAlign.Center,active);
                if (tab == Section.Rewards && Member.Vouchers.Count > 0)
                {
                    Box(c,(w/2+7,2,17,17),9,Orange);
                    Text(c,Member.Vouchers.Count.ToString(),w/2+15.5f,10,11,Ink,TextAlign.Center,true);
                }
            }, () => Show(tab), Pine));
        }
    }

    internal View CreateHeader()
    {
        mobileHeader = new ClubHeader(this);
        Current.Reset();
        return mobileHeader;
    }

    internal void SetBottomInset(NFloat bottom) => strip.Margin = (0,0,bottom,0);

    private void Show(Section destination)
    {
        if ((int)destination == tabs.SelectedIndex) Current.Reset();
        else tabs.SelectTab((int)destination);
    }

    private ScrollView CreatePage(Section section, Action? detail)
    {
        page = new VerticalStack { Margin = (0,16,20,16) };
        if (detail != null)
        {
            detail();
        }
        else
        {
            if (mobileHeader == null) DesktopHeader();
            switch (section)
            {
                case Section.Card:
                    Card();
                    Heading("Member offers", Section.Offers);
                    foreach (var offer in Deal.Offers.Take(2)) Item(offer, true);
                    Heading("Spend points", Section.Rewards);
                    foreach (var reward in Deal.Rewards.Take(2)) Item(reward, false);
                    break;
                case Section.Offers:
                    Summary("Member offers", "Earn each bonus once with a demo purchase.");
                    foreach (var offer in Deal.Offers) Item(offer, true);
                    break;
                case Section.Rewards:
                    if (Member.Vouchers.Count > 0)
                    {
                        Heading("My vouchers");
                        foreach (var voucher in Member.Vouchers) Item(voucher, false);
                    }
                    Summary("Spend points", "Your tier stays the same when you spend.");
                    foreach (var reward in Deal.Rewards.Except(Member.Vouchers)) Item(reward, false);
                    break;
                case Section.Activity:
                    Summary("Activity", "Most recent first  ·  Demo account");
                    foreach (var entry in Member.History)
                        Row(72,(c,w) =>
                        {
                            Box(c,(0,0,w,64),14,White);
                            Text(c,entry.Description,14,21,15,Ink,bold:true);
                            Text(c,entry.Kind,14,43,12,Muted);
                            var amount = entry.Points > 0 ? "+" + entry.Points : entry.Points.ToString();
                            Text(c,entry.Points == 0 ? "Used" : amount + " pts",w-14,32,14,
                                entry.Points < 0 ? 0xAD452EFF : Green,TextAlign.Right,true);
                        });
                    break;
            }
        }
        return new ScrollView { Id = "Grove.Scroll", Content = page };
    }

    private void Row(int height, Action<IContext,NFloat> draw) => page.Add(new Drawing(height,draw));
    private void ActionRow(string id, int height, Action<IContext,NFloat> draw, Action click, uint ripple = Pine, Frame margin = default, int radius = 14) =>
        page.Add(new Tile("Grove." + id,height,draw,click,ripple) { Margin = margin, CornerRadius = radius });

    private void DesktopHeader() => ActionRow("Profile",72,(c,w) =>
    {
        Flower(c,18,36,16,Pine,Orange);
        Text(c,"Grove Club",44,36,22,Pine,bold:true);
        Box(c,(w-88,17,88,38),19,Mint);
        Text(c,Member.Name.Split(' ')[0],w-72,36,14,Pine,bold:true);
        Stroke(c,Pine,2,(w-26,34),(w-21,39),(w-16,34));
    }, () => Open(Profiles));

    private void Profiles(Action<Section> returnTo)
    {
        Heading("Demo members");
        for (int i = 0; i < members.Length; i++)
        {
            int index = i;
            var member = members[index];
            ActionRow($"Member.{index}",70,(c,w) =>
            {
                Box(c,(0,0,w,70),16,index == profile ? Mint : White);
                Text(c,member.Name,16,23,17,Ink,bold:true);
                Text(c,member.Tier + " member",16,47,13,Muted);
                Text(c,member.Balance + " pts",w-16,35,16,Pine,TextAlign.Right,true);
            }, () => { profile = index; mobileHeader?.InvalidateRender(); returnTo(Section.Card); }, margin: (0,0,10,0), radius: 16);
        }
        Row(40,(c,w) => Text(c,"Balances reset when you leave the demo.",0,20,13,Muted));
    }

    private void Card() => ActionRow("Barcode",258,(c,w) =>
    {
        c.Save();
        c.BeginPath(); c.RoundRect((0,0,w,258),23); c.Clip();
        c.SetFill(new Color(Pine)); c.FillRect((0,0,w,258));
        Flower(c,w-30,55,104,0x126049FF,0x227556FF);
        Flower(c,w-30,55,66,0x247759FF,Pine);
        c.Restore();
        Text(c,Member.Name,20,26,16,White,bold:true);
        bool gold = Member.Earned >= Membership.Gold;
        Box(c,(w-92,14,72,26),13,gold ? Orange : Mint);
        Text(c,Member.Tier,w-56,27,13,Pine,TextAlign.Center,true);
        string balance = Member.Balance.ToString();
        Text(c,balance,18,69,44,White,bold:true);
        Text(c,"points",28+c.MeasureText(balance).Size.Width,77,16,Lime,bold:true);
        Box(c,(20,104,w-40,6),3,0x508771FF);
        Box(c,(20,104,(w-40)*Math.Min(Member.Earned,Membership.Gold)/Membership.Gold,6),3,Lime);
        Text(c,gold ? "Gold reached" : $"{Membership.Gold-Member.Earned} points to Gold",20,128,13,White);
        Text(c,"Show card",w-35,128,13,White,TextAlign.Right,true);
        Stroke(c,White,2,(w-26,124),(w-22,128),(w-26,132));
        Box(c,(12,150,w-24,96),13,White);
        c.Save(); c.Translate((12,161)); Barcode(c,Member,w-24,56); c.Restore();
    }, () => Open(Scan), White, radius: 23);

    private void Scan(Action<Section> returnTo)
    {
        Heading("Scan at checkout");
        Row(270,(c,w) =>
        {
            Box(c,(0,0,w,264),20,White);
            Flower(c,32,34,14,Pine,Orange);
            Text(c,Member.Name,58,34,17,Ink,bold:true);
            c.Save(); c.Translate((0,72)); Barcode(c,Member,w,116); c.Restore();
            Text(c,$"{Member.Tier}   ·   {Member.Balance} points",w/2,239,14,Pine,TextAlign.Center,true);
        });
        Row(44,(c,w) => Text(c,"Sample card for demo purchases only",w/2,19,13,Muted,TextAlign.Center));
        Primary("ChooseOffer","Try a demo purchase",() => returnTo(Section.Offers));
    }

    private void Back() => ActionRow("Back",58,(c,w) =>
    {
        Stroke(c,Pine,2,(11,22),(4,29),(11,36));
        Text(c,Labels[tabs.SelectedIndex],22,29,15,Pine,bold:true);
    }, () => Current.Back());

    private void Heading(string label, Section? link = null)
    {
        void Draw(IContext c, NFloat w)
        {
            Text(c,label,1,32,21,Ink,bold:true);
            if (link != null) Text(c,"View all  ›",w-2,33,14,Green,TextAlign.Right,true);
        }
        if (link is Section tab) ActionRow($"All.{tab}",60,Draw,() => Show(tab));
        else Row(60,Draw);
    }

    private void Summary(string title, string subtitle) => Row(78,(c,w) =>
    {
        Text(c,title,0,19,22,Ink,bold:true);
        Text(c,Member.Balance + " pts",w,20,16,Green,TextAlign.Right,true);
        Text(c,subtitle,0,49,w < 290 ? 11 : 13,Muted);
    });

    private void Item(Deal deal, bool offer)
    {
        bool owned = Member.Vouchers.Contains(deal);
        bool collected = Member.Purchased.Contains(deal);
        bool locked = !offer && !owned && Member.Balance < deal.Points;
        string badge = owned ? "Use" : collected ? "Earned" : (offer ? "+" : "") + deal.Points + " pts";
        string id = (offer ? "Offer." : "Reward.") + deal.Product + "." + deal.Points;
        ActionRow(id,86,(c,w) =>
        {
            Box(c,(0,0,w,86),17,White);
            bool narrow = w < 330;
            ProductArt(c,deal.Product,(10,narrow ? 18 : 11),narrow ? 50 : 64);
            int x = narrow ? 69 : 86;
            Text(c,deal.Name,x,31,narrow ? 13 : 15,Ink,bold:true);
            Text(c,deal.Detail,x,55,narrow ? 11 : 12,Muted);
            Box(c,(w-85,28,74,30),15,locked ? Paper : owned ? Lime : Mint);
            Text(c,badge,w-48,43,12,locked ? Muted : Pine,TextAlign.Center,true);
        }, () => Open(returnTo => Detail(deal,offer,returnTo)), margin: (0,0,10,0), radius: 17);
    }

    private void Primary(string id, string label, Action click) =>
        ActionRow(id,50,(c,w) =>
        {
            Box(c,(0,0,w,50),16,Pine);
            Text(c,label,w/2,25,15,White,TextAlign.Center,true);
        },click,White,margin: (4,0,7,0),radius: 16);

    private void Detail(Deal deal, bool offer, Action<Section> returnTo)
    {
        bool owned = Member.Vouchers.Contains(deal);
        bool collected = Member.Purchased.Contains(deal);
        int cost = offer || owned ? 0 : deal.Points;
        int change = offer && !collected ? deal.Points : -cost;
        Row(264,(c,w) =>
        {
            Box(c,(0,0,w,254),20,White);
            ProductArt(c,deal.Product,(w/2-53,20),106);
            Text(c,deal.Name,w/2,158,22,Ink,TextAlign.Center,true);
            Text(c,deal.Detail,w/2,187,14,Muted,TextAlign.Center);
            string status = owned ? "Active voucher" : collected ? "Bonus collected" :
                offer ? $"Earn {deal.Points} points" : $"{cost} points";
            Text(c,status,w/2,223,16,Green,TextAlign.Center,true);
        });
        Row(42,(c,w) =>
        {
            Text(c,"Member",2,22,15,Muted);
            Text(c,Member.Name,w-2,22,16,Ink,TextAlign.Right,true);
        });
        Row(54,(c,w) =>
        {
            Text(c,"Current balance",2,23,15,Muted);
            Text(c,Member.Balance+" pts",w-2,23,16,Ink,TextAlign.Right,true);
        });
        if (Member.Balance < cost)
        {
            Row(42,(c,w) => Text(c,$"Earn {cost-Member.Balance} more points to unlock.",2,16,14,Ink));
            Primary("Earn","Explore offers",() => returnTo(Section.Offers));
        }
        else if (collected) Primary("History","View activity",() => returnTo(Section.Activity));
        else
        {
            if (change != 0)
                Row(44,(c,w) =>
                {
                    Text(c,"New balance",2,12,15,Muted);
                    Text(c,$"{Member.Balance+change} pts",w-2,12,16,Green,TextAlign.Right,true);
                });
            Primary("Confirm",owned ? "Use demo voucher" : offer ? "Simulate purchase" : "Redeem for voucher",() =>
            {
                if (owned) Member.Use(deal);
                else if (offer) Member.Purchase(deal);
                else Member.Redeem(deal);
                returnTo(owned || offer ? Section.Activity : Section.Rewards);
            });
        }
    }

    private static NFloat Width(NFloat available) => NFloat.Min(available,520);

    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        var width = Width(available.Width);
        return tabs.Measure((width, available.Height),context);
    }

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var width = Width(rect.Width);
        tabs.Arrange((rect.X+(rect.Width-width)/2,rect.Y,width,rect.Height),context);
    }

    protected override void RenderCore(IContext c)
    {
        c.SetFill(new Color(Paper)); c.FillRect(Frame);
        c.SetFill(Colors.White); c.FillRect((Frame.X,strip.Frame.Top,Frame.Width,Frame.Bottom-strip.Frame.Top));
        var center = tabs.Frame.Left + (tabs.PagePosition + .5f) * tabs.Frame.Width / Labels.Length;
        if (tabs.IsMoving) Box(c,(center-24,strip.Frame.Top+6,48,30),15,Mint);
        base.RenderCore(c);
    }
}
