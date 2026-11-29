using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Runtime.Software.Actual;

namespace Xui.Middleware.DevTools;

// Keep the source only in DevTools. Decoding/PNG encoding for SVG capture is lazy,
// so ordinary native frames do not pay for another rendered image.
internal sealed class DevToolsImage(IImage native, SoftwareImagePipeline pipeline) : IImage
{
    private string? uri;
    private byte[]? pixels;
    private int width, height;
    private IImage? capture;
    internal IImage Native => native;
    public Size Size => native.Size;

    internal IImage Capture
    {
        get
        {
            if (capture is not null) return capture;
            var image = pipeline.CreateImage();
            if (pixels is not null) image.LoadPixels(width, height, pixels);
            else if (uri is not null) image.Load(uri);
            else throw new InvalidOperationException("Cannot capture an image before it is loaded.");
            return capture = image;
        }
    }

    public void Load(string source)
    {
        native.Load(source);
        uri = source; pixels = null; capture = null;
    }

    public async Task LoadAsync(string source)
    {
        await native.LoadAsync(source).ConfigureAwait(false);
        uri = source; pixels = null; capture = null;
    }

    public void LoadPixels(int width, int height, ReadOnlySpan<byte> bgra32Data)
    {
        native.LoadPixels(width, height, bgra32Data);
        this.width = width; this.height = height;
        pixels = bgra32Data.ToArray(); uri = null; capture = null;
    }
}
