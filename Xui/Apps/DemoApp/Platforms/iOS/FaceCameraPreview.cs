#if IOS
using System.Runtime.InteropServices;
using ARKit;
using CoreGraphics;
using CoreImage;
using UIKit;
using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

// Draw the color image from the existing face-tracking session, including while it is finding a face.
internal sealed class FaceCameraPreview(IImage image) : IDisposable
{
    private readonly CIContext context = CIContext.FromOptions(null);
    private readonly CGColorSpace colorSpace = CGColorSpace.CreateSrgb() ?? CGColorSpace.CreateDeviceRGB();
    private readonly UIWindowScene? scene = UIApplication.SharedApplication.ConnectedScenes
        .OfType<UIWindowScene>().FirstOrDefault(s => s.ActivationState == UISceneActivationState.ForegroundActive);
    private static readonly int Bgra8 = CIFormat.Bgra8.GetConstant()
        ?? throw new PlatformNotSupportedException("Core Image BGRA8 is unavailable.");
    private byte[] pixels = [];
    private double lastFrame = -1;

    internal unsafe bool Update(ARFrame frame, Size viewport)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || frame.Timestamp == lastFrame) return false;
        using var buffer = frame.CapturedImage;
        if (buffer is null) return false;
        lastFrame = frame.Timestamp;

        // Bound conversion and upload cost independently of the sensor resolution.
        var scale = NFloat.Min(1, 384 / NFloat.Max(viewport.Width, viewport.Height));
        int width = Math.Max(1, (int)NFloat.Round(viewport.Width * scale));
        int height = Math.Max(1, (int)NFloat.Round(viewport.Height * scale));
        var orientation = OperatingSystem.IsIOSVersionAtLeast(26)
            ? scene?.EffectiveGeometry.InterfaceOrientation : scene?.InterfaceOrientation;
        var display = frame.GetDisplayTransform(orientation ?? UIInterfaceOrientation.Portrait, new CGSize(width, height));

        // ARKit maps normalized, top-left image coordinates to the viewport. Core Image uses
        // bottom-left pixel coordinates on both sides of that transform.
        var transform = new CGAffineTransform(1 / (NFloat)buffer.Width, 0, 0, -1 / (NFloat)buffer.Height, 0, 1);
        transform.Multiply(display);
        transform.Multiply(new CGAffineTransform(width, 0, 0, -height, 0, height));
        using var source = new CIImage(buffer);
        using var oriented = source.ImageByApplyingTransform(transform);
        int length = width * height * 4;
        if (pixels.Length != length) pixels = new byte[length];
        fixed (byte* destination = pixels)
            context.RenderToBitmap(oriented, (nint)destination, width * 4, new CGRect(0, 0, width, height), Bgra8, colorSpace);
        image.LoadPixels(width, height, pixels);
        return true;
    }

    public void Dispose()
    {
        // Retained drawing commands may still reference this handle until the next render.
        if (pixels.Length > 0) image.LoadPixels(1, 1, [0, 0, 0, 0]);
        Array.Clear(pixels);
        context.Dispose();
        colorSpace.Dispose();
    }
}
#endif
