using Xui.Runtime.Software;
using System.Runtime.CompilerServices;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Runtime.Software.Actual;

namespace Xui.Tests;

// Coordinates for annotations are local to the panel, independent of the grid.
internal interface IAnnotation
{
    void Draw(IContext canvas);
}

internal sealed record Arrow(params Point[] Points) : IAnnotation
{
    public void Draw(IContext c)
    {
        if (Points.Length < 2) throw new ArgumentException("An arrow needs at least two points.");
        var tip = Points[^1];
        var delta = tip - Points[^2];
        c.Save();
        c.SetStroke(Storyboard.Gold);
        c.LineWidth = 3;
        c.BeginPath();
        c.MoveTo(Points[0]);
        foreach (var point in Points.AsSpan(1)) c.LineTo(point);
        c.Stroke();
        c.Translate((tip.X, tip.Y));
        c.Rotate(nfloat.Atan2(delta.Y, delta.X));
        c.BeginPath();
        c.MoveTo((-8,-7)); c.LineTo((0,0)); c.LineTo((-8,7));
        c.Stroke();
        c.Restore();
    }
}

internal sealed record Highlight(Rect Bounds) : IAnnotation
{
    public void Draw(IContext c)
    {
        c.Save();
        c.SetStroke(new Color(0xDB6234FF));
        c.LineWidth = 3;
        c.BeginPath(); c.RoundRect(Bounds, 8); c.Stroke();
        c.Restore();
    }
}

internal sealed record TextBubble(string Text, Point Origin, Point Tip) : IAnnotation
{
    public void Draw(IContext c)
    {
        c.Save();
        c.SetFont(new Font(13, "Inter", FontWeight.Bold));
        var width = c.MeasureText(Text).Size.Width + 24;
        var x = Origin.X;
        var y = Origin.Y;
        var edge = Tip.Y < y ? y : y + 30;
        var tail = nfloat.Clamp(Tip.X, x + 15, x + width - 15);
        c.SetFill(Storyboard.Ink);
        c.BeginPath(); c.RoundRect((x,y,width,30), 8); c.Fill();
        c.BeginPath(); c.MoveTo((tail-7,edge)); c.LineTo(Tip); c.LineTo((tail+7,edge)); c.ClosePath(); c.Fill();
        c.SetFill(Storyboard.Gold);
        c.TextBaseline = TextBaseline.Middle;
        c.FillText(Text, (x+12,y+15));
        c.Restore();
    }
}

/// <summary>Draw panels immediately so a test can advance the same simulation between captures.</summary>
internal sealed class Storyboard
{
    internal static readonly Color Ink = new(0x203936FF), Gold = new(0xFFDA87FF);
    private const int Gap = 40, Header = 52, Margin = 24;
    private readonly IContext canvas;
    private readonly int width, height, columns;
    private int count;

    private Storyboard(IContext canvas, int width, int height, int columns)
    {
        this.canvas = canvas;
        this.width = width;
        this.height = height;
        this.columns = columns;
    }

    public void Panel(string caption, View view, params IAnnotation[] annotations)
    {
        int col = count % columns, row = count / columns;
        int x = Margin + col * (width + Gap), y = Header + row * (height + Header + Gap);
        var c = canvas;
        c.Save();
        c.Translate((x,y));
        if (col > 0)
            new Arrow((-Gap+6,height/2),(-7,height/2)).Draw(c);
        else if (row > 0)
        {
            int from = width/2 + (columns-1)*(width+Gap);
            new Arrow((from,-Header-Gap+5),(from,-Header-Gap/2),
                (width/2,-Header-Gap/2),(width/2,-Header-5)).Draw(c);
        }
        c.SetFont(new Font(18, "Inter", FontWeight.Bold));
        c.TextBaseline = TextBaseline.Alphabetic;
        c.SetFill(Gold);
        c.FillText($"{++count}   {caption}", (0,-16));
        c.Save();
        c.BeginPath(); c.Rect((0,0,width,height)); c.Clip();
        Size size = (width,height);
        var frame = new LayoutFrameContext(default, default, c, c, default);
        var update = new LayoutUpdate(LayoutPass.Measure | LayoutPass.Arrange | LayoutPass.Render,
            new MeasureConstraints(size, LayoutSizeMode.Exact, LayoutSizeMode.Exact),
            new ArrangeConstraints(size, default, (0,0)));
        LayoutMeasurements measures = default;
        view.Update(in frame, in update, ref measures);
        c.Restore();
        foreach (var annotation in annotations) annotation.Draw(c);
        c.Restore();
    }

    public static void Verify(string name, int width, int height, int columns, int panels,
        Action<Storyboard> scenario, Func<string, string, string>? normalizeActual = null,
        [CallerFilePath] string source = "")
    {
        int rows = (panels + columns - 1) / columns;
        int w = Margin*2 + columns*width + (columns-1)*Gap;
        int h = Margin + rows*(height+Header) + (rows-1)*Gap;
        void Draw(IContext c)
        {
            c.SetFill(Ink);
            c.FillRect((0,0,w,h));
            var board = new Storyboard(c,width,height,columns);
            scenario(board);
            Assert.Equal(panels,board.count);
        }

        string output = Path.Combine(AppContext.BaseDirectory, name);
        using (var stream = File.Create(output + ".svg"))
        using (var svg = new SvgDrawingContext((w,h), stream, Xui.Core.Fonts.Inter.URIs))
            Draw(svg);
        using (var bitmap = new SoftwareContext((uint)w,(uint)h) { Fonts = new(Xui.Core.Fonts.Inter.URIs) })
        using (var stream = File.Create(output + ".png"))
        {
            Draw(bitmap);
            bitmap.SavePng(stream);
        }
        string baseline = Path.Combine(Path.GetDirectoryName(source)!, "Snapshots", name + ".svg");
        Assert.True(File.Exists(baseline), $"Review {output}.svg before adding {baseline}.");
        var expected = File.ReadAllText(baseline);
        var actual = File.ReadAllText(output + ".svg");
        Assert.Equal(expected, normalizeActual?.Invoke(expected, actual) ?? actual, ignoreLineEndingDifferences: true);
    }
}
