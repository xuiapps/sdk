using System;
using System.Collections.Generic;
using System.Numerics;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Runtime.Software.Tessellate;

namespace Xui.Graphics.Rasterization;

public static class MeshRasterizer
{
    /// <summary>
    /// Draws one solid fill into tightly packed premultiplied RGBA8 pixels.
    /// Triangle coordinates are in destination pixels. Coverage receives the
    /// resolved 4-by-4 sample count scaled to 0..256 for each pixel.
    /// </summary>
    public static void Fill(IReadOnlyList<Polygon> triangles, Color color, int width, int height,
        Span<byte> rgba, Span<ushort> coverage)
    {
        ArgumentNullException.ThrowIfNull(triangles);
        Fill(new QuadraticFillMesh(triangles, Array.Empty<QuadraticPatch>()), AffineTransform.Identity,
            color, width, height, rgba, coverage);
    }

    /// <summary>Transforms and samples interior triangles and quadratic patches into a single coverage mask.</summary>
    public static void Fill(QuadraticFillMesh mesh, AffineTransform transform, Color color,
        int width, int height, Span<byte> rgba, Span<ushort> coverage) =>
        Fill(mesh, transform, color, null, null, width, height, rgba, coverage);

    public static void Fill(QuadraticFillMesh mesh, AffineTransform transform, Color color,
        LinearGradientPaint? gradient, MeshClip? clip, int width, int height, Span<byte> rgba, Span<ushort> coverage)
    {
        FillPaint(mesh, transform, color, gradient is null ? null : gradient.Sample, 1, clip, width, height, rgba, coverage);
    }

    /// <summary>Samples paint in destination pixel coordinates after resolving geometry and clip coverage.</summary>
    public static void FillPaint(QuadraticFillMesh mesh, AffineTransform transform, Color color,
        Func<Point, Color>? sampler, double opacity, MeshClip? clip, int width, int height, Span<byte> rgba, Span<ushort> coverage)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        int pixels = checked(width * height);
        if (coverage.Length != pixels || rgba.Length != checked(pixels * 4))
            throw new ArgumentException("Buffer dimensions must match the target size.");

