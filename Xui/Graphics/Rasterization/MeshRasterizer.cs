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
        int width, int height, Span<byte> rgba, Span<ushort> coverage)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        int pixels = checked(width * height);
        if (coverage.Length != pixels || rgba.Length != checked(pixels * 4))
            throw new ArgumentException("Buffer dimensions must match the target size.");

        coverage.Clear();
        foreach (var triangle in mesh.Interior)
            AddSamples(triangle, transform, null, width, height, coverage);
        foreach (var patch in mesh.Patches)
            AddSamples(patch.Triangle, transform, patch.ChordSide, width, height, coverage);

        for (int i = 0; i < pixels; i++)
        {
            if (coverage[i] == 0) continue;
            int samples = BitOperations.PopCount((uint)coverage[i]);
            coverage[i] = (ushort)(samples * 16);
            double alpha = Math.Clamp((double)color.Alpha, 0, 1) * samples / 16;
            if (alpha > 0) Blend(rgba.Slice(i * 4, 4), color, alpha);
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
