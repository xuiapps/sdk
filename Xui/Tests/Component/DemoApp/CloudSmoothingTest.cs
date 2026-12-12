using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Tests.DemoApp.Example;

public class CloudSmoothingTest
{
    private static RawDepthShot Read(float[] z, int w) =>
        RawDepthPoints.Read(z, w, z.Length / w, w, new(w, z.Length / w), new(250),
            new(w / 2, z.Length / w / 2), default, [], Matrix4x4.CreateTranslation(0, 0, .25f),
            new(-32, 0, 0), new(32, 0, 0));

    [Theory]
    [InlineData(0, 255)]
    [InlineData(1, 223)]
    [InlineData(7, 32)]
    [InlineData(8, 0)]
    public void MissingAndDistantNeighborsReduceTheCenterWeight(int missing, byte expected)
    {
        var z = Enumerable.Repeat(.25f, 49).ToArray();
        for (int i = 0; i < missing; i++) z[i] = i % 2 == 0 ? 0 : .256f;
        var shot = Read(z, 7);
        int center = Array.FindIndex(shot.Points, p => p.LengthSquared() < .0001f);
        Assert.Equal(expected, shot.NeighborhoodSupport[center]);
        Assert.Equal(expected, shot.Weights[center]);
        Assert.Equal(0, shot.NeighborhoodSupport[^1]);
    }

    [Fact]
    public void SmoothingAttenuatesJitterPreservesGapsAndCanBeUndone()
    {
        var z = Enumerable.Repeat(.25f, 225).ToArray();
        z[112] += .001f;
        z[111] = 0;
        var shot = Read(z, 15);
        var raw = shot.Points.ToArray();
        int center = Array.FindIndex(raw, p => p.X == 0 && p.Y == 0);
        var two = CloudSmoothing.Apply(shot, 2);
        var eight = CloudSmoothing.Apply(shot, 8);
        Assert.InRange(-two[center].Z, .01f, .8f);
        Assert.InRange(-eight[center].Z, 0, -two[center].Z);
        Assert.Equal(raw.Length, eight.Length);
        Assert.Equal(raw, shot.Points);
        Assert.Same(shot.Points, CloudSmoothing.Apply(shot, 0));
        z[112] = .257f;
        shot = Read(z, 15);
        Assert.Equal(shot.Points[center], CloudSmoothing.Apply(shot, 8)[center]);
    }

    [Fact]
    public void LegacyFileEstimatesSupportFromTheStoredRasterOrder()
    {
        var z = Enumerable.Repeat(.25f, 121).ToArray();
        z[59] = 0;
        var shot = Read(z, 11);
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.xuiscan");
        try
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                void V(Vector3 v) { writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z); }
                writer.Write("XuiRawFace"); writer.Write(1); writer.Write(1);
                V(shot.LeftEye); V(shot.RightEye); V(shot.Camera);
                writer.Write(0f); writer.Write(0f); writer.Write(shot.Points.Length);
                for (int i = 0; i < shot.Points.Length; i++) { V(shot.Points[i]); V(shot.Normals[i]); }
            }
            var restored = Assert.Single(RawScanFile.Load(path));
            Assert.Equal(shot.NeighborhoodSupport, restored.NeighborhoodSupport);
            Assert.Equal(shot.Points, restored.Points);
        }
        finally { File.Delete(path); }
    }
}
