using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.GPU;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.Canvas.Filter;
using Xui.Core.Math2D;
using Xui.Core.Canvas.Symbols;

namespace Xui.Middleware.DevTools;

// Reused for native frames; capture gets its own adapter. Only image resources
// change between the two branches, including images used as paint patterns.
internal sealed class ImageContext(IContext inner, bool capture = false) : IContext
{
    internal IContext Inner => inner;
    private IImage Image(IImage image) => image is DevToolsImage paired
        ? capture ? paired.Capture : paired.Native : image;

    public void DrawSymbol(SymbolContent content)
    {
        // Resolve images inside reusable definitions once, then keep native symbol
        // placement/caching rather than replaying every vector on every frame.
        using (var definition = inner.Symbol(new SymbolOptions { Key = content, Bounds = content.Bounds }))
        {
            if (definition.NeedsDrawing)
            {
                try { content.Replay(new ImageContext(definition.Context, capture)); }
                catch { definition.Cancel(); throw; }
            }
        }
        inner.UseSymbol(content);
    }
    public CompositionGroup Group(scoped in GroupOptions options) => inner.Group(in options);
    public bool GpuSurface(scoped in GroupOptions options) => inner.GpuSurface(in options);
    public bool GpuSurface(scoped in GroupOptions options, out GpuSurfaceFailure failure) => inner.GpuSurface(in options, out failure);
    public void EndGroup() => inner.EndGroup();

    public void SetFilter() => inner.SetFilter();
    public void SetFilter(Brightness brightness) => inner.SetFilter(brightness);

    public void Save() => inner.Save();
    public void Restore() => inner.Restore();

    nfloat IPenContext.GlobalAlpha { set => inner.GlobalAlpha = value; }
    LineCap IPenContext.LineCap { set => inner.LineCap = value; }
    LineJoin IPenContext.LineJoin { set => inner.LineJoin = value; }
    nfloat IPenContext.LineWidth { set => inner.LineWidth = value; }
    nfloat IPenContext.MiterLimit { set => inner.MiterLimit = value; }
    nfloat IPenContext.LineDashOffset { set => inner.LineDashOffset = value; }
    public void SetLineDash(ReadOnlySpan<nfloat> s) => inner.SetLineDash(s);
    public void SetFill(Color c) => inner.SetFill(c);
    public void SetFill(LinearGradient g) => inner.SetFill(g);
    public void SetFill(RadialGradient g) => inner.SetFill(g);
    public void SetFill(ImagePattern p) => inner.SetFill(new ImagePattern(Image(p.Image), p.Repetition));
    public void SetStroke(Color c) => inner.SetStroke(c);
    public void SetStroke(LinearGradient g) => inner.SetStroke(g);
    public void SetStroke(RadialGradient g) => inner.SetStroke(g);
    public void SetStroke(ImagePattern p) => inner.SetStroke(new ImagePattern(Image(p.Image), p.Repetition));

    public void Translate(Vector v) => inner.Translate(v);
    public void Rotate(nfloat angle) => inner.Rotate(angle);
    public void Scale(Vector v) => inner.Scale(v);
    public void SetTransform(AffineTransform t) => inner.SetTransform(t);
    public void Transform(AffineTransform m) => inner.Transform(m);

    public void FillRect(Rect r) => inner.FillRect(r);
    public void StrokeRect(Rect r) => inner.StrokeRect(r);

    public void BeginPath() => inner.BeginPath();
    public void MoveTo(Point p) => inner.MoveTo(p);
    public void LineTo(Point p) => inner.LineTo(p);
    public void ClosePath() => inner.ClosePath();
    public void CurveTo(Point cp, Point to) => inner.CurveTo(cp, to);
    public void CurveTo(Point cp1, Point cp2, Point to) => inner.CurveTo(cp1, cp2, to);
    public void ArcTo(Point cp1, Point cp2, nfloat r) => inner.ArcTo(cp1, cp2, r);
    public void Arc(Point c, nfloat r, nfloat s, nfloat e, Winding w = Winding.ClockWise) => inner.Arc(c, r, s, e, w);
    public void Ellipse(Point c, nfloat rx, nfloat ry, nfloat rot, nfloat s, nfloat e, Winding w = Winding.ClockWise) => inner.Ellipse(c, rx, ry, rot, s, e, w);
    public void Rect(Rect r) => inner.Rect(r);
    public void RoundRect(Rect r, nfloat radius) => inner.RoundRect(r, radius);
    public void RoundRect(Rect r, CornerRadius cr) => inner.RoundRect(r, cr);

    public void Fill(FillRule rule = FillRule.NonZero) => inner.Fill(rule);
    public void Stroke() => inner.Stroke();

    public void Clip() => inner.Clip();

    TextAlign ITextDrawingContext.TextAlign { set => inner.TextAlign = value; }
    TextBaseline ITextDrawingContext.TextBaseline { set => inner.TextBaseline = value; }
    public void FillText(string text, Point p) => inner.FillText(text, p);
    public void FillText(ReadOnlySpan<char> text, Point p) => inner.FillText(text, p);

    public void SetFont(Font font) => inner.SetFont(font);
    public TextMetrics MeasureText(string text) => inner.MeasureText(text);
    public TextMetrics MeasureText(ReadOnlySpan<char> text) => inner.MeasureText(text);

    public void DrawAtlas(IImage atlas, AtlasSpriteBatch batch) => inner.DrawAtlas(Image(atlas), batch);
    public void DrawImage(IImage image, Rect dest) => inner.DrawImage(Image(image), dest);
    public void DrawImage(IImage image, Rect dest, nfloat opacity) => inner.DrawImage(Image(image), dest, opacity);
    public void DrawImage(IImage image, Rect src, Rect dest, nfloat op) => inner.DrawImage(Image(image), src, dest, op);

    public void Dispose() => inner.Dispose();
}
