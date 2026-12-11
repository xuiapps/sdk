using System;
using System.Collections.Generic;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Filter;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.Math2D;
using Xui.Graphics.Rasterization;
using Xui.Runtime.Software.Font;
using CanvasFont = Xui.Core.Canvas.Font;

namespace Xui.Runtime.Software;

public partial class SoftwareContext : IContext
{
    private readonly record struct Paint(Color Color, Func<Point, Color>? Sample);
    private struct State()
    {
        public Paint Fill = new(Colors.Black, null), Stroke = new(Colors.Black, null);
        public AffineTransform Transform = AffineTransform.Identity;
        public MeshClip? Clip;
        public nfloat Width = 1, Miter = 10, Alpha = 1, DashOffset;
        public LineCap Cap;
        public LineJoin Join;
        public nfloat[] Dashes = [];
        public FilterState Filter;
        public CanvasFont Font = new();
        public TextAlign Align;
        public TextBaseline Baseline = TextBaseline.Alphabetic;
    }

    private State state = new();
    private readonly Stack<State> stack = new();
    private readonly Stack<int> groupDepths = new();
    public Catalog Fonts { get; init; } = new();
    public void Save() => stack.Push(state);
    public void Restore()
    {
        if (groupDepths.TryPeek(out int depth) && stack.Count <= depth)
            throw new InvalidOperationException("Close the current group before restoring its enclosing state.");
        state = stack.Pop();
    }
    public void Dispose() { }
    public void Translate(Vector offset) => Transform(AffineTransform.Translate(offset));
    public void Rotate(nfloat angle) => Transform(AffineTransform.Rotate(angle));
    public void Scale(Vector scale) => Transform(AffineTransform.Scale(scale));
    public void Transform(AffineTransform matrix) => state.Transform *= matrix;
    public void SetTransform(AffineTransform matrix) => state.Transform = matrix;
    public nfloat GlobalAlpha { set => state.Alpha = nfloat.Clamp(value, 0, 1); }
    public nfloat LineDashOffset { set => state.DashOffset = value; }
    public void SetLineDash(ReadOnlySpan<nfloat> segments) => state.Dashes = segments.ToArray();
    public void SetFilter() => state.Filter = default;
    public void SetFilter(Brightness brightness) => state.Filter = new(brightness);

    private static Path2D Rectangle(Rect rect, nfloat radius = default)
    {
        var shape = new Path2D();
        if (radius == 0) shape.Rect(rect); else shape.RoundRect(rect, radius);
        return shape;
    }
    public void FillRect(Rect rect) => FillPath(Rectangle(rect), FillRule.NonZero, state.Fill);
    public void StrokeRect(Rect rect) => StrokePath(Rectangle(rect));

    public CompositionGroup Group(scoped in GroupOptions options)
    {
        options.Validate();
        Save();
        Transform(options.Transform);
        if (options.Bounds is { } bounds)
        {
            var outline = Rectangle(bounds, options.CornerRadius);
            if (options.Shadow is { } shadow && shadow.Color.Alpha > 0) DrawShadow(bounds, options.CornerRadius, shadow);
            if (options.Backdrop != BackdropMaterial.None)
            {
                var glass = Linear(new LinearGradient((bounds.X, bounds.Y), (bounds.X, bounds.Bottom),
                    [(0, 0xffffffe0u), (1, 0xdbe6ffb8u)]));
                FillPath(outline, FillRule.NonZero, glass);
            }
            if (options.Background is { } background) FillPath(outline, FillRule.NonZero, new(background, null));
            if (options.Border is { } border && border.Width > 0)
            {
                Save();
                try
                {
                    LineWidth = border.Width;
                    SetStroke(border.Color);
                    var inset = border.Width / 2;
                    StrokePath(Rectangle(new(bounds.X + inset, bounds.Y + inset,
                        nfloat.Max(0, bounds.Width - 2 * inset), nfloat.Max(0, bounds.Height - 2 * inset)),
                        nfloat.Max(0, options.CornerRadius - inset)));
                }
                finally { Restore(); }
            }
            if (options.ClipToBounds) ClipPath(outline);
        }
        groupDepths.Push(stack.Count);
        return new CompositionGroup(this, needsRedraw: true);
    }
    public void EndGroup()
    {
        if (!groupDepths.TryPeek(out int depth) || depth != stack.Count)
            throw new InvalidOperationException("Balance Save and Restore before closing a group.");
        groupDepths.Pop();
        Restore();
    }

    public TextAlign TextAlign { set => state.Align = value; }
    public TextBaseline TextBaseline { set => state.Baseline = value; }
    public void SetFont(CanvasFont font) => state.Font = font;
    private TrueTypeFont? ResolveFont(CanvasFont font) =>
        Fonts.FontForFace(new FontFace(font.FontFamily, font.FontWeight, font.FontStyle, font.FontStretch))
        ?? Fonts.FontForFace(new FontFace("Inter", font.FontWeight, font.FontStyle, FontStretch.Normal));

    public TextMetrics MeasureText(string text)
    {
        var font = state.Font;
        var face = ResolveFont(font);
        return face is null ? default : new TextMetrics(
            Fonts.TextCache.Layout(face, text, font.FontSize, state.Align).LineMetrics, face.Metrics(font));
    }
    public void FillText(string text, Point pos)
    {
        var font = state.Font;
        var face = ResolveFont(font);
        if (face is null || text.Length == 0) return;
        var layout = Fonts.TextCache.Layout(face, text, font.FontSize);
        var metrics = face.Metrics(font);
        var dx = state.Align switch { TextAlign.Center => -layout.LineMetrics.Width / 2, TextAlign.Right => -layout.LineMetrics.Width, _ => 0 };
        var dy = state.Baseline switch
        {
            TextBaseline.Top => metrics.EmHeightAscent,
            TextBaseline.Middle => (metrics.EmHeightAscent - metrics.EmHeightDescent) / 2,
            TextBaseline.Bottom or TextBaseline.Ideographic => -metrics.EmHeightDescent,
            TextBaseline.Hanging => -metrics.HangingBaseline,
            _ => 0
        };
        if (DrawCachedText(face, layout, (pos.X + dx, pos.Y + dy), font.FontSize)) return;
        var outline = new Path2D();
        layout.Visit(outline);
        var transform = state.Transform;
        try { Translate((pos.X + dx, pos.Y + dy)); FillPath(outline, FillRule.NonZero, state.Fill); }
        finally { state.Transform = transform; }
    }
}
