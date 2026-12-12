using System.Numerics;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Xui.Core.Abstract;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Runtime.Software;
using Xui.Runtime.Test.Actual;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests.DemoApp.Example;

public class FaceSurfaceTest
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    public void RenderSyntheticContactSurface(bool section, bool liveCamera, bool tracked)
    {
        var surface = SyntheticSurface();
        Assert.Equal(64f, surface.Ipd);
        var view = new FaceSurfaceView { Surface = tracked ? surface : null, SectionHeight = section ? 0 : null };
        if (liveCamera) view.CameraImage = SyntheticCameraImage();
        var size = liveCamera && tracked ? new Size(240, 320) : new Size(320, 280);
        using var stream = new MemoryStream();
        using (var ctx = new SvgDrawingContext(size, stream, Xui.Core.Fonts.Inter.URIs, keepOpen: true))
        {
            if (liveCamera) Assert.Equal(new Size(240, 320), view.Measure(new Size(240, float.PositiveInfinity), ctx));
            var frame = new LayoutFrameContext(default, default, ctx, ctx, default);
            var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
                new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
                new ArrangeConstraints(size, default, (0, 0)));
            LayoutMeasurements measurements = default;
            view.Update(in frame, in update, ref measurements);
        }
        stream.Position = 0;
        var svg = XDocument.Load(stream);
        var rectangles = svg.Descendants().Where(e => e.Name.LocalName == "rect");
        var samples = rectangles.Where(e => (string?)e.Attribute("width") == "2").ToArray();
        Assert.Equal(tracked ? (section ? 3 : 7) : 0, samples.Length);
        Assert.Equal(tracked, svg.Descendants().Any(e => e.Name.LocalName == "path"));
        var cameraPanes = svg.Root!.Descendants().Where(e => e.Name.LocalName == "svg");
        if (liveCamera)
        {
            var pane = Assert.Single(cameraPanes);
            double width = (double)pane.Attribute("width")!, height = (double)pane.Attribute("height")!;
            Assert.Equal(0.75, width / height, 5);
            Assert.Equal(((double)size.Width - width) / 2, (double)pane.Attribute("x")!, 5);
            Assert.Contains(pane.Descendants(), e => e.Name.LocalName == "use");
            if (tracked)
            {
                // The bridge tip is 18 mm right and 12 mm up at 270 mm camera depth.
                // Compare with its independent pinhole projection in the 240 × 320 image.
                double focal = 160 / Math.Tan(Math.PI / 6);
                var tip = samples[2]; // Observed vertices start at mesh indices 1, 3, 4.
                Assert.Equal(120 + focal * 18 / 270, (double)tip.Attribute("x")! + 1, 1);
                Assert.Equal(160 - focal * 12 / 270, (double)tip.Attribute("y")! + 1, 1);
                Assert.True(XNode.DocumentOrderComparer.Compare(pane, tip) < 0);
            }
        }
        else Assert.Empty(cameraPanes);
        var file = liveCamera ? (tracked ? "FaceLive.svg" : "FaceFinding.svg")
            : (section ? "FaceSection.svg" : "FaceSurface.svg");
        svg.Save(Path.Combine(AppContext.BaseDirectory, file));
    }

    [Fact]
    public void DragRotatesFrozenMeshInsideScrollView()
    {
        using var services = new ServiceCollection().AddSingleton<IRuntime>(new TestPlatform()).BuildServiceProvider();
        var face = new FaceSurfaceView { Surface = SyntheticSurface(), MinimumHeight = 250 };
        var rows = new VerticalStack();
        rows.Add(face);
        rows.Add(new View { MinimumHeight = 400 });
        var scroll = new ScrollView { Content = rows, Direction = ScrollDirection.Vertical };
        using var window = new Window(services) { DisplayArea = new(0, 0, 320, 320), Content = scroll };
        var document = new SVGDocument { Content = window.RootView, Size = (320, 320), FontUris = Xui.Core.Fonts.Inter.URIs };
        var front = document.ToSVG();
        Point start = face.LocalToGlobal(face.Frame.Center);
        Point offset = new(start.X + 63, start.Y + 31);
        void Touch(TouchPhase phase, Point position, int id = 1)
        {
            var input = new TouchEventRef([new Touch { Index = id, Phase = phase, Position = position }]);
            window.OnTouch(ref input);
        }
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "FaceDragBefore.png"))) document.WritePng(png);
        face.SectionHeight = 0;
        Touch(TouchPhase.Start, start);
        Assert.Same(face, window.RootView.EventRouter.GetCapturedView(1));
        Touch(TouchPhase.Move, offset);
        Assert.Null(face.SectionHeight);
        Assert.Equal(180 * 63 / 320d, (double)face.YawDegrees, 4);
        Assert.Equal(180 * 31 / 250d, (double)face.PitchDegrees, 4);
        var rotated = document.ToSVG();
        static string Mesh(string svg) => XDocument.Parse(svg.TrimStart('\uFEFF')).Descendants().First(e =>
            e.Name.LocalName == "path" && (string?)e.Attribute("stroke") == "#727B8D").Attribute("d")!.Value;
        Assert.NotEqual(Mesh(front), Mesh(rotated));
        using (var png = File.Create(Path.Combine(AppContext.BaseDirectory, "FaceDragAfter.png"))) document.WritePng(png);
        Assert.Equal(0, (double)scroll.ScrollOffset.Y);
        Touch(TouchPhase.End, offset);
        Assert.Null(window.RootView.EventRouter.GetCapturedView(1));
        Touch(TouchPhase.Start, offset);
        Touch(TouchPhase.Move, start);
        Touch(TouchPhase.Cancel, start);
        Assert.Equal(0, (double)face.YawDegrees, 4);
        Assert.Equal(0, (double)face.PitchDegrees, 4);
        Assert.Equal(Mesh(front), Mesh(document.ToSVG()));
        face.CameraImage = SyntheticCameraImage();
        Touch(TouchPhase.Start, start);
        Assert.Same(scroll, window.RootView.EventRouter.GetCapturedView(1));
        Touch(TouchPhase.End, start);
    }

    internal static FaceSurface SyntheticSurface()
    {
        // Three rows across the bridge, with a central ridge and two unobserved corners.
        Vector3[] mesh = [
            new(-50, 20, 0), new(0, 20, 12), new(50, 20, 0),
            new(-50, 0, 5), new(0, 0, 30), new(50, 0, 5),
            new(-50, -20, 8), new(0, -20, 22), new(50, -20, 8)];
        return new FaceSurface(mesh, [0,1,3, 1,4,3, 1,2,4, 2,5,4, 3,4,6, 4,7,6, 4,5,7, 5,8,7],
            [null, mesh[1], null, mesh[3], mesh[4], mesh[5], mesh[6], mesh[7], mesh[8]],
            new(-32, 12, 0), new(32, 12, 0))
        {
            Regions = [DominoMask.Region.RightTurn, DominoMask.Region.Front, DominoMask.Region.LeftTurn,
                DominoMask.Region.RightTurn, DominoMask.Region.NoseRidge, DominoMask.Region.LeftTurn,
                DominoMask.Region.RightTurn, DominoMask.Region.Front, DominoMask.Region.LeftTurn],
            // Offset the face from center so a centered orthographic overlay cannot pass.
            FaceToClip = Matrix4x4.CreateScale(0.001f) * Matrix4x4.CreateTranslation(0.018f, 0.012f, -0.3f)
                * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3, 0.75f, 0.01f, 10)
        };
    }

    internal static Xui.Core.Canvas.IImage SyntheticCameraImage(int turn = 0)
    {
        // A drawn face with two eye targets at the synthetic camera's projected eye centers.
        const int width = 120, height = 160;
        byte[] bgra = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            bool Oval(double cx, double cy, double rx, double ry) =>
                Math.Pow((x - cx) / rx, 2) + Math.Pow((y - cy) / ry, 2) <= 1;
            int rgb = 0x384F61;
            if (Oval(68, 163, 57, 34)) rgb = 0x528994;
            if (Oval(68, 123, 13, 23)) rgb = 0xBD8E71;
            if (Oval(68, 77, 34, 52)) rgb = y < 46 ? 0x543F3D : 0xD5A78B;
            if (Oval(53.5 + turn, 69, 6, 2.7) || Oval(83 + turn, 69, 6, 2.7)) rgb = 0xF5E9DC;
            if (Oval(53.5 + turn, 69, 2, 2) || Oval(83 + turn, 69, 2, 2)) rgb = 0x493E40;
            if (Oval(69 + turn * 1.4, 76, 2, 5)) rgb = 0xBA896E;
            if (Oval(68 + turn, 99, 8, 1.5)) rgb = 0xA36860;
            var i = (y * width + x) * 4;
            bgra[i] = (byte)rgb; bgra[i + 1] = (byte)(rgb >> 8);
            bgra[i + 2] = (byte)(rgb >> 16); bgra[i + 3] = 255;
        }
        var image = new SoftwareImagePipeline().CreateImage();
        image.LoadPixels(width, height, bgra);
        return image;
    }
}
