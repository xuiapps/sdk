#if IOS
using System.Runtime.InteropServices;
using ARKit;
using CoreGraphics;
using CoreImage;
using UIKit;
using Xui.Core.Canvas;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

// Draw the color image from the existing face-tracking session, including while it is finding a face.
internal sealed class FaceCameraPreview(IImage image) : IDisposable
{
    private readonly CIContext context = CIContext.FromOptions(null);
    private readonly CGColorSpace colorSpace = CGColorSpace.CreateSrgb() ?? CGColorSpace.CreateDeviceRGB();
    // One portrait viewport for the camera image and ARKit's matching face projection.
    internal const UIInterfaceOrientation Orientation = UIInterfaceOrientation.Portrait;
    private const int Width = 384, Height = 512;
    internal static readonly CGSize Viewport = new(Width, Height);
    private static readonly int Bgra8 = CIFormat.Bgra8.GetConstant()
        ?? throw new PlatformNotSupportedException("Core Image BGRA8 is unavailable.");
    private readonly byte[] pixels = new byte[Width * Height * 4];

    internal unsafe bool Update(ARFrame frame, RawDepthShot? cloud = null, System.Numerics.Matrix4x4? projection = null)
    {
        using var buffer = frame.CapturedImage;
        if (buffer is null) return false;
        var display = frame.GetDisplayTransform(Orientation, Viewport);

        // ARKit maps normalized, top-left image coordinates to the viewport. Core Image uses
        // bottom-left pixel coordinates on both sides of that transform.
        var transform = new CGAffineTransform(1 / (NFloat)buffer.Width, 0, 0, -1 / (NFloat)buffer.Height, 0, 1);
        transform.Multiply(display);
        transform.Multiply(new CGAffineTransform(Width, 0, 0, -Height, 0, Height));
        using var source = new CIImage(buffer);
        using var oriented = source.ImageByApplyingTransform(transform);
        fixed (byte* destination = pixels)
            context.RenderToBitmap(oriented, (nint)destination, Width * 4, new CGRect(CGPoint.Empty, Viewport), Bgra8, colorSpace);
        if (cloud is not null && projection is { } matrix) RawCameraOverlay.Draw(pixels, Width, Height, matrix, cloud);
        image.LoadPixels(Width, Height, pixels);
        return true;
    }

    internal void CopyPhotoTo(IImage photo) => photo.LoadPixels(Width, Height, pixels);

    public void Dispose()
    {
        // Retained drawing commands may still reference this handle until the next render.
        image.LoadPixels(1, 1, [0, 0, 0, 0]);
        Array.Clear(pixels);
        context.Dispose();
        colorSpace.Dispose();
    }
}
#endif
