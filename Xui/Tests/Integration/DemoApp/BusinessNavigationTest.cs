using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Apps.DemoApp;
using Xui.Apps.DemoApp.Pages.Business;
using Xui.Core.Math2D;
using Xui.Runtime.Test;
using Xui.ToolKit.UI.Mobile.Navigation;

namespace Xui.Tests.Integration.DemoApp;

public class BusinessNavigationTest
{
    private static void TouchTap(TestSinglePageApp<Application, MainWindow> app, string id, int drift = 0)
    {
        var button = app.Reveal(id);
        var point = TestSinglePageApp<Application, MainWindow>.ViewCenter(button);
        app.PointerDown(point, 7);
        Assert.IsAssignableFrom<ITap>(button.GetCapturedGesture(7));
        var end = point + new Vector(drift, 0);
        if (drift != 0)
        {
            app.PointerMove(end, 7);
            Assert.IsAssignableFrom<ITap>(button.GetCapturedGesture(7));
        }
        app.PointerUp(end, 7);
        app.Render();
        app.Advance(TimeSpan.Zero);
        app.Advance(TimeSpan.FromMilliseconds(400));
    }

    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void TabButtonsKeepTouchTaps(TestRuntimeVariant variant)
    {
        using var app = Start(variant, nameof(TabButtonsKeepTouchTaps));
        app.Run(() =>
        {
            app.Prepare();
            var club = app.Open<Xui.Apps.DemoApp.Pages.Grove.GroveClub>("GroveClub");
            TouchTap(app, "Grove.Offer.Coffee.160");
            app.RequireView("Grove.Confirm", "opening House blend");
            if (variant != TestRuntimeVariant.Desktop)
            {
                Assert.Null(club.FindViewById("Grove.Confirm"));
                Assert.Null(app.Window.RootView.FindViewById("Grove.Tab.Card"));
            }
            TouchTap(app, variant == TestRuntimeVariant.Desktop ? "Grove.Back" : "Back");
            app.RequireView("Grove.Barcode", "returning to My card");
            TouchTap(app, "Grove.Tab.Rewards");
            app.RequireView("Grove.Reward.Voucher.1000", "tapping Rewards");
            TouchTap(app, "Grove.Tab.Offers", 8);
            TouchTap(app, "Grove.Offer.Orange.90", -8);
            app.RequireView("Grove.Confirm", "opening an offer after a touch tab change");
            TouchTap(app, "Grove.Confirm");
            var activity = app.RequireView("Grove.Tab.Activity", "returning from purchase");
            Assert.True(activity.TryFindParent<TabView>(out var tabs));
            Assert.Equal(3, tabs.SelectedIndex);
            Assert.False(tabs.IsMoving);
            TouchTap(app, "Grove.Tab.Card");
            Assert.NotNull(club.FindViewById("Grove.Barcode"));
        });
    }

