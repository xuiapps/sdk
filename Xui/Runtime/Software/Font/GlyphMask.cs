using System;
using System.Collections.Generic;
using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Runtime.Software.Font;

internal sealed record GlyphMask(int Left, int Top, int Width, int Height, byte[] Coverage)
{
    internal static readonly GlyphMask Empty = new(0, 0, 0, 0, []);

    // Geometry is in device pixels. Flatten quadratics to 1/32 pixel, then integrate the
    // area between winding transitions over each row, splitting wherever edge order changes.
    internal static GlyphMask? Create(TrueTypeFont font, int id, double size, int phaseX, int phaseY)
    {
        if (!font.TryGetGlyph(id, out var glyph)) return Empty;
        double scale = size / font.Head!.UnitsPerEm;
        var bounds = glyph.Bounds;
        double x = phaseX / 4.0, y = phaseY / 4.0;
        int left = (int)Math.Floor(bounds.XMin * scale + x), top = (int)Math.Floor(-bounds.YMax * scale + y);
        int width = (int)Math.Ceiling(bounds.XMax * scale + x) - left;
        int height = (int)Math.Ceiling(-bounds.YMin * scale + y) - top;
        if (width <= 0 || height <= 0) return Empty;
        if (width > 256 || height > 256) return null;
        var outline = new Edges(scale, x - left, y - top);
        glyph.Visit(outline);
        var coverage = new byte[width * height];
        outline.Render(width, height, coverage);
        return new(left, top, width, height, coverage);
    }

    private readonly record struct Edge(double X, double Y, double Bottom, double Slope, int Winding)
    {
        public double At(double y) => X + (y - Y) * Slope;
    }

    private sealed class Edges(double scale, double offsetX, double offsetY) : IGlyphPathBuilder
    {
        private readonly List<Edge> edges = [];
        private Point current, start;
        private Point Device(Point p) => ((nfloat)(p.X * scale + offsetX), (nfloat)(p.Y * scale + offsetY));
        public void MoveTo(Point p) => current = start = Device(p);
        public void ClosePath() => Line(start);
        public void LineTo(Point p) => Line(Device(p));
        public void CurveTo(Point control, Point end) => Curve(current, Device(control), Device(end));

        private void Line(Point end)
        {
            var a = current;
            current = end;
            if (a.Y == end.Y) return;
            int winding = a.Y < end.Y ? 1 : -1;
            if (winding < 0) (a, end) = (end, a);
            edges.Add(new(a.X, a.Y, end.Y, (end.X - a.X) / (end.Y - a.Y), winding));
        }

        private void Curve(Point a, Point b, Point c)
        {
            var mid = Point.Lerp(a, c, (nfloat)0.5);
            if (Math.Max(Math.Abs(b.X - mid.X), Math.Abs(b.Y - mid.Y)) <= 1.0 / 16)
            {
                Line(c);
                return;
            }
            var ab = Point.Lerp(a, b, (nfloat)0.5);
            var bc = Point.Lerp(b, c, (nfloat)0.5);
            var m = Point.Lerp(ab, bc, (nfloat)0.5);
            Curve(a, ab, m);
            Curve(m, bc, c);
        }

        public void Render(int width, int height, byte[] pixels)
        {
            var area = new double[width];
            var row = new List<Edge>();
            var active = new List<Edge>();
            var cuts = new List<double>();
            for (int y = 0; y < height; y++)
            {
                Array.Clear(area);
                row.Clear();
                cuts.Clear();
                cuts.Add(y);
                cuts.Add(y + 1);
                foreach (var edge in edges)
                {
                    if (edge.Bottom <= y || edge.Y >= y + 1) continue;
                    cuts.Add(Math.Clamp(edge.Y, y, y + 1));
                    cuts.Add(Math.Clamp(edge.Bottom, y, y + 1));
                    foreach (var other in row)
                    {
                        if (edge.Slope == other.Slope) continue;
                        double cross = y + (other.At(y) - edge.At(y)) / (edge.Slope - other.Slope);
                        if (cross > y && cross < y + 1 && cross > Math.Max(edge.Y, other.Y)
                            && cross < Math.Min(edge.Bottom, other.Bottom)) cuts.Add(cross);
                    }
                    row.Add(edge);
                }
                cuts.Sort();
                for (int i = 1; i < cuts.Count; i++)
                {
                    double top = cuts[i - 1], bottom = cuts[i], mid = (top + bottom) / 2;
                    if (bottom <= top) continue;
                    active.Clear();
                    foreach (var edge in row)
                        if (edge.Y < mid && edge.Bottom > mid) active.Add(edge);
                    active.Sort((a, b) => a.At(mid).CompareTo(b.At(mid)));
                    int winding = 0;
                    Edge left = default;
                    foreach (var right in active)
                    {
                        if (winding == 0) left = right;
                        winding += right.Winding;
                        if (winding != 0) continue;
                        double l0 = left.At(top), l1 = left.At(bottom);
                        double r0 = right.At(top), r1 = right.At(bottom);
                        int first = Math.Max(0, (int)Math.Floor(Math.Min(l0, l1)));
                        int last = Math.Min(width, (int)Math.Ceiling(Math.Max(r0, r1)));
                        for (int x = first; x < last; x++)
                            area[x] += (bottom - top) * (MeanCoverage(r0 - x, r1 - x) - MeanCoverage(l0 - x, l1 - x));
                    }
                }
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = (byte)Math.Round(Math.Clamp(area[x], 0, 1) * 255);
            }
        }

        // Integral of clamp(x, 0, 1) along a straight edge over a unit-height strip.
        private static double MeanCoverage(double a, double b)
        {
            if (a > b) (a, b) = (b, a);
            if (a >= 1) return 1;
            if (b <= 0) return 0;
            if (a >= 0 && b <= 1) return (a + b) / 2;
            double lo = Math.Max(0, a), hi = Math.Min(1, b);
            return ((hi - lo) * (hi + lo) / 2 + Math.Max(0, b - 1)) / (b - a);
        }
    }
}
