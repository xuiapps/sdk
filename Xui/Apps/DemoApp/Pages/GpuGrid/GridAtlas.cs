using Xui.Core.Canvas;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Font;

namespace Xui.Apps.DemoApp.Pages.GpuGrid;

/// <summary>The grid's entire alphabet is known before scrolling. Rasterise once at 2x, with gutters for filtering.</summary>
internal sealed class GridAtlas
{
    internal const int Width = 512, Height = 512, TileWidth = 32, TileHeight = 48;
    internal const int Columns = Width / TileWidth;
    internal const int FirstCharacter = 32, LastCharacter = 126, SwatchY = 312;
    internal readonly float[] Advances = new float[LastCharacter - FirstCharacter + 1];
    internal readonly byte[] Pixels;
    private static readonly Lazy<Task<GridAtlas>> shared = new(Start);
    private static Task<GridAtlas> Start()
    {
#if !XUI_WASM_THREADS
        if (OperatingSystem.IsBrowser()) return Task.FromResult(new GridAtlas());
#endif
        return Task.Run(static () => new GridAtlas());
    }
    internal static Task<GridAtlas> Prepare() => shared.Value;

    private GridAtlas()
    {
        using var ctx = new SoftwareContext(Width, Height, 2) { Fonts = new Catalog(Xui.Core.Fonts.Inter.Source) };
        ctx.SetFont(new Xui.Core.Canvas.Font(14, "Inter"));
        ctx.SetFill(Colors.Black);
        for (int i = 0; i < Advances.Length; i++)
        {
            string glyph = ((char)(FirstCharacter + i)).ToString();
            Advances[i] = (float)ctx.MeasureText(glyph).Line.Width;
            ctx.FillText(glyph, ((i % Columns) * TileWidth / 2 + 1, (i / Columns) * TileHeight / 2 + 16));
        }
        // Neutral swatches keep this premultiplied sheet valid as either RGBA or BGRA.
        ctx.SetFill(0xfafafaffu); ctx.FillRect((0, SwatchY / 2, 4, 4));
        ctx.SetFill(0xf0f0f0ffu); ctx.FillRect((5, SwatchY / 2, 4, 4));
        ctx.SetFill(0xbcbcbcffu); ctx.FillRect((10, SwatchY / 2, 4, 4));
        ctx.SetFill(0xd4d4d4ffu); ctx.FillRect((15, SwatchY / 2, 4, 4));
        Pixels = ctx.bitmap.AsBytes().ToArray();
    }
}