    private static void Swipe(TestSinglePageApp<Application, MainWindow> app, string id, int dx, int dy = 0)
    {
        var view = app.Reveal(id);
        var start = TestSinglePageApp<Application, MainWindow>.ViewCenter(view);
        Assert.True(view.TryFindParent<TabView>(out var tabs));
        if (dy == 0) dx = (int)(Math.Sign(dx) * tabs.Frame.Width * .32f);
        app.PointerDown(start);
        app.PointerMove(start + new Vector(dx / 3, dy / 3));
        app.PointerMove(start + new Vector(dx, dy));
        if (dy == 0)
        {
            var progress = Math.Abs((double)tabs.PagePosition - tabs.SelectedIndex);
            if (tabs.SelectedIndex == 0 && dx > 0) Assert.Equal(0, progress);
            else Assert.InRange(progress, .30, .33);
            app.Render();
        }
        app.PointerUp(start + new Vector(dx, dy));
        app.Advance(TimeSpan.FromMilliseconds(240));
    }

    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void ClubTabs(TestRuntimeVariant variant)
    {
        using var app = Start(variant, nameof(ClubTabs));
        app.Run(() =>
        {
            app.Prepare();
            var club = app.Open<Xui.Apps.DemoApp.Pages.Grove.GroveClub>("GroveClub");
            var card = app.Reveal("Grove.Barcode");
            Assert.True(card.TryFindParent<TabView>(out var tabs));
            var start = TestSinglePageApp<Application, MainWindow>.ViewCenter(card);
            var held = start - new Vector(tabs.Frame.Width * .12f, 0);
            app.PointerDown(start);
            app.PointerMove(held);
            app.Advance(TimeSpan.FromMilliseconds(160));
            Assert.InRange((double)tabs.PagePosition, .11, .13);
            Assert.NotNull(club.FindViewById("Grove.Barcode"));
            Assert.NotNull(club.FindViewById("Grove.Offer.Orange.90"));
            app.PointerUp(held);
            app.Advance(TimeSpan.FromMilliseconds(90));
            Assert.InRange((double)tabs.PagePosition, .01, .11);
            app.Advance(TimeSpan.FromMilliseconds(150));
            Assert.Equal(0, tabs.PagePosition);
            Swipe(app,"Grove.Barcode",10,-65);
            Assert.NotNull(club.FindViewById("Grove.Barcode"));
            Swipe(app,"Grove.Barcode",-1);
            Assert.Null(club.FindViewById("Grove.Barcode"));
            app.RequireView("Grove.Offer.Orange.90","checking the offers tab");
            Swipe(app,"Grove.Tab.Rewards",-1);
            Assert.Equal(2, tabs.SelectedIndex);
            Swipe(app,"Grove.Tab.Rewards",1);
            Swipe(app,"Grove.Tab.Rewards",1);
            app.RequireView("Grove.Barcode","returning to the card");
        });
    }

    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void CalculatorTabs(TestRuntimeVariant variant)
    {
        using var app = Start(variant, nameof(CalculatorTabs));
        app.Run(() =>
        {
            app.Prepare();
            var calculator = app.Open<Xui.Apps.DemoApp.Pages.Calculator.CalculatorExample>("Calculator");
            TouchTap(app, "Calculator.Scientific", -8);
            app.RequireView("Calculator.sin", "switching modes with a touch tap");
            TouchTap(app, "Calculator.Simple", 8);
            Swipe(app,"Calculator.Result",-1);
            app.RequireView("Calculator.sin","checking the scientific keypad");
            Swipe(app,"Calculator.Result",1);
            Assert.Null(calculator.FindViewById("Calculator.sin"));
        });
    }

