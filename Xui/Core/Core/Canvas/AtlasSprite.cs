using System.Runtime.InteropServices;
using Xui.Core.Math2D;

namespace Xui.Core.Canvas;

/// <summary>A destination rectangle in canvas units and a source rectangle in atlas pixels (exclusive right and bottom).</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct AtlasSprite(float Left, float Top, float Right, float Bottom,
    uint SourceLeft, uint SourceTop, uint SourceRight, uint SourceBottom)
{
    internal Rect Source => (SourceLeft, SourceTop, SourceRight - SourceLeft, SourceBottom - SourceTop);
    internal Rect Destination => (Left, Top, Right - Left, Bottom - Top);
}

/// <summary>Owned, immutable sprite geometry. Keep a batch across frames to reuse its native upload.</summary>
public sealed class AtlasSpriteBatch(ReadOnlySpan<AtlasSprite> source)
{
    private readonly AtlasSprite[] data = source.ToArray();
    /// <summary>Sprites in painter order.</summary>
    public ReadOnlySpan<AtlasSprite> Sprites => data;
}
