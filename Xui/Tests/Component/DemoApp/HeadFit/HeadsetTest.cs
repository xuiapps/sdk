using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xunit.Abstractions;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp.HeadFit;

public class HeadsetTest(ITestOutputHelper log)
{
    [Fact]
    public void SyntheticHeadset() => Generate(Phantom.Create(), Environment.GetEnvironmentVariable("XUI_SYNTHETIC_OUTPUT"));

    [Fact]
    public void PrivateHeadset()
    {
        if (Environment.GetEnvironmentVariable("XUI_PRIVATE_FACE_MODEL") is not { Length: > 0 } file)
            return;
        Generate(FaceModelFile.Load(file), Environment.GetEnvironmentVariable("XUI_HEAD_REVIEW") == "1"
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "Headset") : null);
    }

    private void Generate(FaceModel model, string? directory)
    {
        var head = HeadSurface.Build(RegisteredFrame.Align(model, _ => true));
        var design = new HeadsetDesign(new(head, 12.5f));
        foreach (float angle in new[] { 10f, 15f })
        {
            var trial = new HeadsetDesign(new(head, angle));
            Assert.Equal(design.Lenses.Points, trial.Lenses.Points);
            Assert.False(design.Body.Points.SequenceEqual(trial.Body.Points));
        }
        var shifted = new HeadsetDesign(design.Fit, 2);
        Assert.Equal(design.Relief + 2, shifted.Relief);
        Assert.Equal(0, design.Body.Points.Min(p => p.Z));
        Assert.Equal(33f, design.Lenses.Points.Min(p => p.Z) - HeadsetDesign.Screen, 4);
        var lens = design.Lenses.Points.Where(p => p.X > 0).ToArray();
        Assert.Equal(57, lens.Max(p => p.Y) - lens.Min(p => p.Y), 3);
        Assert.Equal(50.5f, lens.Max(p => p.X) - lens.Min(p => p.X), 3);
        Assert.Equal(7.5f, lens.Max(p => p.Z) - HeadsetDesign.Seat, 3);
        Assert.Equal(2.5f, lens.Where(p => p.Y >= 28.49f).Max(p => p.Z) - HeadsetDesign.Seat, 3);
        // Every point below the screen must clear the open-ended side-loading slot.
        Assert.DoesNotContain(design.Body.Points, p => p.Z > 2 && p.Z < HeadsetDesign.Screen && Math.Abs(p.Y) < 41.55f);
        // Euler characteristic for two optical openings. Both phone rails are open.
        Assert.Equal(-2, design.Body.Points.Count - design.Body.Faces.Count / 2);
        double volume = 0;
        var vertices = design.Body.Points;
        foreach (var (a, b, c) in design.Body.Faces)
            volume += Vector3.Dot(vertices[a], Vector3.Cross(vertices[b], vertices[c])) / 6;
        Assert.True(volume > 0);

        design.Lenses.Verify();
        var gauge = HeadsetDesign.Gauge();
        Assert.True(design.Relief >= 15);
        var viewer = new HeadsetView(new SoftwareImagePipeline().CreateImage(), design);
        var doc = new SVGDocument { Size = (720, 510), Content = viewer, FontUris = Xui.Core.Fonts.Inter.URIs };
        if (directory is not null)
            Directory.CreateDirectory(directory);
        foreach (var mode in Enum.GetValues<HeadsetMode>())
        {
            viewer.Show(mode);
            Assert.Contains("<image ", doc.ToSVG());
            using var png = new MemoryStream();
            doc.WritePng(png);
            if (directory is not null)
                File.WriteAllBytes(Path.Combine(directory, mode + ".png"), png.ToArray());
            png.Position = 0;
            var rgba = PngDecoder.LoadRGBA(png, out _, out _);
            int teal = 0, phone = 0, shell = 0;
            for (int k = 0; k < rgba.Length; k += 4)
            {
                if (rgba[k + 1] - rgba[k] > 45)
                    teal++;
                if (rgba[k] == 98 && rgba[k + 1] == 115 && rgba[k + 2] == 206)
                    phone++;
                if (rgba[k] < 85 && rgba[k + 1] < 95)
                    shell++;
            }
            Assert.True(shell > 5000);
            Assert.Equal(mode != HeadsetMode.Housing, teal > 2000);
            Assert.Equal(mode == HeadsetMode.Section, phone > 5000);
        }
        if (directory is null)
            return;
        log.WriteLine($"Relief {design.Relief} back {design.BackDistance}");
        foreach (var (name, mesh) in new[] { ("Headset", design.Body), ("Lenses", design.Lenses), ("Gauge", gauge) })
        {
            using var output = File.Create(Path.Combine(directory, name + ".stl"));
            mesh.WriteStl(output);
        }
    }
}
