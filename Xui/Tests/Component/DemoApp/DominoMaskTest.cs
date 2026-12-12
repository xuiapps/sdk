using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Tests.DemoApp.Example;

public class DominoMaskTest
{
    [Fact]
    public void ExpandsBothNasalWallsOneLateralEdgeAndKeepsTheRidgeFrontal()
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Vector3[] mesh = [new(0,-18,40), new(12,-18,38), new(19,-18,32), new(25,-18,28),
            new(-12,-18,38), new(-19,-18,32), new(-25,-18,28)];
        var selected = mask.Select(mesh, [0,1,2, 0,2,3], mesh);
        Assert.Equal(new[] { DominoMask.Region.NoseRidge, DominoMask.Region.RightTurnNose,
            DominoMask.Region.RightTurnNose, DominoMask.Region.Front, DominoMask.Region.LeftTurnNose,
            DominoMask.Region.LeftTurnNose, DominoMask.Region.Front }, selected.Regions);
        Assert.Equal(DominoMask.Region.Front, mask.RegionAt(new(31, -15, 20)));
        Assert.True(DominoMask.AcceptsDepth(DominoMask.Region.LeftTurnNose, 0.25f, 0.222f));
        Assert.False(DominoMask.AcceptsDepth(DominoMask.Region.LeftTurnNose, 0.25f, 0.32f));
    }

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
    [InlineData(0, 74)]
    [InlineData(60, 39)]
    [InlineData(74, 20)]
    public void FullForeheadExtendsToMeshEdgeAsAdditionalCoverage(int x, int y)
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Assert.Equal(DominoMask.Region.Coverage, mask.RegionAt(new(x, y, 22)));
        Assert.Equal(DominoMask.Region.Coverage, mask.RegionAt(new(-x, y, 22)));
    }

    [Theory]
    [InlineData(67, -28)]
    [InlineData(36, -34)]
    [InlineData(0, -45)]
    public void ClipsAtTheLowerPerimeter(int x, int y)
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Assert.Equal(DominoMask.Region.Outside, mask.RegionAt(new(x, y, 22)));
        Assert.Equal(DominoMask.Region.Outside, mask.RegionAt(new(-x, y, 22)));
    }

    [Theory]
    [InlineData("front", 271, "front", 271)]
    [InlineData("left-turn", 655, "right-turn", 941)]
    public void DiagramPolygonsAndCaptureZonesMatchAcrossReflection(string first, int axis, string second, int otherAxis)
    {
        static string DiagramPath([CallerFilePath] string source = "") =>
            Path.Combine(Path.GetDirectoryName(source)!, "FaceScan", "NeutralFaceRegions.svg");
        var svg = XDocument.Load(DiagramPath());
        string[] Polygons(string view, int origin, bool reflect)
        {
            var group = svg.Descendants().Single(e => (string?)e.Attribute("id") == view);
            return group.Elements().Select(polygon =>
            {
                string? region = (string?)polygon.Attribute("class");
                if (reflect) region = region switch { "LeftTurn" => "RightTurn", "RightTurn" => "LeftTurn", _ => region };
                var vertices = polygon.Attribute("points")!.Value.Split(' ').Select(point =>
                {
                    var xy = point.Split(',');
                    decimal x = decimal.Parse(xy[0], CultureInfo.InvariantCulture) - origin;
                    return FormattableString.Invariant($"{(reflect ? -x : x):0.0},{xy[1]}");
                });
                return region + " " + string.Join(" ", vertices.Order(StringComparer.Ordinal));
            }).Order(StringComparer.Ordinal).ToArray();
        }
        var original = Polygons(first, axis, false);
        Assert.NotEmpty(original);
        Assert.Equal(original, Polygons(second, otherAxis, true));
    }

    [Fact]
    public void AsymmetricLiveBrowsAndCheeksKeepMatchedVertexMembership()
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Vector3[] neutral = [new(-52, 0, 10), new(34, -26, 22), new(0, -34, 48),
            new(52, 0, 10), new(-30, 48, 16), new(-34, -26, 22), new(30, 48, 16)];
        var live = (Vector3[])neutral.Clone();
        live[4].Y += 7;
        live[6].Y -= 7;
        live[1].Y -= 6;
        Assert.NotEqual(mask.RegionAt(live[4]), mask.RegionAt(live[6]));
        Assert.NotEqual(mask.RegionAt(live[1]), mask.RegionAt(live[5]));
        var selected = mask.Select(live, [], neutral);
        var labels = new DominoMask.Region[live.Length];
        for (int i = 0; i < selected.Vertices.Length; i++)
            labels[selected.Vertices[i]] = selected.Regions[i];
        Assert.Equal(DominoMask.Region.LeftTurn, labels[0]);
        Assert.Equal(DominoMask.Region.RightTurn, labels[3]);
        Assert.Equal(labels[4], labels[6]);
        Assert.Equal(DominoMask.Region.Coverage, labels[1]);
        Assert.Equal(labels[1], labels[5]);
        Assert.Equal(DominoMask.Region.NoseRidge, labels[2]);
    }

    [Fact]
    public void SeparatesFrontalTAndTempleEdgesFromNoseAndEyeOpenings()
    {
        var mask = new DominoMask(new(30, 0, 0), new(-30, 0, 0));
        Assert.Equal(DominoMask.Region.NoseRidge, mask.RegionAt(new(0, -8, 24)));
        Assert.Equal(DominoMask.Region.Transition, mask.RegionAt(new(22, 14, 5)));
        Assert.Equal(DominoMask.Region.LeftTurn, mask.RegionAt(new(-52, -10, 4)));
        Assert.Equal(DominoMask.Region.RightTurn, mask.RegionAt(new(52, -10, 4)));
        Assert.Equal(DominoMask.Region.Front, mask.RegionAt(new(30, 42, 4)));
        Assert.Equal(DominoMask.Region.NoseRidge, mask.RegionAt(new(0, -34, 48)));
        Assert.Equal(DominoMask.Region.RightTurnNose, mask.RegionAt(new(17, -34, 32)));
        Assert.Equal(DominoMask.Region.LeftTurn, mask.RegionAt(new(-66, 10, -40)));
        Assert.Equal(DominoMask.Region.RightTurn, mask.RegionAt(new(66, -22, -40)));
        foreach (var vertex in new Vector3[] { new(75, 0, 4), new(0, -65, 2) })
            Assert.Equal(DominoMask.Region.Outside, mask.RegionAt(vertex));
        Vector3[] mesh = [new(0, -8, 24), new(0, -65, 2), new(8, 2, 22), new(0, -34, 48)];
        var selected = mask.Select(mesh, [0, 2, 3, 0, 1, 2], mesh);
        Assert.Equal(new[] { 0, 2, 3 }, selected.Vertices);
        Assert.Equal(new[] { DominoMask.Region.NoseRidge, DominoMask.Region.NoseRidge, DominoMask.Region.NoseRidge }, selected.Regions);
        Assert.Equal(new short[] { 0, 1, 2 }, selected.Triangles);
    }
}