        if (clip is not null && (width != clip.Width || height != clip.Height))
            throw new ArgumentException("Clip dimensions must match the target size.");
        SampleMask(mesh, transform, width, height, coverage);
        for (int i = 0; i < pixels; i++)
        {
            ushort clipMask = clip?.Masks?[i] ?? ushort.MaxValue;
            coverage[i] &= clipMask;
            if (coverage[i] == 0) continue;
            ushort mask = coverage[i];
            int samples = BitOperations.PopCount((uint)coverage[i]);
            coverage[i] = (ushort)(samples * 16);
            var paint = sampler?.Invoke((i % width + 0.5f, i / width + 0.5f)) ?? color;
            paint.Alpha *= (System.Runtime.InteropServices.NFloat)opacity;
            if (clipMask != ushort.MaxValue)
            {
                BlendClipped(clip!, i, mask, paint, rgba.Slice(i * 4, 4));
                continue;
            }
            double alpha = Math.Clamp((double)paint.Alpha, 0, 1) * samples / 16;
            if (alpha > 0) Blend(rgba.Slice(i * 4, 4), paint, alpha);
        }
    }

    /// <summary>Blends tightly packed A8 glyph rows into premultiplied RGBA pixels.</summary>
    public static void BlitCoverage(ReadOnlySpan<byte> mask, int w, int h, int left, int top,
        Color color, Func<Point, Color>? sampler, double opacity, MeshClip? clip,
        int width, int height, Span<byte> rgba)
    {
        if (mask.Length != checked(w * h) || rgba.Length != checked(width * height * 4) ||
            clip is not null && (clip.Width != width || clip.Height != height))
            throw new ArgumentException("Mask, clip and destination dimensions must match their buffers.");
        int x0 = (int)Math.Clamp(-(long)left, 0, w), x1 = (int)Math.Clamp((long)width - left, 0, w);
        int y0 = (int)Math.Clamp(-(long)top, 0, h), y1 = (int)Math.Clamp((long)height - top, 0, h);
        byte red = ToByte(color.Red), green = ToByte(color.Green), blue = ToByte(color.Blue);
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            int coverage = mask[y * w + x];
            if (coverage == 0) continue;
            int index = (top + y) * width + (left + x);
            ushort clipBits = clip?.Masks?[index] ?? ushort.MaxValue;
            if (clipBits == 0) continue;
            var pixel = rgba.Slice(index * 4, 4);
            var paint = sampler?.Invoke((left + x + 0.5f, top + y + 0.5f)) ?? color;
            double alpha = Math.Clamp(paint.Alpha * opacity, 0, 1) * (coverage / 255.0);
            if (clipBits != ushort.MaxValue)
            {
                paint.Alpha = (System.Runtime.InteropServices.NFloat)alpha;
                BlendClipped(clip!, index, clipBits, paint, pixel);
            }
            else if (alpha == 1 && sampler is null)
            {
                pixel[0] = red;
                pixel[1] = green;
                pixel[2] = blue;
                pixel[3] = 255;
            }
            else if (alpha > 0) Blend(pixel, paint, alpha);
        }
    }

    internal static void SampleMask(QuadraticFillMesh mesh, AffineTransform transform,
        int width, int height, Span<ushort> coverage)
    {
        coverage.Clear();
        foreach (var triangle in mesh.Interior)
            AddSamples(triangle, transform, null, width, height, coverage);
        foreach (var patch in mesh.Patches)
            AddSamples(patch.Triangle, transform, patch.ChordSide, width, height, coverage);
    }

    private static void BlendClipped(MeshClip clip, int index, ushort mask, Color paint, Span<byte> pixel)
    {
        // Resolving a clip edge between draws would apply its opacity again on each layer.
        if (!clip.EdgeColors.TryGetValue(index, out var samples))
        {
            samples = new byte[16 * 4];
            for (int s = 0; s < 16; s++) pixel.CopyTo(samples.AsSpan(s * 4, 4));
            clip.EdgeColors.Add(index, samples);
        }
        for (int s = 0; s < 16; s++)
            if ((mask & (1 << s)) != 0)
                Blend(samples.AsSpan(s * 4, 4), paint, Math.Clamp((double)paint.Alpha, 0, 1));
        for (int c = 0; c < 4; c++)
        {
            int sum = 0;
            for (int s = 0; s < 16; s++) sum += samples[s * 4 + c];
            pixel[c] = (byte)Math.Round(sum / 16.0);
        }
    }

    private static void AddSamples(Polygon triangle, AffineTransform transform, bool? chordSide, int width, int height, Span<ushort> masks)
    {
        var (a, b, c) = (transform * triangle.A, transform * triangle.B, transform * triangle.C);
        double area = Edge(a, b, c.X, c.Y);
        if (area == 0 || !double.IsFinite(area)) return;
        // Preserve the original barycentric vertex roles when normalizing winding.
        var control = b;
        var end = c;
        if (area < 0) (b, c) = (c, b);

        int left = (int)Math.Clamp(Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))), 0, width);
        int right = (int)Math.Clamp(Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))), 0, width);
        int top = (int)Math.Clamp(Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))), 0, height);
        int bottom = (int)Math.Clamp(Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))), 0, height);
        for (int y = top; y < bottom; y++)
        for (int x = left; x < right; x++)
        {
            ref ushort mask = ref masks[y * width + x];
            for (int sy = 0; sy < 4; sy++)
            for (int sx = 0; sx < 4; sx++)
            {
                double px = x + (sx + 0.5) / 4;
                double py = y + (sy + 0.5) / 4;
                if (!Inside(a, b, px, py) || !Inside(b, c, px, py) || !Inside(c, a, px, py)) continue;
                if (chordSide.HasValue)
                {
                    double beta = Edge(end, a, px, py) / area;
                    double v = Edge(a, control, px, py) / area;
                    double u = beta * 0.5 + v;
                    if ((v >= u * u) != chordSide.Value) continue;
                }
                mask |= (ushort)(1 << (sy * 4 + sx));
            }
        }
    }

    private static double Edge(Point a, Point b, double x, double y) =>
        ((double)b.X - a.X) * (y - a.Y) - ((double)b.Y - a.Y) * (x - a.X);

    private static bool Inside(Point a, Point b, double x, double y)
    {
        double edge = Edge(a, b, x, y);
        return edge > 0 || (edge == 0 && (b.Y < a.Y || (a.Y == b.Y && b.X > a.X)));
    }

    private static void Blend(Span<byte> pixel, Color color, double alpha)
    {
        double retained = 1 - alpha;
        byte Channel(double source, byte destination) =>
            ToByte(Math.Clamp(source, 0, 1) * alpha + destination / 255.0 * retained);

        pixel[0] = Channel(color.Red, pixel[0]);
        pixel[1] = Channel(color.Green, pixel[1]);
        pixel[2] = Channel(color.Blue, pixel[2]);
        pixel[3] = Channel(1, pixel[3]);
    }

    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
