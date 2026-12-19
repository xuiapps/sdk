using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp.Example;

public class WeightInspectionTest
{
    [Theory]
    [InlineData(18, 90, 0)]
    [InlineData(20, 90, 255)]
    [InlineData(20, 20, 0)]
    [InlineData(19, 30, 64)]
    [InlineData(18.5, 25, 6)]
    [InlineData(20, 40, 255)]
    [InlineData(20, 65, 255)]
    [InlineData(20, 10, 0)]
    public void EyeAndIncidenceUseMultipliedSmoothstepRamps(float distance, float degrees, int expected)
    {
        float a = degrees * MathF.PI / 180;
        var normal = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
        var weights = RawDepthPoints.Weights([default], [normal], new(distance, 0, 0), new(-50, 0, 0), new(0, 0, 250));
        Assert.InRange((int)weights[0], Math.Max(0, expected - 1), Math.Min(255, expected + 1));
    }

    [Fact]
    public void SideShotsKeepOnlyNearHalfAtFullConfidenceInTheEyeFrame()
    {
        var mid = new Vector3(10, -5, 6);
        var across = new Vector3(-.8f, .6f, 0);
        var ridge = mid + new Vector3(0, 0, 30);
        Vector3[] points = [ridge - 8 * across, ridge, ridge + 8 * across];
        RawDepthShot Shot(int yaw) => new(points, [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
            mid - 32 * across, mid + 32 * across, mid + Vector3.UnitZ * 250, new(yaw, 0));
        Assert.Equal(new byte[] { 255, 255, 255 }, Shot(3).Weights);
        Assert.Equal(new byte[] { 255, 255, 0 }, Shot(-32).Weights);
        Assert.Equal(new byte[] { 0, 255, 255 }, Shot(36).Weights);
    }

    [Theory]
    [InlineData(-35, "Left")]
    [InlineData(35, "Right")]
    public void SideScanInspectionShowsTheFarHalfAtZeroConfidence(int yaw, string name)
    {
        var face = SyntheticShot();
        var shot = new RawDepthShot(face.Points, face.Normals, face.LeftEye, face.RightEye,
            face.Camera, new(yaw, 0), face.NeighborhoodSupport);
        Assert.Contains((byte)255, shot.Weights);
        for (int i = 0; i < shot.Points.Length; i++)
            Assert.Equal(shot.Points[i].X * yaw < 0 ? (byte)0 : face.Weights[i], shot.Weights[i]);
        var view = new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [shot], shot.Center);
        view.SelectCloud(0);
        var doc = new SVGDocument { Content = view, Size = (384, 216), FontUris = Xui.Core.Fonts.Inter.URIs };
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, $"RawDepthWeights{name}.png"));
        doc.WritePng(png);
    }

    internal static RawDepthShot SyntheticShot(int step = 1)
    {
        const int w = 151, h = 131;
        var depth = new float[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = x - 75, v = 65 - y;
            float oval = 1 - u * u / 4900 - v * v / 4225;
            if (oval <= 0) continue;
            float ridge = 22 * MathF.Exp(-u * u / 80 - v * v / 440);
            float eye = 10 * MathF.Exp(-MathF.Pow(Math.Abs(u) - 32, 2) / 75 - v * v / 40);
            depth[y * w + x] = .25f - (15 * MathF.Sqrt(oval) + ridge - eye) / 1000;
        }
        return RawDepthPoints.Read(depth, w, h, w, new(w, h), new(250, 250), new(75, 65), default, [],
            Matrix4x4.CreateTranslation(0, 0, .25f), new(-32, 0, 0), new(32, 0, 0), step: step);
    }

    [Fact]
    public void RegistrationRecoversGeometryEvenWhenAllPaintWeightsAreZero()
    {
        var anchor = SyntheticShot();
        var delta = new Vector3(1, -2, 1);
        var zeroNormals = new Vector3[anchor.Points.Length];
        var moved = anchor.Points.Select(p => p + delta).ToArray();
        RawDepthShot Shot(Vector3[] points) => new(points, zeroNormals, anchor.LeftEye, anchor.RightEye, anchor.Camera, default);
        var side = Shot(moved);
        var reference = Shot(anchor.Points);
        Assert.All(side.Weights, w => Assert.Equal(0, w));
        Assert.All(reference.Weights, w => Assert.Equal(0, w));
        var fit = PointCloudAlignment.AlignCaptures([side, reference], 1)[0];
        Assert.True(fit.Accepted);
        float mean = anchor.Points.Average(p => Vector3.Distance(Vector3.Transform(p + delta - anchor.Center, fit.At(1)) + anchor.Center, p));
        Assert.InRange(mean, 0, 1);
    }

    [Fact]
    public void SavedScanRoundTripsCaptureGeometryAndReopensWithIdenticalWeights()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.xuiscan");
        try
        {
            var shot = SyntheticShot();
            RawScanFile.Save(path, [shot, shot]);
            var loaded = RawScanFile.Load(path);
            Assert.Equal(2, loaded.Length);
            Assert.Equal(shot.Points, loaded[1].Points);
            Assert.Equal(shot.Normals, loaded[1].Normals);
            Assert.Equal(shot.Weights, loaded[1].Weights);
            Assert.Equal(shot.Camera, loaded[1].Camera);
            Assert.False(loaded[1].Grid!.Estimated);
            Assert.Equal(shot.Grid!.Pixels, loaded[1].Grid!.Pixels);
            Assert.Equal(shot.Grid.Forward, loaded[1].Grid!.Forward);
            Assert.Equal(CloudSmoothing.Apply(shot, 2), CloudSmoothing.Apply(loaded[1], 2));
            RawScanFile.Save(path, [shot]);
            Assert.Single(RawScanFile.Load(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SingleCloudInspectionRendersWeightsOnLandscapeCanvas()
    {
        var shot = SyntheticShot();
        Assert.Contains((byte)0, shot.Weights);
        Assert.Contains((byte)255, shot.Weights);
        Assert.Contains(shot.Weights, w => w is > 80 and < 175);
        var view = new RawPointCloudView(new SoftwareImagePipeline().CreateImage(), [shot], shot.Center);
        view.SelectCloud(0);
        var doc = new SVGDocument { Content = view, Size = (384, 216), FontUris = Xui.Core.Fonts.Inter.URIs };
        using var png = File.Create(Path.Combine(AppContext.BaseDirectory, "RawDepthWeights.png"));
        doc.WritePng(png);
    }
}
