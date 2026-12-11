using System;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Graphics.Rasterization;
using Xui.Runtime.Software.Actual;

namespace Xui.Runtime.Software;

public partial class SoftwareContext
{
    private GradientStop[] Stops(ReadOnlySpan<GradientStop> source)
    {
        var stops = source.ToArray();
        for (int i = 0; i < stops.Length; i++) stops[i].Color = state.Filter.Apply(stops[i].Color);
        return stops;
    }

    private Paint Linear(LinearGradient g)
    {
        var gradient = new LinearGradientPaint(new(g.StartPoint, g.EndPoint, Stops(g.GradientStops)));
        var inverse = DeviceTransform.Inverse;
        return new(default, p => gradient.Sample(inverse * p));
    }

    public void SetFill(RadialGradient g) => state.Fill = Radial(g);
    public void SetStroke(RadialGradient g) => state.Stroke = Radial(g);
    private Paint Radial(RadialGradient g)
    {
        var inverse = DeviceTransform.Inverse;
        var ramp = new LinearGradientPaint(new((0, 0), (1, 0), Stops(g.GradientStops)));
        var start = g.StartCenter;
        var delta = g.EndCenter - start;
        var radius = g.StartRadius;
        var dr = g.EndRadius - radius;
        var a = delta.MagnitudeSquared - dr * dr;
        return new(default, p =>
        {
            var v = inverse * p - start;
            var b = -2 * (Vector.Dot(v, delta) + radius * dr);
            var c = v.MagnitudeSquared - radius * radius;
            var disc = b * b - 4 * a * c;
            if (disc < 0 || (a == 0 && b == 0)) return default;
            var root = nfloat.Sqrt(disc);
            var t0 = a == 0 ? -c / b : (-b - root) / (2 * a);
            var t1 = a == 0 ? t0 : (-b + root) / (2 * a);
            var t = nfloat.Max(t0, t1);
            if (radius + t * dr < 0) t = nfloat.Min(t0, t1);
            return radius + t * dr < 0 ? default : ramp.Sample((t, 0));
        });
    }

    public void SetFill(ImagePattern pattern) => state.Fill = Pattern(pattern);
    public void SetStroke(ImagePattern pattern) => state.Stroke = Pattern(pattern);
    private Paint Pattern(ImagePattern pattern)
    {
        if (pattern.Image is not SoftwareImage { Content: { } image }) return default;
        var repeat = pattern.Repetition;
        var inverse = DeviceTransform.Inverse;
        return new(default, p => Sample(image, inverse * p, repeat, false));
    }

    public void DrawImage(IImage image, Rect dest) => DrawImage(image, dest, 1);
    public void DrawImage(IImage image, Rect dest, nfloat opacity) =>
        DrawImage(image, new Rect(0, 0, image.Size.Width, image.Size.Height), dest, opacity);

    public void DrawImage(IImage image, Rect source, Rect dest, nfloat opacity)
    {
        if (image is not SoftwareImage { Content: { } data } || dest.Width <= 0 || dest.Height <= 0 ||
            source.Width <= 0 || source.Height <= 0 || opacity <= 0) return;
        var inverse = DeviceTransform.Inverse;
        FillPath(Rectangle(dest), FillRule.NonZero, new(default, p =>
        {
            var q = inverse * p;
            Point uv = (source.X + (q.X - dest.X) * source.Width / dest.Width,
                source.Y + (q.Y - dest.Y) * source.Height / dest.Height);
            if (uv.X < 0 || uv.Y < 0 || uv.X >= data.Size.Width || uv.Y >= data.Size.Height) return default;
            var color = Sample(data, uv, PatternRepeat.NoRepeat, true);
            color.Alpha *= nfloat.Min(1, opacity);
            return color;
        }));
    }

    private static Color Sample(SoftwareImage.Resource image, Point p, PatternRepeat repeat, bool clamp)
    {
        int w = (int)image.Size.Width, h = (int)image.Size.Height;
        var pixels = image.Pixels;
        var x = p.X - (nfloat)0.5;
        var y = p.Y - (nfloat)0.5;
        int left = (int)nfloat.Floor(x), top = (int)nfloat.Floor(y);
        nfloat r = 0, g = 0, b = 0, a = 0;
        for (int dy = 0; dy <= 1; dy++)
        for (int dx = 0; dx <= 1; dx++)
        {
            int ix = left + dx, iy = top + dy;
            if (clamp) { ix = Math.Clamp(ix, 0, w - 1); iy = Math.Clamp(iy, 0, h - 1); }
            if (repeat is PatternRepeat.Repeat or PatternRepeat.RepeatX) ix = (ix % w + w) % w;
            if (repeat is PatternRepeat.Repeat or PatternRepeat.RepeatY) iy = (iy % h + h) % h;
            if ((uint)ix >= w || (uint)iy >= h) continue;
            int k = (iy * w + ix) * 4;
            var weight = (1 - nfloat.Abs(x - (left + dx))) * (1 - nfloat.Abs(y - (top + dy))) * pixels[k + 3] / 255;
            a += weight; r += weight * pixels[k]; g += weight * pixels[k + 1]; b += weight * pixels[k + 2];
        }
        return a == 0 ? default : new Color(r / (255 * a), g / (255 * a), b / (255 * a), a);
    }
}
