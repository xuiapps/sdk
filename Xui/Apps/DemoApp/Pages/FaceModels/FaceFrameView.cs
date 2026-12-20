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
            // Fit the measured rays from the actual camera, keeping the head upright.
            // A fixed box around the eyes clips ears. Fitting world-space extents
            // instead would let distant walls shrink the face to a few pixels.
            Matrix4x4.Invert(current.HeadToWorld, out var worldToHead);
            var cameraToHead = current.CameraToWorld * worldToHead;
            var camera = cameraToHead.Translation * 1000;
            var back = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, cameraToHead));
            var across = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
            var up = Vector3.Cross(back, across);
            Vector3 Project(Vector3 position)
            {
                var ray = position - camera;
                float depth = -Vector3.Dot(ray, back);
                if (!(depth > 0)) return default;
                return new(Vector3.Dot(ray, across) / depth, -Vector3.Dot(ray, up) / depth, depth);
            }
            var min = new Vector2(float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity);
            foreach (ref readonly var sample in current.Samples.AsSpan())
            {
                var p = Project(sample.Position);
                if (p.Z <= 0) continue;
                var xy = new Vector2(p.X, p.Y);
                min = Vector2.Min(min, xy);
                max = Vector2.Max(max, xy);
            }
            var center = (min + max) * .5f;
            var extent = Vector2.Max(max - min, new Vector2(1e-6f));
            float scale = .96f * Math.Min((w - 1) / extent.X, (h - 1) / extent.Y);
            var pixels = new uint[w * h];
            var depth = new float[pixels.Length];
            Array.Fill(pixels, 0xFF112434u);
            Array.Fill(depth, float.PositiveInfinity);
            foreach (ref readonly var sample in current.Samples.AsSpan())
            {
                var point = Project(sample.Position);
                if (point.Z <= 0) continue;
                int x = (int)(w * .5f + (point.X - center.X) * scale);
                int y = (int)(h * .5f + (point.Y - center.Y) * scale);
                if ((uint)x >= w || (uint)y >= h) continue;
                int i = y * w + x;
                if (depth[i] <= point.Z) continue;
                depth[i] = point.Z;
                pixels[i] = sample.Color == 0 ? 0xFFFFFFFF : sample.Color;
            }
            image.LoadPixels(w, h, MemoryMarshal.AsBytes(pixels.AsSpan()));
        }
        ctx.DrawImage(image, Frame);
    }
}
