using System.Text;
using Xui.Core.Abstract.Events;
using Xui.Core.Actual;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Symbols;
using Xui.Core.Math2D;
using Xui.Middleware.DevTools;
using Xui.Middleware.DevTools.Actual;
using Xui.Runtime.Software.Actual;
using Xui.Runtime.Software;

namespace Xui.Tests.Component;

public class DevToolsCaptureTest
{
    [Fact]
    public void CaptureResolvesNativePixelsInImagesPatternsAndSymbols()
    {
        var native = new OpaqueImage();
        var image = new DevToolsImage(native, new SoftwareImagePipeline());
        image.LoadPixels(1, 1, [0, 0, 255, 255]);
        Assert.Equal(1, native.Uploads);
        using var stream = new MemoryStream();
        using (IContext context = new ImageContext(new SvgDrawingContext((100, 100), stream, keepOpen: true), capture: true))
        {
            context.DrawImage(image, (0, 0, 10, 10));
            context.DrawImage(image, (10, 0, 10, 10), .5f);
            context.DrawImage(image, (0, 0, 1, 1), (20, 0, 10, 10), 1);
            context.SetFill(new ImagePattern(image)); context.FillRect((0, 20, 10, 10));
            context.SetStroke(new ImagePattern(image)); context.StrokeRect((20, 20, 10, 10));
            object key = new();
            using (var symbol = context.Symbol(new SymbolOptions { Key = key, Bounds = (0, 0, 10, 10) }))
                symbol.Context.DrawImage(image, (0, 0, 10, 10));
            context.UseSymbol(key); context.UseSymbol(key);
        }
        var svg = Encoding.UTF8.GetString(stream.ToArray());
        Assert.Contains("data:image/png;base64,", svg);
        Assert.Contains("<pattern", svg);
        Assert.Contains("<symbol", svg);
        var previous = image.Capture;
        image.LoadPixels(1, 1, [255, 0, 0, 255]);
        Assert.NotSame(previous, image.Capture);
        Assert.Equal(2, native.Uploads);
    }

    [Fact]
    public async Task FileImagesSupportSyncAndAsyncLoadsAndNativeDrawing()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var png = File.Create(path)) PngEncoder.SaveRGBA(png, [255, 0, 0, 255], 1, 1);
            var pipeline = new SoftwareImagePipeline();
            var image = new DevToolsImage(pipeline.CreateImage(), pipeline);
            image.Load(path);
            var previous = image.Capture;
            await image.LoadAsync(path);
            Assert.NotSame(previous, image.Capture);
            using var stream = new MemoryStream();
            using (IContext context = new ImageContext(new SvgDrawingContext((10, 10), stream, keepOpen: true)))
                context.DrawImage(image, (0, 0, 10, 10));
            Assert.Contains("data:image/png;base64,", Encoding.UTF8.GetString(stream.ToArray()));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task FailedCaptureReturnsAnErrorAndTheNextCaptureStillWorks()
    {
        var runtime = new FakeRuntime();
        var services = new Services(new DevToolsPlatform(runtime));
        using var app = new DrawingWindow(services);
        var middleware = Assert.IsType<DevToolsWindow>(app.Actual);
        app.Fail = true;
        var failed = middleware.HandleScreenshot();
        Render(middleware);
        var error = await Assert.ThrowsAsync<NotSupportedException>(() => failed);
        Assert.Equal("Unsupported capture resource", error.Message);
        Assert.True(runtime.Window!.Invalidations >= 2);
        app.Fail = false;
        var next = middleware.HandleScreenshot();
        Render(middleware);
        Assert.Contains("<rect", (await next).Svg);
    }

    private static void Render(DevToolsWindow window)
    {
        using var native = new SvgDrawingContext((100, 100), Stream.Null);
        var frame = new RenderEventRef((0, 0, 100, 100), default, native);
        ((Xui.Core.Abstract.IWindow)window).Render(ref frame);
    }

    private sealed class OpaqueImage : IImage
    {
        public int Uploads;
        public Size Size => (1, 1);
        public void Load(string uri) => throw new NotSupportedException();
        public Task LoadAsync(string uri) => throw new NotSupportedException();
        public void LoadPixels(int width, int height, ReadOnlySpan<byte> pixels) => Uploads++;
    }
    private sealed class Services(IRuntime runtime) : IServiceProvider
    {
        public object? GetService(Type type) => type == typeof(IRuntime) ? runtime : null;
    }
    private sealed class DrawingWindow(IServiceProvider services) : Xui.Core.Abstract.Window(services)
    {
        public bool Fail;
        public override void Render(ref RenderEventRef frame)
        {
            if (Fail) throw new NotSupportedException("Unsupported capture resource");
            frame.Context.SetFill(Colors.Red); frame.Context.FillRect((0, 0, 10, 10));
        }
    }
    private sealed class FakeRuntime : IRuntime, IDispatcher
    {
        public FakeWindow? Window;
        public IDispatcher MainDispatcher => this;
        public void Post(Action callback) => callback();
        public IRunLoop CreateRunloop(Xui.Core.Abstract.Application application) => throw new NotSupportedException();
        public IWindow CreateWindow(Xui.Core.Abstract.IWindow window, IServiceProvider services) => Window = new(window, services);
    }
    private sealed class FakeWindow(Xui.Core.Abstract.IWindow window, IServiceProvider services) : IWindow
    {
        public int Invalidations;
        public Xui.Core.Abstract.IWindow Abstract => window;
        public IServiceProvider NextServiceProvider => services;
        public string Title { get; set; } = "";
        public bool RequireKeyboard { get; set; }
        public void Invalidate() => Invalidations++;
        public void Show() { }
        public object? GetService(Type type) => services.GetService(type);
    }
}
