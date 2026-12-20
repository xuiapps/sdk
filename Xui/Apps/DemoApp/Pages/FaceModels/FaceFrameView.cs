using System.Numerics;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Inspect one original frame from its capture direction, with no interpolation across gaps.</summary>
public sealed class FaceFrameView(IImage image, FaceFrame frame) : View
{
    private FaceFrame current = frame;
    private int width, height;

    public void Show(FaceFrame next)
    {
        current = next;
        width = 0;
        InvalidateRender();
    }

    protected override Size MeasureCore(Size available, IMeasureContext context) => new(300, 300);

    protected override void RenderCore(IContext ctx)
    {
        int w = (int)NFloat.Ceiling(Frame.Width), h = (int)NFloat.Ceiling(Frame.Height);
        if (w <= 0 || h <= 0) return;
        if (w != width || h != height)
        {
            width = w; height = h;
            var center = (current.LeftEye + current.RightEye) * .5f;
            var forward = Vector3.Normalize(current.CameraMm - center);
            var across = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, forward));
            var up = Vector3.Cross(forward, across);
            float scale = Math.Min(w, h) / 235f;
            var pixels = new uint[w * h];
            var depth = new float[pixels.Length];
            Array.Fill(pixels, 0xFF112434u);
            Array.Fill(depth, float.NegativeInfinity);
            foreach (ref readonly var sample in current.Samples.AsSpan())
            {
                var point = sample.Position - center;
                int x = (int)(w * .5f + Vector3.Dot(point, across) * scale);
                int y = (int)(h * .45f - Vector3.Dot(point, up) * scale);
                if ((uint)x >= w || (uint)y >= h) continue;
                float z = Vector3.Dot(point, forward);
                int i = y * w + x;
                if (depth[i] >= z) continue;
                depth[i] = z;
                pixels[i] = sample.Color == 0 ? 0xFFFFFFFF : sample.Color;
            }
            image.LoadPixels(w, h, MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        ctx.DrawImage(image, Frame);
    }
}
