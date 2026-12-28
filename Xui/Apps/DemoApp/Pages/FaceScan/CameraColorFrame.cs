using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Borrowed full-range 4:2:0 camera planes in native sensor orientation.</summary>
public readonly ref struct CameraColorFrame(ReadOnlySpan<byte> yPlane, int lumaStride,
    ReadOnlySpan<byte> uvPlane, int chromaStride, int width, int height, Vector2 focal, Vector2 principal)
{
    private readonly ReadOnlySpan<byte> luma = yPlane;
    private readonly ReadOnlySpan<byte> chroma = uvPlane;

    // Opaque BGRA for IImage.LoadPixels. Zero marks an unobserved sample.
    private uint Pixel(int x, int y)
    {
        if ((uint)x >= width || (uint)y >= height) return 0;
        int light = luma[y * lumaStride + x] << 8;
        int index = (y / 2) * chromaStride + (x & ~1);
        int cb = chroma[index] - 128, cr = chroma[index + 1] - 128;
        static uint Channel(int value) => (uint)Math.Clamp((value + 128) >> 8, 0, 255);
        return 0xFF000000 | Channel(light + 359 * cr) << 16 |
            Channel(light - 88 * cb - 183 * cr) << 8 | Channel(light + 454 * cb);
    }

    public uint Sample(Vector3 cameraPoint)
    {
        if (cameraPoint.Z >= 0) return 0;
        var uv = principal + focal * new Vector2(cameraPoint.X, -cameraPoint.Y) / -cameraPoint.Z;
        return Pixel((int)MathF.Round(uv.X), (int)MathF.Round(uv.Y));
    }

    public void Colorize(RawDepthShot shot, Matrix4x4 cameraToHead)
    {
        // The fused points live in head space. Project into this frame even if
        // the head moved since the first depth sample in the burst.
        if (!Matrix4x4.Invert(cameraToHead, out var headToCamera)) return;
        var colors = new uint[shot.Points.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            var p = Vector3.Transform(shot.Points[i] * .001f, headToCamera);
            colors[i] = Sample(p);
        }
        shot.Colors = colors;
    }

    private Vector2 ViewPosition(Vector2 pixel, Matrix4x4 cameraMmToClip)
    {
        var ray = (pixel - principal) / focal;
        var clip = Vector4.Transform(new Vector4(ray.X * 1000, -ray.Y * 1000, -1000, 1), cameraMmToClip);
        return new(.5f + .5f * clip.X / clip.W, .5f - .5f * clip.Y / clip.W);
    }

    public void DrawPreview(Span<uint> pixels, int columns, int rows, Matrix4x4 cameraMmToClip)
    {
        // Invert the same rotation, crop and reflection used for the live points.
        var origin = ViewPosition(default, cameraMmToClip);
        var dx = ViewPosition(new(width, 0), cameraMmToClip) - origin;
        var dy = ViewPosition(new(0, height), cameraMmToClip) - origin;
        var toView = new Matrix3x2(dx.X, dx.Y, dy.X, dy.Y, origin.X, origin.Y);
        if (!Matrix3x2.Invert(toView, out var inverse))
        {
            pixels.Fill(0xFF14232D);
            return;
        }
        var toImage = Matrix3x2.CreateScale(1f / columns, 1f / rows) * inverse * Matrix3x2.CreateScale(width, height);
        var step = new Vector2(toImage.M11, toImage.M12);
        for (int y = 0; y < rows; y++)
        {
            var uv = Vector2.Transform(new(.5f, y + .5f), toImage);
            for (int x = 0; x < columns; x++, uv += step)
                pixels[y * columns + x] = Pixel((int)uv.X, (int)uv.Y);
        }
    }
}
