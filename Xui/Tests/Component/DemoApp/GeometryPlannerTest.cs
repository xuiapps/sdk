using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Math2D;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Test.Actual;

namespace Xui.Tests.DemoApp.Example;

public class GeometryPlannerTest
{
    private static readonly Vector3 Left = new(-32, 0, 0), Right = new(32, 0, 0);

    private static Vector3[] Face(bool partial = false)
    {
        var points = new List<Vector3>();
        for (int y = -53; y <= 67; y++)
        for (int x = -75; x <= 75; x++)
        {
            if (x * x / 5700f + y * y / 4900f > 1 || (x < -29 && y is >= -32 and <= -24) ||
                (partial && y is >= -18 and <= -14)) continue;
            float down = Math.Max(0, -y);
            float ridgeX = Math.Min(8, down / 4);
            float ridgeZ = 8 + Math.Max(0, 25 - Math.Abs(32 - down) * .8f);
            float z = 12 - x * x / 500f + ridgeZ * MathF.Exp(-MathF.Pow(x - ridgeX, 2) / 70);
            points.Add(new(x, y, z));
        }
        return points.ToArray();
    }

    [Fact]
    public void SectionsUseEyeAxesAndAlignedSamplesAndFollowAnAsymmetricTip()
    {
        var data = Face();
        var rotate = Matrix4x4.CreateRotationZ(.18f);
        var origin = new Vector3(3, -4, 6);
        Vector3 Head(Vector3 p) => Vector3.Transform(p, rotate) + origin;
        var offset = new Vector3(6, -2, 1);
        var plan = FaceGeometryPlan.Build(Head(Left), Head(Right),
            [data.Where(p => p.X < -10).Select(Head).ToArray(),
             data.Where(p => p.X >= -10).Select(p => Head(p) + offset).ToArray()],
            [Matrix4x4.Identity, Matrix4x4.CreateTranslation(-offset)]);
        Assert.InRange(Vector3.Distance(plan.ToHead(new(-32, 0, 0)), Head(Left)), 0, .001f);
        Assert.Equal(2, plan.LeftSection.Length);
        Assert.Single(plan.RightSection);
        Assert.All(plan.LeftSection.SelectMany(s => s), p => Assert.Equal(-32f, p.X, 3));
        Assert.All(plan.EyeLevel.SelectMany(s => s), p => Assert.Equal(0f, p.Y));
        Assert.InRange(plan.Ridge[0].X, -2, 2);
        Assert.Equal(plan.Ridge[^1], plan.Tip);
        Assert.InRange(plan.Tip!.Value.X, 6, 10);
        Assert.InRange(plan.Tip.Value.Y, -34, -30);
        Assert.InRange(plan.Tip.Value.Z, 41, 46);
    }

    [Fact]
    public void MissingRowsLeaveAPartialTraceAndNoInventedTip()
    {
        var plan = FaceGeometryPlan.Build(Left, Right, [Face(true)], [Matrix4x4.Identity]);
        Assert.NotEmpty(plan.Ridge);
        Assert.Null(plan.Tip);
        Assert.True(plan.Ridge[^1].Y > -15);
        var empty = FaceGeometryPlan.Build(Left, Right, [[]], [Matrix4x4.Identity]);
        Assert.Empty(empty.Ridge);
        Assert.Empty(empty.EyeLevel);
        Assert.Empty(empty.UpperRidge);
        Assert.Null(empty.ClosestToEyes);
    }

    private static Vector3[] OffsetBridge(bool foreheadGap = false)
    {
        var points = Face().Where(p => p.Y <= 0).Select(p =>
            p + new Vector3(6, 0, 10) * Math.Clamp(1 + p.Y / 32, 0, 1)).ToList();
        for (int y = 2; y <= 66; y += 2)
        for (int x = -74; x <= 74; x += 2)
        {
            if (x * x / 5700f + y * y / 4900f > 1 || foreheadGap && y is >= 12 and <= 16) continue;
            float z = 29 - .8f * Math.Min(y, 20) - x * x / 500f;
            points.Add(new(x - .25f, y, z));
            points.Add(new(x + .25f, y, z));
        }
        return points.ToArray();
    }

    [Fact]
    public void UpperTraceCentersAtTenMillimetersAndMarkerLiesInsideTheClosestSegment()
    {
        var plan = FaceGeometryPlan.Build(Left, Right, [OffsetBridge()], [Matrix4x4.Identity]);
        var upper = Assert.Single(plan.UpperRidge);
        Assert.Equal(plan.Ridge[0], upper[0]);
        Assert.InRange(upper[0].X, 4, 8);
        Assert.InRange(upper.Single(p => p.Y == 6).X, .1f, upper[0].X - .1f);
        Assert.All(upper.Where(p => p.Y >= 10), p => Assert.Equal(0f, p.X));
        Assert.Equal(66f, upper[^1].Y);
        // Above +10 mm the measured section is x = 0, z = 29 - 0.8y.
        float y = .8f * 29 / (1 + .8f * .8f);
        Assert.InRange(Vector3.Distance(plan.ClosestToEyes!.Value, new(0, y, 29 - .8f * y)), 0, .001f);
        Assert.Equal(plan.Ridge[^1], plan.Tip);
    }

    [Fact]
    public void UpperTraceResumesAfterMissingRowsWithoutPlacingAMarkerInTheGap()
    {
        var plan = FaceGeometryPlan.Build(Left, Right, [OffsetBridge(true)], [Matrix4x4.Identity]);
        Assert.Equal(2, plan.UpperRidge.Length);
        Assert.Equal(10f, plan.UpperRidge[0][^1].Y);
        Assert.Equal(18f, plan.UpperRidge[1][0].Y);
        Assert.Equal(66f, plan.UpperRidge[1][^1].Y);
        Assert.True(plan.ClosestToEyes!.Value.Y is <= 10 or >= 18);
    }

    [Fact]
    public void PlannerRendersEyeSectionsAndRidgeDuringRotation()
    {
        var points = OffsetBridge();
        var shot = new RawDepthShot(points, Enumerable.Repeat(Vector3.UnitZ, points.Length).ToArray(),
            Left, Right, new(0, 0, 250), default);
        var cloud = new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [shot], shot.Center);
        var page = new GeometryPlannerExample(cloud);
        page.Show(FaceGeometryPlan.Build(Left, Right, [points], [Matrix4x4.Identity]));
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        using var window = new Window(services) { DisplayArea = new(0, 0, 390, 430), Content = new Border { Content = page, BackgroundColor = Colors.White } };
        var doc = new SVGDocument { Content = window.RootView, Size = (390, 430), FontUris = Xui.Core.Fonts.Inter.URIs };
        var front = doc.ToSVG();
        Assert.Contains("mm right", front);
        Assert.Contains("#FFAA43", front);
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerFront.png"))) doc.WritePng(png);
        void Touch(TouchPhase phase, Point p)
        {
            var e = new TouchEventRef([new Touch { Index = 1, Phase = phase, Position = p }]);
            window.OnTouch(ref e);
        }
        var a = cloud.LocalToGlobal(cloud.Frame.Center);
        var b = new Point(a.X + cloud.Frame.Width / 4, a.Y);
        Touch(TouchPhase.Start, a); Touch(TouchPhase.Move, b); Touch(TouchPhase.End, b);
        Assert.Equal(45, (double)cloud.Yaw, 3);
        Assert.NotEqual(front, doc.ToSVG());
        using var profile = File.Create(Path.Combine(AppContext.BaseDirectory, "GeometryPlannerTurn.png"));
        doc.WritePng(profile);
    }
}
