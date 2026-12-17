using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.Archery;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class ArcherRangeTest
{
    [Fact]
    public void ForkliftCarriesAnUnattachedLoadUpTheRamp()
    {
        var game = new RangeGame(RangeLevel.LoadingRamp);
        var yard = game.Yard!;
        yard.SetLift(1);
        for (int i = 0; i < 300; i++) game.Step();
        yard.SetLift(0);
        yard.Drive(1);
        for (int i = 0; i < 3600 && yard.LoadX < 18 && !yard.Lost; i++) game.Step();
        Assert.InRange(yard.LoadX, 18, 19);
        CaptureImpact(game, "LIFT", "FWD", "Carry");
        yard.Drive(0);
        yard.SetLift(-1);
        for (int i = 0; i < 960; i++) game.Step();
        Assert.True(yard.Delivered);
        CaptureImpact(game, "Delivery accepted. Ready for the next shift!", "Reset", "Delivered");
    }

    [Fact]
    public void CartWaitsForSignalThenCrossesEveryFlag()
    {
        var game = new RangeGame(RangeLevel.Cart);
        game.Shoot(new(1, -3));
        for (int i = 0; i < 500; i++) game.Step();
        Assert.Equal(0, game.Score);
        Assert.InRange(game.CartPosition!.Value.X, 6.6f, 6.8f);
        game.Shoot(new(16, 4.8f));
        int flags = 0;
        for (int i = 0; i < 2400 && !game.Finished; i++)
        {
            game.Step();
            Assert.InRange(game.Score - flags, 0, 1);
            flags = game.Score;
        }
        Assert.Equal(3, flags);
        Assert.True(game.Cleared);
        Assert.Equal(2, game.Shots);
    }

    [Fact]
    public void DemoUsesTheModernPhysicsAssembly()
    {
        var references = typeof(RangeGame).Assembly.GetReferencedAssemblies();
        Assert.Contains(references, reference => reference.Name == "Xui.Physics.Box2D");
        Assert.DoesNotContain(references, reference => reference.Name == "Xui.Physics.Box2DLite");
    }

    [Fact]
    public void WorkshopSuspendedTargetsCanBeHit()
    {
        var game = new RangeGame(RangeLevel.Workshop);
        foreach (var shot in new System.Numerics.Vector2[] { new(7.6f, 5.05f), new(12, 7.52f), new(20.24f, 4.4f) })
        {
            game.Shoot(shot);
            for (int i = 0; i < 540; i++) game.Step();
            Assert.Equal(game.Shots, game.Score);
        }
        Assert.True(game.Finished);
    }

    [Fact]
    public void SixMissesEndRound()
    {
        var game = new RangeGame();
        for (int shot = 0; shot < 6; shot++)
        {
            game.Shoot(new(1, -2));
            for (int i = 0; i < 1000; i++) game.Step();
        }
        Assert.Equal(0, game.Score);
        Assert.True(game.Finished);
        game.Shoot(new(12, 4));
        Assert.Equal(6, game.Shots);
    }

    [Fact]
    public void ArrowsCanStrikeAllThreeTargets()
    {
        var game = new RangeGame();
        // One-second ballistic arcs to the three different elevations.
        for (int target = 0; target < 3; target++)
        {
            game.Shoot(new(8 + 4.5f * target, 4.5f + 1.6f * target));
            for (int i = 0; i < 600; i++) game.Step();
            Assert.Equal(target + 1, game.Score);
        }
        Assert.True(game.Finished);
    }

    [Theory]
    [InlineData(RangeLevel.Orchard)]
    [InlineData(RangeLevel.Workshop)]
    public void ImpactLeavesOneMarkedTargetAndFiveArrows(RangeLevel level)
    {
        var game = new RangeGame(level);
        game.Shoot(level == RangeLevel.Orchard ? new(8, 4.5f) : new(12, 7.52f));
        for (int i = 0; i < 245; i++) game.Step();
        Assert.Equal(1, game.Score);
        CaptureImpact(game, "5 arrows", "1 / 3");
    }

    [Fact]
    public void SiegeTransmitsImpactAndCanBeCleared()
    {
        var game = new RangeGame(RangeLevel.Siege);
        for (int i = 0; i < 120; i++) game.Step();
        Assert.Equal(0, game.Score);
        game.Shoot(new(16, .2f));
        for (int i = 0; i < 192; i++) game.Step();
        Assert.Equal(1, game.Score);
        CaptureImpact(game, "5 stones", "1 / 3");
        for (int i = 192; i < 1200; i++) game.Step();
        Assert.Equal(3, game.Score);
        Assert.True(game.Finished);
    }

    [Theory]
    [InlineData(16f, .2f, true)]
    [InlineData(3f, 10f, false)]
    public void QuarryProtectsTheSlatePockets(float vx, float vy, bool clean)
    {
        var game = new RangeGame(RangeLevel.Quarry);
        for (int i = 0; i < 300; i++) game.Step();
        game.Shoot(new(vx, vy));
        for (int i = 0; i < 192; i++) game.Step();
        if (clean) CaptureImpact(game, "5 stones", "1 / 3");
        for (int i = 192; i < 1500; i++) game.Step();
        Assert.True(game.Finished);
        Assert.Equal(clean, game.Cleared);
        Assert.Equal(!clean, game.QuarryDisturbed);
    }

    [Fact]
    public void SwitchyardOpensThreeGatesInOneFlight()
    {
        var game = new RangeGame(RangeLevel.Switchyard);
        CaptureImpact(game, "6 arrows", "0 / 3", "Before");
        game.Shoot(new(16, 4.8f));
        for (int i = 0; i < 100; i++) game.Step();
        Assert.Equal(1, game.Score);
        CaptureImpact(game, "5 arrows", "1 / 3");
        for (int i = 100; i < 400; i++) game.Step();
        Assert.True(game.Cleared);
        Assert.InRange(game.GateTravel(0), 5.19f, 5.22f);
        Assert.InRange(game.GateTravel(1), 5.19f, 5.22f);
        Assert.InRange(game.GateTravel(2), 4f, 4.4f);
        CaptureImpact(game, "5 arrows", "3 / 3", "Cleared");
    }

    [Fact]
    public void BankShotRequiresARailBounceToScore()
    {
        var game = new RangeGame(RangeLevel.Bank);
        game.Shoot(new(12, 0));
        for (int i = 0; i < 1000; i++) game.Step();
        Assert.Equal(0, game.Score);
        for (int i = 0; i < 3; i++)
        {
            game.Shoot(new(8 + 4 * i, 8));
            for (int tick = 0; tick < 480; tick++) game.Step();
            Assert.Equal(i + 1, game.Score);
        }
        Assert.True(game.Cleared);
        CaptureImpact(game, "2 stones", "3 / 3");
    }

    [Fact]
    public void NeedleGateClipsAGrazingStoneThenAllowsThreeCleanShots()
    {
        var game = new RangeGame(RangeLevel.Needle);
        game.Shoot(new(16, 3.55f));
        for (int i = 0; i < 300; i++) game.Step();
        Assert.True(game.ClippedGate);
        Assert.Equal(0, game.Score);
        for (int i = 0; i < 3; i++)
        {
            game.Shoot(new(16, -1.4f + 1.8f * i));
            for (int tick = 0; tick < 300; tick++) game.Step();
            Assert.False(game.ClippedGate);
            Assert.Equal(i + 1, game.Score);
        }
        Assert.True(game.Cleared);
    }

    private static void CaptureImpact(RangeGame game, string ammunition, string score, string state = "Impact")
    {
        PhysicsGamePage page = game.Level is RangeLevel.LoadingRamp or RangeLevel.ParcelRelay or RangeLevel.FreightDock or RangeLevel.SignalWorks
                ? new ForkliftPro(game) : new ArcherRange(game);
        var size = new Size(720, 450);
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
        var labels = svg.Descendants().Where(e => e.Name.LocalName == "text").Select(e => e.Value);
        Assert.Contains(ammunition, labels);
        Assert.Contains(score, labels);
        if (game.Level == RangeLevel.Switchyard)
        {
            var gates = svg.Descendants().Where(e => e.Name.LocalName == "rect" &&
                string.Equals((string?)e.Attribute("fill"), "#855840", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(4, gates.Count());
        }
        svg.Save(Path.Combine(AppContext.BaseDirectory, $"ArcherRange.{game.Level}.{state}.svg"));
    }
}
