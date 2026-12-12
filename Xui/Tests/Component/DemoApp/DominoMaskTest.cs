using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Tests.DemoApp.Example;

public class DominoMaskTest
{
    [Theory]
    [InlineData(39, 38)]  // Forehead between the T and the temple.
    [InlineData(34, -27)] // Cheek below the eye.
    [InlineData(40, -4)]  // Lower lid.
    [InlineData(18, -1)]  // Inner eye rim.
    public void RetainsAdditionalCoverageOnBothHalves(int x, int y)
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Assert.Equal(DominoMask.Region.Coverage, mask.RegionAt(new(x, y, 22)));
        Assert.Equal(DominoMask.Region.Coverage, mask.RegionAt(new(-x, y, 22)));
    }

    [Theory]
    [InlineData(0, 52)]
    [InlineData(60, 39)]
    [InlineData(67, -28)]
    [InlineData(36, -34)]
    [InlineData(0, -45)]
    public void ClipsAllRegionsAtTheTracedPerimeter(int x, int y)
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Assert.Equal(DominoMask.Region.Outside, mask.RegionAt(new(x, y, 22)));
        Assert.Equal(DominoMask.Region.Outside, mask.RegionAt(new(-x, y, 22)));
    }

    [Fact]
    public void SeparatesFrontalTAndTempleEdgesFromNoseAndEyeOpenings()
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Assert.Equal(DominoMask.Region.Front, mask.RegionAt(new(0, -8, 24)));
        Assert.Equal(DominoMask.Region.Transition, mask.RegionAt(new(22, 14, 5)));
        Assert.Equal(DominoMask.Region.LeftTurn, mask.RegionAt(new(-52, -10, 4)));
        Assert.Equal(DominoMask.Region.RightTurn, mask.RegionAt(new(52, -10, 4)));
        Assert.Equal(DominoMask.Region.Front, mask.RegionAt(new(30, 42, 4)));
        Assert.Equal(DominoMask.Region.Nose, mask.RegionAt(new(0, -34, 48)));
        Assert.Equal(DominoMask.Region.Nose, mask.RegionAt(new(17, -34, 32)));
        Assert.Equal(DominoMask.Region.LeftTurn, mask.RegionAt(new(-66, 10, -40)));
        Assert.Equal(DominoMask.Region.RightTurn, mask.RegionAt(new(66, -22, -40)));
        foreach (var vertex in new Vector3[] { new(0, 60, 4), new(0, -65, 2) })
            Assert.Equal(DominoMask.Region.Outside, mask.RegionAt(vertex));
        Vector3[] mesh = [new(0, -8, 24), new(0, -65, 2), new(8, 2, 22), new(0, -34, 48)];
        var selected = mask.Select(mesh, [0, 2, 3, 0, 1, 2]);
        Assert.Equal(new[] { 0, 2, 3 }, selected.Vertices);
        Assert.Equal(new[] { DominoMask.Region.Front, DominoMask.Region.Front, DominoMask.Region.Nose }, selected.Regions);
        Assert.Equal(new short[] { 0, 1, 2 }, selected.Triangles);
    }
}
