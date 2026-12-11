using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.Commands;
using Xui.Core.Canvas.Composition.Commands.Records;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Actual;
using System.Runtime.InteropServices;

namespace Xui.Tests.Component;

public class BoxDrawingTest
{
    [Fact]
    public void RetainedBoxPreservesItsLayersAndReplaysThroughTheCanvasFallback()
    {
        using var bitmap = new SoftwareContext(140, 100);
        using var scene = new RetainedCanvasContext(bitmap);
        var front = new SoftwareImagePipeline().CreateImage();
        var back = new SoftwareImagePipeline().CreateImage();
        front.LoadPixels(1, 1, [255, 255, 255, 255]);
        back.LoadPixels(1, 1, [90, 160, 40, 255]);
        BoxBackground[] layers = [
            new(front, BackgroundBox.PaddingBox, (16, 12, 24, 18)),
            new(back, BackgroundBox.PaddingBox),
            new(Colors.Yellow)
        ];
        var decoration = new BoxDecoration(new CornerRadius(26, 6, 18, 0),
            new(new(8, Colors.Blue), new(6, Colors.Yellow), new(12, Colors.Black), new(16, Colors.Red)), layers);
        layers[0] = new(Colors.Red);
        scene.BeginFrame((0, 0, 140, 100), 1);
        var commands = scene.Root.Commands;
        int offset = commands.Data.Length, count = commands.Count;
        scene.DrawBox((10, 10, 120, 80), decoration);
        scene.EndFrame();
        var command = MemoryMarshal.Read<BoxCommand>(commands.Data[offset..]);
        Assert.Equal(count + 1, commands.Count);
        Assert.Equal(CanvasOp.Box, command.Op);
        Assert.Same(decoration, commands.GetResource(command.Decoration));
        using var svg = new MemoryStream();
        using (var target = new SvgDrawingContext((140, 100), svg, keepOpen: true))
            commands.Replay(target);
        svg.Position = 0;
        var document = System.Xml.Linq.XDocument.Load(svg);
        var ns = document.Root!.Name.Namespace;
        Assert.Equal(2, document.Descendants(ns + "image").Count());
        commands.Replay(bitmap);
        void Pixel(uint x, uint y, int r, int g, int b, int a = 255)
        {
            var p = bitmap.bitmap[x, y];
            Assert.Equal((r, g, b, a), ((int)p.Red, (int)p.Green, (int)p.Blue, (int)p.Alpha));
        }
        Pixel(10, 10, 0, 0, 0, 0);
        Pixel(12, 50, 255, 0, 0);
        Pixel(75, 12, 0, 0, 255);
        Pixel(127, 50, 255, 255, 0);
        Pixel(75, 85, 0, 0, 0);
        Pixel(45, 37, 255, 255, 255);
        Pixel(90, 50, 40, 160, 90);
        if (Environment.GetEnvironmentVariable("XUI_PNG_SNAPSHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            using var png = File.Create(Path.Combine(dir, "LayeredBox.png"));
            bitmap.SavePng(png);
        }
    }

    [Fact]
    public void CollapsedPaddingBoxSuppressesInnerPaintAndRestoresPen()
    {
        using var bitmap = new SoftwareContext(32, 32);
        IContext canvas = bitmap;
        canvas.SetFill(Colors.Blue);
        canvas.DrawBox((0, 0, 20, 12), new BoxDecoration(99, new BoxBorder(new(40, Colors.Red)),
            new BoxBackground(Colors.Yellow, BackgroundBox.PaddingBox)));
        canvas.FillRect((24, 24, 2, 2));
        Assert.Equal(255, bitmap.bitmap[10, 6].Red);
        Assert.Equal(0, bitmap.bitmap[10, 6].Green);
        Assert.Equal(255, bitmap.bitmap[24, 24].Blue);
    }
}
