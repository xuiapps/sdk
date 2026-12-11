using System;
using System.Collections.Generic;
using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Runtime.Software.Tessellate;

public partial class PathTesselator
{
    public static PathTesselator Stroke(Path2D path, nfloat width, LineCap cap = LineCap.Butt,
        LineJoin join = LineJoin.Miter) => Stroke(path, width, cap, join, 10, (nfloat)0.25);

    /// <summary>Expands a solid stroke in path coordinates and tessellates its nonzero union.</summary>
    public static PathTesselator Stroke(Path2D path, nfloat width, LineCap cap, LineJoin join,
        nfloat miterLimit, nfloat flatness) => Stroke(path, width, cap, join, miterLimit, flatness, [], 0);

    public static PathTesselator Stroke(Path2D path, nfloat width, LineCap cap, LineJoin join,
        nfloat miterLimit, nfloat flatness, nfloat[] dashes, nfloat offset)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!nfloat.IsFinite(width) || width < 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (!nfloat.IsFinite(miterLimit) || miterLimit <= 0) throw new ArgumentOutOfRangeException(nameof(miterLimit));
        var stroke = new StrokeBuilder(width / 2, cap, join, miterLimit, flatness);
        nfloat period = 0;
        foreach (var dash in dashes)
        {
            if (!nfloat.IsFinite(dash) || dash < 0) throw new ArgumentOutOfRangeException(nameof(dashes));
            period += dash;
        }
        var visitor = new Contouring(flatness, period == 0 ? stroke.AddSubpath : AddDashed);
        void AddDashed(List<Point> points, bool closed)
        {
            int steps = dashes.Length % 2 == 0 ? dashes.Length : dashes.Length * 2;
            var cycle = steps == dashes.Length ? period : 2 * period;
            var phase = (offset % cycle + cycle) % cycle;
            int index = 0;
            while (phase >= dashes[index % dashes.Length]) phase -= dashes[index++ % dashes.Length];
            var remaining = dashes[index % dashes.Length] - phase;
            var runs = new List<List<Point>>();
            var run = new List<Point>();
            for (int i = 1; i < points.Count + (closed ? 1 : 0); i++)
            {
                var a = points[i - 1];
                var b = points[i % points.Count];
                var length = (b - a).Length;
                nfloat distance = 0;
                while (distance < length)
                {
                    var next = nfloat.Min(length - distance, remaining);
                    if (index % 2 == 0 && next > 0)
                    {
                        if (run.Count == 0) run.Add(Point.Lerp(a, b, distance / length));
                        run.Add(Point.Lerp(a, b, (distance + next) / length));
                    }
                    distance += next;
                    remaining -= next;
                    if (remaining == 0)
                    {
                        if (run.Count > 0) { runs.Add(run); run = new(); }
                        index = (index + 1) % steps;
                        remaining = dashes[index % dashes.Length];
                    }
                }
            }
            if (run.Count > 0) runs.Add(run);
            if (closed && runs.Count > 1 && runs[0][0] == runs[^1][^1])
            {
                runs[^1].AddRange(runs[0].GetRange(1, runs[0].Count - 1));
                runs.RemoveAt(0);
            }
            foreach (var piece in runs) stroke.AddSubpath(piece, closed && piece[0] == piece[^1]);
        }
        if (width > 0) path.Visit(visitor);
        visitor.FlushIfOpen();
        return new(stroke.Pieces, ScanlineSweep.Fill(stroke.Pieces, FillRule.NonZero));
    }

    private sealed class StrokeBuilder(nfloat radius, LineCap cap, LineJoin join, nfloat limit, nfloat flatness)
    {
        internal readonly List<ClosedContour> Pieces = new();

        internal void AddSubpath(List<Point> source, bool closed)
        {
            var points = new List<Point>(source.Count);
            foreach (var point in source)
                if (points.Count == 0 || points[^1] != point) points.Add(point);
            if (closed && points.Count > 1 && points[^1] == points[0]) points.RemoveAt(points.Count - 1);
            if (points.Count == 1)
            {
                if (!closed && cap == LineCap.Round) Disk(points[0]);
                else if (!closed && cap == LineCap.Square)
                {
                    var p = points[0];
                    Piece(p + new Vector(-radius, -radius), p + new Vector(radius, -radius),
                        p + new Vector(radius, radius), p + new Vector(-radius, radius));
                }
                return;
            }

            int segments = closed ? points.Count : points.Count - 1;
            var directions = new Vector[segments];
            for (int i = 0; i < segments; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                var direction = directions[i] = (b - a).Normalized;
                var normal = direction.PerpendicularCCW * radius;
                if (!closed && cap == LineCap.Square)
                {
                    if (i == 0) a -= direction * radius;
                    if (i == segments - 1) b += direction * radius;
                }
                Piece(a - normal, b - normal, b + normal, a + normal);
            }

            for (int i = closed ? 0 : 1; i < segments; i++)
                AddJoin(points[i], directions[(i + segments - 1) % segments], directions[i]);
            if (!closed && cap == LineCap.Round)
            {
                Disk(points[0]);
                Disk(points[^1]);
            }
        }

        private void AddJoin(Point p, Vector incoming, Vector outgoing)
        {
            nfloat turn = Vector.Cross(incoming, outgoing);
            nfloat dot = Vector.Dot(incoming, outgoing);
            if (turn == 0 && dot >= 0) return;
            if (join == LineJoin.Round) { Disk(p); return; }
            if (turn == 0) return;

            var outer = turn > 0 ? incoming.PerpendicularCW : incoming.PerpendicularCCW;
            var next = turn > 0 ? outgoing.PerpendicularCW : outgoing.PerpendicularCCW;
            var a = p + outer * radius;
            var b = p + next * radius;
            // Distance along the outer bisector in units of half the stroke width.
            var bisector = (outer + next).Normalized;
            nfloat cosine = Vector.Dot(outer, bisector);
            if (join == LineJoin.Miter && cosine > 0 && 1 / cosine <= limit)
                Piece(p, a, p + bisector * (radius / cosine), b);
            else
                Piece(p, a, b);
        }

        private void Disk(Point center)
        {
            // Chord sagitta <= flatness. Multiples of four preserve the axis extrema.
            double quarterStep = Math.Asin(Math.Sqrt(Math.Min(1, (double)(flatness / radius) / 2)));
            int quarters = Math.Max(1, checked((int)Math.Ceiling(Math.PI / (8 * quarterStep))));
            var vertices = new Point[checked(4 * quarters)];
            for (int i = 0; i < vertices.Length; i++)
            {
                var (sin, cos) = nfloat.SinCos(2 * nfloat.Pi * i / vertices.Length);
                vertices[i] = center + new Vector(cos, sin) * radius;
            }
            Piece(vertices);
        }

        private void Piece(params Point[] vertices)
        {
            // All pieces wind alike so overlapping caps, joins, and crossings fill once.
            if (Vector.Cross(vertices[1] - vertices[0], vertices[^1] - vertices[0]) < 0)
                Array.Reverse(vertices);
            Pieces.Add(new ClosedContour(vertices));
        }
    }
}