    private static TestSinglePageApp<Application, MainWindow> Start(TestRuntimeVariant variant, string name) =>
        IntegrationRuntimeVariants.CreateApp<Application, MainWindow>((1280,860), variant,
            Path.Combine(Path.GetTempPath(),"xui-business-tests","Tests.cs"),name);

    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void Pickup(TestRuntimeVariant variant)
    {
        using var app = Start(variant, nameof(Pickup));
        app.Run(() =>
        {
            app.Prepare();
            app.Open<ParcelDelivery>("ParcelDelivery");
            var back = variant == TestRuntimeVariant.Desktop ? "Parcel.Back" : "Back";
            TouchTap(app,"Parcel.Order.PD826392");
            app.Tap("Parcel.Arrive");
            app.Tap("Parcel.Pass");
            app.Tap("Parcel.Collect");
            Assert.Null(app.Window.RootView.FindViewById("Parcel.Pass"));
            app.Tap(back);
            TouchTap(app,"Parcel.Order.PD359107", -8);
            app.RequireView("Parcel.Pass","checking the other parcel is still ready");
            app.Tap(back);
            app.Tap("Parcel.Order.PD108433");
            Assert.Null(app.Window.RootView.FindViewById("Parcel.Pass"));
            app.Tap(back);
            app.Tap("Parcel.Order.PD826392");
            Assert.Null(app.Window.RootView.FindViewById("Parcel.Arrive"));
            Assert.Null(app.Window.RootView.FindViewById("Parcel.Pass"));
        });
    }

    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void Reserve(TestRuntimeVariant variant)
    {
        using var app = Start(variant, nameof(Reserve));
        app.Run(() =>
        {
            app.Prepare();
            var hotel = app.Open<Reservations>("Reservations");
            app.Tap("Dining.Place.0");
            if (variant != TestRuntimeVariant.Desktop)
                Assert.Null(hotel.FindViewById("Dining.Book"));
            app.Tap("Dining.Book");
            var back = variant == TestRuntimeVariant.Desktop ? "Dining.Back" : "Back";
            app.Tap(back);
            app.Tap(back);
            app.Tap("Dining.Place.0");
            app.Tap("Dining.Book");
            app.Tap("Dining.Party.1");
            app.Tap("Dining.Table.1");
            app.Tap("Dining.Confirm");
            app.Tap(back);
            app.RequireView("Dining.Reservation.0","showing today's booking");
            app.Tap("Dining.Place.1");
            app.Tap("Dining.Book");
            app.Tap("Dining.Day.0");
            app.Tap("Dining.Table.1");
            Assert.Null(app.Window.RootView.FindViewById("Dining.Confirm"));
            app.Tap("Dining.Day.1");
            app.Tap("Dining.Table.2");
            app.Tap("Dining.Confirm");
            app.Tap(back);
            app.RequireView("Dining.Reservation.1","showing tomorrow's booking");
            app.Tap("Dining.Reservation.0");
            app.Tap("Dining.Cancel");
            Assert.Null(app.Window.RootView.FindViewById("Dining.Reservation.0"));
            app.Tap("Dining.Reservation.1");
            app.Tap("Dining.Cancel");
            Assert.Null(app.Window.RootView.FindViewById("Dining.Reservation.1"));
            app.RequireView("Dining.Place.0","checking the restaurant list after cancellation");
        });
    }

    [Theory, MemberData(nameof(IntegrationRuntimeVariants.All), MemberType = typeof(IntegrationRuntimeVariants))]
    public void AdjustRoom(TestRuntimeVariant variant)
    {
        using var app = Start(variant, nameof(AdjustRoom));
        app.Run(() =>
        {
            app.Prepare();
            var home = app.Open<SmartHome>("SmartHome");
            app.Tap("Home.Room.0");
            Swipe(app,"Home.Lamp",-1);
            Assert.Equal(19,home.TargetTemperature);
            Swipe(app,"Home.Lamp",1);
            Assert.Equal(22,home.TargetTemperature);
            TouchTap(app, "Home.Room.1", 8);
            app.Tap("Home.Climate.2");
            Assert.Equal(20,home.TargetTemperature);
            TouchTap(app, "Home.Lamp", -8);
            Assert.Equal(0,home.Brightness);
            var view=app.Reveal("Home.Light");
            var center=TestSinglePageApp<Application,MainWindow>.ViewCenter(view);
            app.PointerDown(center);
            app.PointerMove(center+new Vector(18,0));
            app.PointerMove(center+new Vector(76,0));
            app.PointerUp(center+new Vector(76,0));
            Assert.InRange(home.Brightness,60,100);
            var wheel = app.Reveal("Home.Wheel");
            var shade = TestSinglePageApp<Application,MainWindow>.ViewCenter(wheel);
            app.PointerDown(shade);
            Assert.Equal(50,home.Brightness);
            app.PointerMove(shade+new Vector(-50,-76));
            Assert.Equal(100,home.Brightness);
            app.PointerMove(shade+new Vector(-50,76));
            Assert.Equal(0,home.Brightness);
            app.PointerUp(shade+new Vector(-50,76));
            app.Tap("Home.Lamp");
            Assert.Equal(100,home.Brightness);
            app.Tap("Home.Scene.1");
            Assert.Equal((20,0),(home.Brightness,home.BlindsOpen));
            app.Tap("Home.Room.0");
            Assert.Equal((80,70),(home.Brightness,home.BlindsOpen));
        });
    }
}
