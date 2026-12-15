using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.Archery;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp;

public class ArcherRangeTest
{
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

    [Fact]
    public void ImpactLeavesOneMarkedTargetAndFiveArrows()
    {
        var game = new RangeGame();
        game.Shoot(new(8, 4.5f));
        for (int i = 0; i < 245; i++) game.Step();
        Assert.Equal(1, game.Score);
        var page = new ArcherRange(game);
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
        Assert.Contains("5 arrows", labels);
        Assert.Contains("1 / 3", labels);
        svg.Save(Path.Combine(AppContext.BaseDirectory, "ArcherRange.Impact.svg"));
    }
}
