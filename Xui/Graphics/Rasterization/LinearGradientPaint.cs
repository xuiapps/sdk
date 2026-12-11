using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Graphics.Rasterization;

/// <summary>A snapshot of Canvas gradient stops, with endpoints in destination pixel coordinates.</summary>
public sealed class LinearGradientPaint
{
    private readonly Point start;
    private readonly Vector direction;
    private readonly GradientStop[] stops;
    private readonly System.Runtime.InteropServices.NFloat lengthSquared;

    public LinearGradientPaint(LinearGradient gradient)
    {
        start = gradient.StartPoint;
        direction = gradient.EndPoint - start;
        lengthSquared = direction.MagnitudeSquared;
        stops = gradient.GradientStops.ToArray();
    }

    internal Color Sample(Point p)
    {
        if (stops.Length == 0 || lengthSquared == 0) return default;
        var t = Vector.Dot(p - start, direction) / lengthSquared;
        if (t < stops[0].Offset) return stops[0].Color;
        for (int i = 1; i < stops.Length; i++)
        {
            if (t >= stops[i].Offset) continue;
            var a = stops[i - 1];
            var b = stops[i];
            var f = (t - a.Offset) / (b.Offset - a.Offset);
            return new Color(a.Color.Red + f * (b.Color.Red - a.Color.Red),
                a.Color.Green + f * (b.Color.Green - a.Color.Green),
                a.Color.Blue + f * (b.Color.Blue - a.Color.Blue),
                a.Color.Alpha + f * (b.Color.Alpha - a.Color.Alpha));
        }
        return stops[^1].Color;
    }
}
