using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using N = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Docs.State.Gifts;

internal sealed class GiftColumns : ViewCollection
{
    private static N Column(N width) => width >= 660 ? (width - 24) / 2 : width;
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        N width = N.IsFinite(available.Width) ? available.Width : 720;
        var left = this[0].Measure((Column(width), N.PositiveInfinity), context);
        var right = this[1].Measure((Column(width), N.PositiveInfinity), context);
        return (width, width >= 660 ? N.Max(left.Height, right.Height) : left.Height + 16 + right.Height);
    }

    protected override void ArrangeCore(Rect r, IMeasureContext context)
    {
        var w = Column(r.Width);
        var h = this[0].Measure((w, N.PositiveInfinity), context).Height;
        this[0].Arrange(new(r.X, r.Y, w, h), context);
        bool wide = r.Width >= 660;
        this[1].Arrange(new(wide ? r.X + w + 24 : r.X, wide ? r.Y : r.Y + h + 16,
            w, wide ? r.Height : r.Height - h - 16), context);
    }
}

internal sealed class GiftTray : ViewCollection
{
    private int capacity;
    public int Capacity { get => capacity; set => SetViewProperty(ref capacity, value); }
    private const int Lid = 36, Row = 91;
    protected override Size MeasureCore(Size size, IMeasureContext context) => (size.Width, Lid + Capacity / 2 * Row + 12);
    protected override void ArrangeCore(Rect r, IMeasureContext context)
    {
        var w = (r.Width - 16) / 2;
        foreach (var tile in children.OfType<GiftTile>())
        {
            var span = tile.Item is { } g ? GiftBox.Catalog[g].Spaces : 1;
            tile.Arrange(new(r.X + 8 + tile.Slot % 2 * w, r.Y + Lid + tile.Slot / 2 * Row, w * span, Row), context);
        }
    }

    protected override void RenderCore(IContext c)
    {
        var r = Frame;
        c.BeginPath();
        c.MoveTo((r.X + 12, r.Y + 2)); c.LineTo((r.Right - 12, r.Y + 2));
        c.LineTo((r.Right - 2, r.Y + Lid)); c.LineTo((r.X + 2, r.Y + Lid)); c.ClosePath();
        c.SetFill(GiftArt.Peach); c.Fill(); c.SetStroke(GiftArt.Plum); c.LineWidth = 2; c.Stroke();
        GiftArt.Panel(c, new(r.X, r.Y + Lid - 2, r.Width, r.Height - Lid + 2), 8, GiftArt.Plum);
        var w = (r.Width - 16) / 2;
        for (int i = 0; i < Capacity; i++)
            GiftArt.Panel(c, new(r.X + 9 + i % 2 * w, r.Y + Lid + i / 2 * Row, w - 2, Row - 2), 8, GiftArt.Cream);
        base.RenderCore(c);
    }
}

internal sealed class WrappedGift : View
{
    protected override Size MeasureCore(Size s, IMeasureContext c) => (s.Width, 170);
    protected override void RenderCore(IContext c)
    {
        var r = Frame;
        GiftArt.Panel(c, new(r.X, r.Y, r.Width, 164), 12, GiftArt.Lilac);
        GiftArt.Panel(c, new(r.Center.X - 12, r.Y, 24, 164), 0, GiftArt.Plum);
        GiftArt.Panel(c, new(r.X, r.Y + 63, r.Width, 22), 0, GiftArt.Plum);
        GiftArt.Star(c, r.Center.X, r.Y + 74, 26);
    }
}
