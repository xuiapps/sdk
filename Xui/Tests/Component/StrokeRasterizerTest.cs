using System.Runtime.CompilerServices;
using Xui.Core.Canvas;
using Xui.Runtime.Software;

namespace Xui.Tests.Component;

public class StrokeRasterizerTest
{
    [Theory]
    [InlineData(LineCap.Butt, 0, 0)]
    [InlineData(LineCap.Square, 255, 255)]
    [InlineData(LineCap.Round, 255, 0)]
    public void OpenLineHasSelectedCap(LineCap cap, int middle, int corner)
    {
        var ctx = new SoftwareContext(32, 24) { LineWidth = 10, LineCap = cap };
        ctx.MoveTo((10, 10));
        ctx.LineTo((20, 10));
        ctx.Stroke();
        Assert.Equal(middle, (int)ctx.bitmap[6, 10].Alpha);
        Assert.Equal(corner, (int)ctx.bitmap[5, 5].Alpha);
        Assert.Equal(255, (int)ctx.bitmap[15, 10].Alpha);
    }

    [Theory]
    [InlineData(LineJoin.Bevel, 10, 0)]
    [InlineData(LineJoin.Round, 10, 0)]
    [InlineData(LineJoin.Miter, 10, 128)]
    [InlineData(LineJoin.Miter, 1, 0)]
    public void ClosedCornerRespectsJoinAndLimit(LineJoin join, int limit, int outer)
    {
        var ctx = new SoftwareContext(32, 32) { LineWidth = 10, LineJoin = join, MiterLimit = limit };
        ctx.SetStroke(new Color(0xff000080));
        ctx.Rect((10, 10, 14, 14));
        ctx.Stroke();
        Assert.Equal(outer, (int)ctx.bitmap[5, 5].Alpha);
        Assert.Equal(128, (int)ctx.bitmap[10, 10].Alpha);
        Assert.Equal(0, (int)ctx.bitmap[17, 17].Alpha);
    }

    [Fact]
    public void AcuteMiterFallsBackToBevelBeyondLimit()
    {
        byte[] Stroke(LineJoin join, int limit)
        {
            var ctx = new SoftwareContext(48, 32) { LineWidth = 4, LineJoin = join, MiterLimit = limit };
            ctx.MoveTo((5, 16));
            ctx.LineTo((28, 16));
            ctx.LineTo((6, 24));
            ctx.Stroke();
            return ctx.bitmap.AsBytes().ToArray();
        }
        byte[] bevel = Stroke(LineJoin.Bevel, 10);
        Assert.Equal(bevel, Stroke(LineJoin.Miter, 2));
        Assert.False(bevel.SequenceEqual(Stroke(LineJoin.Miter, 10)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void NorthWallMatchesBakedCoreGraphicsOutline(int scale)
    {
        // Office.svg exterior-north-1, L0. Crop at world (18, 139).
        var ctx = new SoftwareContext((uint)(250 * scale), (uint)(12 * scale))
        {
            LineWidth = (nfloat)3.5 * scale, LineCap = LineCap.Square
        };
        ctx.MoveTo((6 * scale, 6 * scale));
        ctx.LineTo((244 * scale, 6 * scale));
        ctx.SetStroke(new Color(0x6a9fb9ff));
        ctx.Stroke();

        // XFPG v1 quad 430 is the filled CoreGraphics outline for this wall.
        using var reader = new BinaryReader(File.OpenRead(StructureAsset()));
        Assert.Equal("XFPG"u8.ToArray(), reader.ReadBytes(4));
        Assert.Equal(1, reader.ReadInt32());
        Assert.Equal(0, reader.ReadInt32());
        Assert.True(reader.ReadInt32() > 430);
        reader.BaseStream.Seek(430 * 88, SeekOrigin.Current);
        var reference = new SoftwareContext(ctx.bitmap.Width, ctx.bitmap.Height);
        for (int i = 0; i < 4; i++)
        {
            nfloat x = (nfloat)(reader.ReadSingle() - 18) * scale;
            nfloat y = (nfloat)(reader.ReadSingle() - 139) * scale;
            if (i == 0) reference.MoveTo((x, y));
            else reference.LineTo((x, y));
            Assert.Equal(0f, reader.ReadSingle());
            Assert.Equal(0f, reader.ReadSingle());
            Assert.Equal(1f, reader.ReadSingle());
        }
        reference.ClosePath();
        reference.SetFill(new Color(0x6a9fb9ff));
        reference.Fill();
        Assert.Equal(reference.bitmap.AsBytes().ToArray(), ctx.bitmap.AsBytes().ToArray());
    }

    private static string StructureAsset([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "../../Apps/DemoApp/Assets/FloorplanGpu/structure-l0.bin");
}
