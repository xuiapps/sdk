using Xui.Apps.DemoApp.Pages.Grove;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Tests.DemoApp;

public class GroveClubTest
{
    private static void Select(GroveClub app, string id)
    {
        var control = Assert.IsAssignableFrom<Button>(app.FindViewById("Grove." + id));
        Assert.NotNull(control.Clicked);
        control.Clicked();
    }

    private static string Render(GroveClub app, int width = 360)
    {
        Size size = (width,740);
        using var buffer = new MemoryStream();
        using (var c = new SvgDrawingContext(size,buffer,Xui.Core.Fonts.Inter.URIs,keepOpen:true))
        {
            var frame = new LayoutFrameContext(default,default,c,c,default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size,LayoutSizeMode.Exact,LayoutSizeMode.Exact),
                new ArrangeConstraints(size,default,(0,0)));
            LayoutMeasurements measurements = default;
            app.Update(in frame,in update,ref measurements);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    [Fact]
    public void ShopAndRedeem() => Storyboard.Verify("GroveClub.Rewards",390,754,2,4,board =>
    {
        var app = new GroveClub();
        Assert.Contains("2000  4071  93624",Render(app));
        board.Panel("Show the member card",app);
        Select(app,"Offer.Orange.90");
        Assert.Contains("850 pts",Render(app));
        board.Panel("Preview the orange bonus",app);
        Select(app,"Confirm");
        Assert.Contains("+90 pts",Render(app));
        Select(app,"Tab.Rewards");
        Select(app,"Reward.Coffee.180");
        Assert.Contains("670 pts",Render(app));
        Select(app,"Confirm");
        Assert.Contains("My vouchers",Render(app));
        board.Panel("Collect a coffee voucher",app);
        Select(app,"Reward.Coffee.180");
        Select(app,"Confirm");
        Assert.Contains("Voucher used",Render(app));
        board.Panel("Check the points history",app);
    });

    [Fact]
    public void AccountsKeepSeparateCardsAndTierProgress()
    {
        var app = new GroveClub();
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"Grove.Small.svg"),Render(app,320));
        Select(app,"Tab.Rewards");
        Select(app,"Reward.Voucher.1000");
        Assert.Null(app.FindViewById("Grove.Confirm"));
        Assert.Contains("Earn 240 more",Render(app));
        Select(app,"Earn");
        Select(app,"Offer.Coffee.160");
        Select(app,"Confirm");
        Select(app,"Tab.Offers");
        Select(app,"Offer.Coffee.160");
        Assert.Null(app.FindViewById("Grove.Confirm"));
        Select(app,"Back");
        Select(app,"Offer.Orange.90");
        Select(app,"Confirm");
        Select(app,"Tab.Rewards");
        Select(app,"Reward.Voucher.1000");
        Select(app,"Confirm");
        Select(app,"Tab.Card");
        Assert.Contains("Gold reached",Render(app));
        Select(app,"Profile");
        Select(app,"Member.1");
        Select(app,"Barcode");
        string other = Render(app,320);
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"Grove.Scan.svg"),other);
        Assert.Contains("2000  5079  24173",other);
        Assert.Contains("1250 points",other);
        Select(app,"Tab.Rewards");
        Assert.DoesNotContain("My vouchers",Render(app));
        Select(app,"Profile");
        Select(app,"Member.0");
        Select(app,"Barcode");
        Assert.Contains("Gold   ·   10 points",Render(app));
    }
}
