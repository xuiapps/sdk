using Xui.Apps.DemoApp.Pages.Business;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;

namespace Xui.Tests.DemoApp;

public class BusinessAppsTest
{
    private static void Tap(View app, params string[] ids)
    {
        foreach (var id in ids)
        {
            var control = Assert.IsAssignableFrom<Button>(app.FindViewById(id));
            Assert.NotNull(control.Clicked);
            control.Clicked();
        }
    }

    [Fact]
    public void Delivery() => Storyboard.Verify("ParcelDelivery",360,764,2,4,board =>
    {
        var app = new ParcelDelivery();
        Assert.Null(app.FindViewById("Parcel.Pass"));
        board.Panel("Choose an order",app);
        Tap(app,"Parcel.Order.PD826392");
        board.Panel("Track the van",app);
        Tap(app,"Parcel.Arrive");
        Tap(app,"Parcel.Pass");
        board.Panel("Scan the pickup code",app);
        Tap(app,"Parcel.Collect");
        Assert.Null(app.FindViewById("Parcel.Pass"));
        board.Panel("Review collection",app);
        Tap(app,"Parcel.Back","Parcel.Order.PD359107","Parcel.Pass","Parcel.Back","Parcel.Back","Parcel.Order.PD826392");
        Assert.Null(app.FindViewById("Parcel.Pass"));
    });

    [Fact]
    public void Dinner() => Storyboard.Verify("Reservations",360,764,2,4,board =>
    {
        var app = new Reservations();
        board.Panel("Browse restaurants",app);
        Tap(app,"Dining.Place.1");
        board.Panel("Read the menu",app);
        Tap(app,"Dining.Book","Dining.Table.1","Dining.Party.3","Dining.Table.1");
        Assert.Null(app.FindViewById("Dining.Confirm"));
        Tap(app,"Dining.Day.1","Dining.Time.2","Dining.Table.8");
        Assert.Null(app.FindViewById("Dining.Confirm"));
        Tap(app,"Dining.Table.11");
        board.Panel("Choose a table by the bar",app);
        Tap(app,"Dining.Confirm");
        board.Panel("Check the reservation",app);
        Tap(app,"Dining.Cancel","Dining.Place.0","Dining.Book");
        Assert.Null(app.FindViewById("Dining.Confirm"));
    });

    [Fact]
    public void SharedTemperatureRequiresConsentOnlyForMixedRooms()
    {
        var app = new SmartHome();
        int initial = app.Watts;
        Tap(app,"Home.All.2");
        Assert.Equal(initial,app.Watts);
        Tap(app,"Home.All.Cancel");
        Assert.Equal(initial,app.Watts);
        Tap(app,"Home.All.2","Home.All.Confirm");
        var uniform = app.Watts;
        Tap(app,"Home.All.2");
        Assert.Null(app.FindViewById("Home.All.Confirm"));
        Assert.Equal(uniform+3*65,app.Watts);
        Tap(app,"Home.Room.0");
        var target = app.TargetTemperature;
        for (int i=1;i<3;i++)
        {
            Tap(app,"Home.Room."+i);
            Assert.Equal(target,app.TargetTemperature);
        }
    }

    [Fact]
    public void HouseControls()
    {
        var app = new SmartHome();
        int initial = app.Watts;
        Tap(app,"Home.Vacuum");
        Assert.True(app.VacuumRunning);
        Assert.Equal(initial+45,app.Watts);
        Tap(app,"Home.Water.2");
        Assert.True(app.Watts>initial+45);
        Tap(app,"Home.Mode.0");
        Assert.Equal((0,100),(app.Brightness,app.BlindsOpen));
        Tap(app,"Home.Mode.1","Home.Room.1");
        Assert.Equal((30,0),(app.Brightness,app.BlindsOpen));
        Tap(app,"Home.Mode.0","Home.Back","Home.Lock","Home.Cancel");
        Assert.False(app.Locked);
        Assert.True(app.VacuumRunning);
        Tap(app,"Home.Lock","Home.Confirm");
        Assert.True(app.Locked);
        Assert.False(app.VacuumRunning);
        Assert.Equal(0,app.Watts);
        Tap(app,"Home.Unlock","Home.Room.0");
        for (int i=0;i<3;i++)
        {
            Tap(app,"Home.Room."+i);
            Assert.Equal((0,0),(app.Brightness,app.BlindsOpen));
        }
    }

    [Fact]
    public void Rooms() => Storyboard.Verify("SmartHome",360,1180,2,4,board =>
    {
        var app = new SmartHome();
        board.Panel("Check power and rooms",app);
        Tap(app,"Home.Room.0");
        Tap(app,"Home.Scene.1");
        app.Animate(default,TimeSpan.FromSeconds(1));
        Assert.Equal((20,0,21),(app.Brightness,app.BlindsOpen,app.TargetTemperature));
        board.Panel("Dim the lights for a movie",app);
        Tap(app,"Home.Room.1","Home.Scene.2");
        app.Animate(default,TimeSpan.FromSeconds(1));
        board.Panel("Set the bedroom for sleep",app);
        Tap(app,"Home.Room.2","Home.Climate.2","Home.Lamp","Home.Lamp");
        board.Panel("Warm up the study",app);
        Tap(app,"Home.Room.0");
        Assert.Equal((20,0,21),(app.Brightness,app.BlindsOpen,app.TargetTemperature));
    });
}
