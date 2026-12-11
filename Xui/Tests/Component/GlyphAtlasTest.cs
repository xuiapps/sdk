using Xui.Core.Canvas;
using Xui.Runtime.Software;
using Xui.Runtime.Software.Font;

namespace Xui.Tests.Component;

public class GlyphAtlasTest
{
    [Fact]
    public void RepaintReusesRunAndMasksAndTypingAddsOnlyTheNewGlyph()
    {
        var fonts = new Catalog(Xui.Core.Fonts.Inter.Source);
        SoftwareContext Frame() => new(200, 60) { Fonts = fonts };
        using var first = Frame();
        var font = new Xui.Core.Canvas.Font(20, "Inter");
        first.SetFont(font);
        first.FillText("Rainbow", (10, 32));
        Assert.Equal(7, fonts.TextCache.GlyphMisses);

        using var second = Frame();
        second.SetFont(font);
        second.SetFill(0xff0000ffu);
        second.FillText("Rainbow", (10, 32));
        Assert.Equal(7, fonts.TextCache.GlyphMisses);
        Assert.Equal(1, fonts.TextCache.LayoutMisses);
        for (int i = 0; i < first.bitmap.Pixels.Length; i++)
        {
            var a = first.bitmap.Pixels[i].Alpha;
            Assert.Equal(a, second.bitmap.Pixels[i].Alpha);
            Assert.Equal(a, second.bitmap.Pixels[i].Red);
        }
        second.FillText("Rainbow!", (10, 32));
        Assert.Equal(8, fonts.TextCache.GlyphMisses);
        Assert.Equal(2, fonts.TextCache.LayoutMisses);
    }

    [Fact]
    public void CountersRemainOpenAndRotatedTextUsesTheOutlinePath()
    {
        using var context = new SoftwareContext(80, 80) { Fonts = new Catalog(Xui.Core.Fonts.Inter.Source) };
        context.SetFont(new Xui.Core.Canvas.Font(40, "Inter"));
        context.FillText("O", (10, 48));
        Assert.Equal(0, context.bitmap[25, 34].Alpha);
        Assert.Contains(context.bitmap.Pixels, pixel => pixel.Alpha == 255);
        Assert.Contains(context.bitmap.Pixels, pixel => pixel.Alpha is > 0 and < 255);
        context.Rotate(0.1f);
        context.FillText("X", (10, 48));
        Assert.Equal(1, context.Fonts.TextCache.GlyphMisses);
    }
}
