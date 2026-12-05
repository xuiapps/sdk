using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Desktop;

internal static class DesktopStyle
{
    public static readonly NFloat WindowRightInset = 7;
    public static readonly Color Ink = new(0x282333FF);
    public static readonly Color Muted = new(0x777181FF);
    public static readonly Color Accent = XuiLogo.AccentColor;
    public static readonly Color Line = new(0xE4E5E9FF);
    public static readonly Color Canvas = new(0xF6F7F9FF);
    public static void Text(IContext ctx, string text, Point at, NFloat size = default, Color? color = null, FontWeight? weight = null)
    {
        ctx.SetFont(new Font(size == 0 ? 13 : size, "Inter", weight ?? FontWeight.Normal));
        ctx.TextAlign = TextAlign.Left;
        ctx.TextBaseline = TextBaseline.Top;
        ctx.SetFill(color ?? Ink);
        ctx.FillText(text, at);
    }
    public static void Surface(IContext ctx, Rect rect, Color color, NFloat radius = default)
    {
        ctx.BeginPath(); ctx.RoundRect(rect, radius == 0 ? 12 : radius);
        ctx.SetFill(color); ctx.Fill();
    }
}
