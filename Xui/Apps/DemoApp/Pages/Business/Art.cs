using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Pages.Business;

internal static class Art
{
    internal static void Box(IContext c, Rect rect, NFloat radius, uint color)
    {
        c.SetFill(new Color(color));
        c.BeginPath(); c.RoundRect(rect,radius); c.Fill();
    }

    internal static void Text(IContext c, string value, NFloat x, NFloat y, NFloat size,
        uint color, TextAlign align = TextAlign.Left, bool bold = false)
    {
        c.SetFont(new Font(size,"Inter",bold ? FontWeight.Bold : FontWeight.Medium));
        c.TextAlign = align;
        c.TextBaseline = TextBaseline.Middle;
        c.SetFill(new Color(color));
        c.FillText(value,(x,y));
    }

    internal static void Stroke(IContext c, uint color, NFloat width, params ReadOnlySpan<Point> points)
    {
        c.SetStroke(new Color(color));
        c.LineCap = LineCap.Round;
        c.LineJoin = LineJoin.Round;
        c.LineWidth = width;
        c.BeginPath(); c.MoveTo(points[0]);
        foreach (var p in points[1..]) c.LineTo(p);
        c.Stroke();
    }

    internal static void Oval(IContext c, NFloat x, NFloat y, NFloat rx, NFloat ry, uint color, NFloat angle = default)
    {
        c.SetFill(new Color(color));
        c.BeginPath(); c.Ellipse((x,y),rx,ry,angle,0,2*NFloat.Pi); c.Fill();
    }

}
