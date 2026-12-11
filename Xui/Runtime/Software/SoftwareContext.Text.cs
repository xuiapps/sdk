using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Xui.Core.Math2D;
using Xui.Graphics.Rasterization;
using Xui.Runtime.Software.Font;

namespace Xui.Runtime.Software;

public partial class SoftwareContext
{
    private readonly record struct PlacedGlyph(GlyphMask Mask, int X, int Y);

    private bool DrawCachedText(TrueTypeFont face, TextLayout run, Point origin, nfloat fontSize)
    {
        var transform = DeviceTransform;
        double size = fontSize * transform.A;
        if (transform.B != 0 || transform.C != 0 || transform.A != transform.D ||
            transform.A <= 0 || !(size > 0 && size <= 128)) return false;

        var placed = ArrayPool<PlacedGlyph>.Shared.Rent(run.Glyphs.Count);
        try
        {
            int count = 0;
            for (int i = 0; i < run.Glyphs.Count; i++)
            {
                var glyph = run.Glyphs[i];
                Point p = transform * new Point(origin.X + glyph.X, origin.Y + glyph.Y);
                // Quarter-pixel phases retain fractional advances without an unbounded cache.
                double qx = Math.Round(p.X * 4), qy = Math.Round(p.Y * 4);
                if (Math.Abs(qx) > int.MaxValue || Math.Abs(qy) > int.MaxValue) continue;
                int x = (int)qx, y = (int)qy;
                var mask = Fonts.TextCache.Mask(face, glyph.GlyphId, size, x & 3, y & 3);
                if (mask is null) return false;
                if (mask.Width != 0)
                    placed[count++] = new(mask, (x >> 2) + mask.Left, (y >> 2) + mask.Top);
            }
            var rgba = MemoryMarshal.AsBytes(bitmap.Pixels.AsSpan());
            for (int i = 0; i < count; i++)
            {
                var glyph = placed[i];
                MeshRasterizer.BlitCoverage(glyph.Mask.Coverage, glyph.Mask.Width, glyph.Mask.Height,
                    glyph.X, glyph.Y, state.Fill.Color, state.Fill.Sample, state.Alpha, state.Clip,
                    (int)bitmap.Width, (int)bitmap.Height, rgba);
            }
            return true;
        }
        finally { ArrayPool<PlacedGlyph>.Shared.Return(placed, clearArray: true); }
    }
}
