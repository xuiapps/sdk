using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.Asteroids;
using Xui.Core.Abstract.Events;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class AsteroidRunTest
{
    [Fact]
    public void DockServicesShipAndKeepsInventory()
    {
        var game = new Flight(13);
        game.Fit(Mount.Lance);
        Assert.False(game.Owns(Mount.Lance));
        game.Fit(Mount.Shield);
        Assert.Equal(0, game.Credits);
        game.Fit(Mount.Fork);
        game.Launch();
        game.TargetX = game.DockX;
        game.TargetY = 260;
        for (int i = 0; i < 1800 && game.Phase == FlightPhase.Flying; i++) game.Step(1f / 60);
        Assert.Equal(FlightPhase.Hangar, game.Phase);
        Assert.Equal(5, game.Hull);
        Assert.Equal(100, game.Fuel);
        Assert.Equal(100, game.Ammo);
        Assert.True(game.Equipped(Mount.Fork) && game.Equipped(Mount.Shield));
        game.Launch();
        Assert.Equal(2, game.Sector);
        Assert.True(game.DockX > 150);
    }

    [Fact]
    public void MissingStationEndsFlight()
    {
        var game = new Flight(13);
        game.Launch();
        game.TargetX = 247;
        for (int i = 0; i < 2100; i++) game.Step(1f / 60);
        Assert.Equal(FlightPhase.Lost, game.Phase);
        Assert.True(game.Fuel <= 0);
    }

    [Fact]
    public void SentinelInterceptsBeforeAnIncomingBoltHitsTheShip()
    {
        var armed = new Flight(9);
        var bare = new Flight(9);
        bare.Fit(Mount.Sentinel);
        armed.Launch();
        bare.Launch();
        for (int i = 0; i < 1200; i++)
        {
            armed.Step(1f / 60);
            bare.Step(1f / 60);
            foreach (var b in bare.Objects.Where(b => b.Kind is Contact.Bolt or Contact.Missile))
            {
                if (!armed.Objects.Any(s => s.Kind == Contact.Spark && Math.Abs(s.X - b.X) < 2 && Math.Abs(s.Y - b.Y) < 2)) continue;
                Assert.InRange(MathF.Sqrt(MathF.Pow(armed.X - b.X, 2) + MathF.Pow(armed.Y - b.Y, 2)), 10, 65);
                Assert.DoesNotContain(armed.Objects, s => s.Kind == b.Kind && s.X == b.X && s.Y == b.Y);
                return;
            }
        }
        Assert.Fail("Expected the mounted Sentinel to intercept an approaching projectile.");
    }

    [Theory]
    [InlineData(390, 844, 195, 800)]
    [InlineData(844, 390, 640, 340)]
    public void FullFrameLaunchAndSteering(int width, int height, int launchX, int launchY)
    {
        var game = new Flight(9);
        var page = new AsteroidRun(game);
        var size = new Size(width, height);
        using var buffer = new MemoryStream();
        using var ctx = new SvgDrawingContext(size, buffer, Xui.Core.Fonts.Inter.URIs, keepOpen: true);
        var frame = new LayoutFrameContext(default, default, ctx, ctx, default);
        var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
            new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact), new ArrangeConstraints(size, default, (0, 0)));
        LayoutMeasurements measurements = default;
        page.Update(in frame, in update, ref measurements);
        Assert.Equal((float)width / height, game.Width / game.Height, 4);
        Tap(launchX, launchY);
        Assert.Equal(FlightPhase.Flying, game.Phase);
        Tap(width * .86f, height * .9f);
        Assert.Equal(.86f, game.TargetX / game.Width, 4);
        Assert.Equal(.9f, game.TargetY / game.Height, 4);

        void Tap(float x, float y)
        {
            var state = new PointerState((x, y), default, 1, 0, default, 0, 0, 0, PointerType.Touch, default, default);
            var e = new PointerEventRef(PointerEventType.Down, 1, 0, true, state, [], []);
            page.OnPointerEvent(ref e, EventPhase.Bubble);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutfitterAndFlightRender(bool launch)
    {
        var game = new Flight(9);
        var page = new AsteroidRun(game);
        KeyEventRef mount = new() { Key = VirtualKey.D2 };
        page.OnKeyDown(ref mount);
        Assert.True(game.Equipped(Mount.Fork));
        if (launch)
        {
            KeyEventRef enter = new() { Key = VirtualKey.Return };
            page.OnKeyDown(ref enter);
            for (int i = 0; i < 300; i++) game.Step(1f / 60);
            Assert.Contains(game.Objects, b => b.Kind == Contact.Shot);
        }
        var size = new Size(450, 540);
        using var buffer = new MemoryStream();
        using (var ctx = new SvgDrawingContext(size, buffer, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
        {
            var frame = new LayoutFrameContext(default, default, ctx, ctx, default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact), new ArrangeConstraints(size, default, (0, 0)));
            LayoutMeasurements measurements = default;
            page.Update(in frame, in update, ref measurements);
        }
        buffer.Position = 0;
        var svg = XDocument.Load(buffer);
        Assert.Contains(svg.Descendants(), e => e.Name.LocalName == "text" && e.Value.StartsWith(launch ? "AMMO " : "Fork guns"));
        svg.Save(Path.Combine(AppContext.BaseDirectory, launch ? "AsteroidRun.Flight.svg" : "AsteroidRun.Hangar.svg"));
    }
}
