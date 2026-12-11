using Xui.Core.Math2D;

namespace Xui.Core.Canvas;

internal static class BoxPainter
{
    // One clockwise quarter ellipse per corner, in top-left, top-right, bottom-right, bottom-left order.
    private readonly record struct Corner(Point Center, nfloat Rx, nfloat Ry, double Start)
    {
        public Point At(double angle) => (Center.X + Rx * (nfloat)Math.Cos(angle), Center.Y + Ry * (nfloat)Math.Sin(angle));

        public void Arc(IPathBuilder path, double from, double to)
        {
            if (from == to) return;
            var end = At(to);
            if (Rx == 0 || Ry == 0) { path.LineTo(end); return; }
            var begin = At(from);
            nfloat k = (nfloat)(4.0 / 3 * Math.Tan((to - from) / 4));
            path.CurveTo(
                (begin.X - k * Rx * (nfloat)Math.Sin(from), begin.Y + k * Ry * (nfloat)Math.Cos(from)),
                (end.X + k * Rx * (nfloat)Math.Sin(to), end.Y - k * Ry * (nfloat)Math.Cos(to)), end);
        }
    }

    private const double Quarter = Math.PI / 2;

    internal static void Draw(IBoxDrawingContext ctx, Rect bounds, BoxDecoration decoration)
    {
        ArgumentNullException.ThrowIfNull(decoration);
        ctx.BeginPath();
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var border = decoration.Border;
        Span<BoxBorderSide> sides = [border.Top, border.Right, border.Bottom, border.Left];
        Span<nfloat> widths = stackalloc nfloat[4];
        for (int i = 0; i < 4; i++) widths[i] = nfloat.Max(0, sides[i].Width);
        Fit(ref widths[0], ref widths[2], bounds.Height);
        Fit(ref widths[1], ref widths[3], bounds.Width);
        var inner = new Rect(bounds.X + widths[3], bounds.Y + widths[0],
            nfloat.Max(0, bounds.Width - widths[3] - widths[1]), nfloat.Max(0, bounds.Height - widths[0] - widths[2]));
        var radii = RoundedRect.Clamp(bounds.Size, CornerRadius.Max(CornerRadius.Zero, decoration.Radius));
        Span<nfloat> r = [radii.TopLeft, radii.TopRight, radii.BottomRight, radii.BottomLeft];
        Span<Corner> outer = stackalloc Corner[4], inset = stackalloc Corner[4];
        Span<double> split = stackalloc double[4];
        for (int i = 0; i < 4; i++)
        {
            bool left = i is 0 or 3, top = i < 2;
            nfloat rx = nfloat.Max(0, r[i] - widths[left ? 3 : 1]);
            nfloat ry = nfloat.Max(0, r[i] - widths[top ? 0 : 2]);
            if (rx == 0 || ry == 0) rx = ry = 0;
            outer[i] = MakeCorner(bounds, i, r[i], r[i]);
            inset[i] = MakeCorner(inner, i, rx, ry);
            double previous = widths[(i + 3) % 4], next = widths[i];
            split[i] = outer[i].Start + (previous + next == 0 ? 0.5 : previous / (previous + next)) * Quarter;
        }
        // A wide opposite border can truncate the padding box beyond an outer corner's centre.
        nfloat f = 1;
        Limit(ref f, inset[0].Rx + inset[1].Rx, inner.Width);
        Limit(ref f, inset[3].Rx + inset[2].Rx, inner.Width);
        Limit(ref f, inset[0].Ry + inset[3].Ry, inner.Height);
        Limit(ref f, inset[1].Ry + inset[2].Ry, inner.Height);
        if (f < 1)
            for (int i = 0; i < 4; i++) inset[i] = MakeCorner(inner, i, inset[i].Rx * f, inset[i].Ry * f);

        ctx.Save();
        try
        {
            var layers = decoration.Backgrounds;
            for (int i = layers.Length - 1; i >= 0; i--)
            {
                var layer = layers[i];
                bool padding = layer.Clip == BackgroundBox.PaddingBox;
                var box = padding ? inner : bounds;
                if (box.Width == 0 || box.Height == 0) continue;
                ctx.BeginPath();
                Outline(ctx, padding ? inset : outer);
                if (layer.Image is { } image)
                {
                    ctx.Save();
                    try
                    {
                        ctx.Clip();
                        var dest = layer.Destination is { } d ? new Rect(box.X + d.X, box.Y + d.Y, d.Width, d.Height) : box;
                        ctx.DrawImage(image, dest);
                    }
                    finally { ctx.Restore(); }
                }
                else
                {
                    ctx.SetFill(layer.Color);
                    ctx.Fill();
                }
            }

            if (border.Top.Color.Equals(border.Right.Color) && border.Top.Color.Equals(border.Bottom.Color)
                && border.Top.Color.Equals(border.Left.Color))
            {
                if (border.Top.Color.IsTransparent || widths[0] + widths[1] + widths[2] + widths[3] == 0) return;
                ctx.BeginPath();
                Outline(ctx, outer);
                if (inner.Width > 0 && inner.Height > 0) Outline(ctx, inset);
                ctx.SetFill(border.Top.Color);
                ctx.Fill(FillRule.EvenOdd);
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                if (widths[i] == 0 || sides[i].Color.IsTransparent) continue;
                int j = (i + 1) % 4;
                ctx.BeginPath();
                ctx.MoveTo(outer[i].At(split[i]));
                outer[i].Arc(ctx, split[i], outer[i].Start + Quarter);
                ctx.LineTo(outer[j].At(outer[j].Start));
                outer[j].Arc(ctx, outer[j].Start, split[j]);
                ctx.LineTo(inset[j].At(split[j]));
                inset[j].Arc(ctx, split[j], inset[j].Start);
                ctx.LineTo(inset[i].At(inset[i].Start + Quarter));
                inset[i].Arc(ctx, inset[i].Start + Quarter, split[i]);
                ctx.ClosePath();
                ctx.SetFill(sides[i].Color);
                ctx.Fill();
            }
        }
        finally { ctx.Restore(); ctx.BeginPath(); }
    }

    private static void Fit(ref nfloat a, ref nfloat b, nfloat length)
    {
        if (a + b <= length) return;
        a = length * (a / (a + b));
        b = length - a;
    }

    private static void Limit(ref nfloat scale, nfloat sum, nfloat length)
    {
        if (sum > length) scale = nfloat.Min(scale, length / sum);
    }

    private static Corner MakeCorner(Rect box, int i, nfloat rx, nfloat ry) =>
        new((i is 0 or 3 ? box.X + rx : box.Right - rx, i < 2 ? box.Y + ry : box.Bottom - ry),
            rx, ry, Math.PI + i * Quarter);

    private static void Outline(IPathBuilder path, ReadOnlySpan<Corner> corners)
    {
        path.MoveTo(corners[0].At(corners[0].Start));
        for (int i = 0; i < 4; i++)
        {
            var corner = corners[i];
            if (i != 0) path.LineTo(corner.At(corner.Start));
            corner.Arc(path, corner.Start, corner.Start + Quarter);
        }
        path.ClosePath();
    }
}
