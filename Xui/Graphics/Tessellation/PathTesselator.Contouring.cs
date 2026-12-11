using System.Collections.Generic;
using Xui.Core.Math2D;
using Xui.Core.Curves2D;
using Xui.Core.Canvas;

namespace Xui.Runtime.Software.Tessellate;

public partial class PathTesselator
{
    public class Contouring : IPathBuilder
    {
        private readonly List<ClosedContour> _contours = new();
        private readonly List<Point> _current = new();
        private readonly System.Action<List<Point>, bool>? _emitSubpath;
        private readonly System.Action<int, Polygon>? _emitQuadratic;
        private Point _start;
        private Point _currentPos;
        private bool _open;
        private readonly nfloat _precision;

        public IReadOnlyList<ClosedContour> Contours => _contours;

        public Contouring()
        {
            _precision = (nfloat).25f;
        }

        public Contouring(nfloat precision)
        {
            if (!nfloat.IsFinite(precision) || precision <= 0)
                throw new System.ArgumentOutOfRangeException(nameof(precision));
            _precision = precision;
        }

        internal Contouring(nfloat precision, System.Action<List<Point>, bool> emitSubpath,
            System.Action<int, Polygon>? emitQuadratic = null) : this(precision)
        {
            _emitSubpath = emitSubpath;
            _emitQuadratic = emitQuadratic;
        }

        public List<ClosedContour> Result => _contours;

        public static IReadOnlyList<ClosedContour> ContourPath(Path2D path, nfloat precision)
        {
            var contouring = new Contouring(precision);
            path.Visit(contouring);
            contouring.FlushIfOpen();
            return contouring.Contours;
        }

        public void BeginPath()
        {
            _current.Clear();
            _open = false;
        }

        public void MoveTo(Point to)
        {
            FlushIfOpen();
            _start = _currentPos = to;
            _current.Add(to);
            _open = true;
        }

        public void LineTo(Point to)
        {
            EnsureOpen();
            _current.Add(to);
            _currentPos = to;
        }

        public void CurveTo(Point cp1, Point cp2, Point to)
        {
            EnsureOpen();
            AppendFlattened(new CubicBezier(_currentPos, cp1, cp2, to));
            _currentPos = to;
        }

        public void CurveTo(Point control, Point to)
        {
            EnsureOpen();
            if (_emitQuadratic is null)
                AppendFlattened(new QuadraticBezier(_currentPos, control, to));
            else
            {
                _emitQuadratic(_current.Count - 1, new Polygon(_currentPos, control, to));
                _current.Add(to);
            }
            _currentPos = to;
        }

        public void Arc(Point center, nfloat radius, nfloat startAngle, nfloat endAngle, Winding winding = Winding.ClockWise)
        {
            Ellipse(center, radius, radius, 0, startAngle, endAngle, winding);
        }

        public void Ellipse(Point center, nfloat rx, nfloat ry, nfloat rotation, nfloat startAngle, nfloat endAngle, Winding winding = Winding.ClockWise)
        {
            var arc = new Arc(center, rx, ry, rotation, startAngle, endAngle, winding);
            if (!_open) MoveTo(arc[0]);
            else if (_currentPos != arc[0]) LineTo(arc[0]);
            AppendFlattened(arc);
            _currentPos = arc[1];
        }

        public void ArcTo(Point cp1, Point cp2, nfloat radius)
        {
            EnsureOpen();

            var p0 = _currentPos;
            var p1 = cp1;
            var p2 = cp2;

            if (radius <= 0 || p0 == p1 || p1 == p2)
            {
                LineTo(p1);
                return;
            }

            var v1 = (p0 - p1).Normalized;
            var v2 = (p2 - p1).Normalized;

            var angle = nfloat.Abs(Vector.Angle(v1, v2));

            if (angle < 1e-5 || angle >= nfloat.Pi - 1e-5)
            {
                LineTo(p1);
                return;
            }

            var halfAngle = angle / 2;
            var tangentDistance = radius / nfloat.Tan(halfAngle);
            var center = p1 + (v1 + v2).Normalized * (radius / nfloat.Sin(halfAngle));
            var start = p1 + v1 * tangentDistance;
            var end = p1 + v2 * tangentDistance;
            var winding = Vector.Cross(v1, v2) < 0 ? Winding.ClockWise : Winding.CounterClockWise;

            LineTo(start);
            AppendFlattened(new Arc(
                center,
                radius,
                radius,
                0,
                (start - center).ArcAngle,
                (end - center).ArcAngle,
                winding
            ));
            _currentPos = end;
        }

        public void Rect(Rect rect)
        {
            MoveTo(new Point(rect.X, rect.Y));
            LineTo(new Point(rect.X + rect.Width, rect.Y));
            LineTo(new Point(rect.X + rect.Width, rect.Y + rect.Height));
            LineTo(new Point(rect.X, rect.Y + rect.Height));
            ClosePath();
        }

        public void RoundRect(Rect rect, nfloat radius)
        {
            RoundRect(rect, new CornerRadius(radius));
        }

        public void RoundRect(Rect rect, CornerRadius radius)
        {
            EnsureOpen();

            var l = rect.X;
            var t = rect.Y;
            var r = rect.X + rect.Width;
            var b = rect.Y + rect.Height;

            var limit = nfloat.Max(0, nfloat.Min(rect.Width, rect.Height) / 2);
            radius = new CornerRadius(
                nfloat.Clamp(radius.TopLeft, 0, limit),
                nfloat.Clamp(radius.TopRight, 0, limit),
                nfloat.Clamp(radius.BottomRight, 0, limit),
                nfloat.Clamp(radius.BottomLeft, 0, limit));

            MoveTo(new Point(l + radius.TopLeft, t));

            // Top edge to top-right corner
            LineTo(new Point(r - radius.TopRight, t));
            AppendFlattened(new Arc(
                center: new Point(r - radius.TopRight, t + radius.TopRight),
                rx: radius.TopRight,
                ry: radius.TopRight,
                startAngle: -nfloat.Pi / 2,
                endAngle: 0,
                rotation: 0,
                winding: Winding.ClockWise
            ));

            // Right edge to bottom-right
            LineTo(new Point(r, b - radius.BottomRight));
            AppendFlattened(new Arc(
                center: new Point(r - radius.BottomRight, b - radius.BottomRight),
                rx: radius.BottomRight,
                ry: radius.BottomRight,
                startAngle: 0,
                endAngle: nfloat.Pi / 2,
                rotation: 0,
                winding: Winding.ClockWise
            ));

            // Bottom edge to bottom-left
            LineTo(new Point(l + radius.BottomLeft, b));
            AppendFlattened(new Arc(
                center: new Point(l + radius.BottomLeft, b - radius.BottomLeft),
                rx: radius.BottomLeft,
                ry: radius.BottomLeft,
                startAngle: nfloat.Pi / 2,
                endAngle: nfloat.Pi,
                rotation: 0,
                winding: Winding.ClockWise
            ));

            // Left edge to top-left
            LineTo(new Point(l, t + radius.TopLeft));
            AppendFlattened(new Arc(
                center: new Point(l + radius.TopLeft, t + radius.TopLeft),
                rx: radius.TopLeft,
                ry: radius.TopLeft,
                startAngle: nfloat.Pi,
                endAngle: 3 * nfloat.Pi / 2,
                rotation: 0,
                winding: Winding.ClockWise
            ));

            ClosePath();
        }

        public void ClosePath()
        {
            if (!_open) return;
            FinishSubpath(true);
            _currentPos = _start;
        }

        private void FinishSubpath(bool closed)
        {
            if (_open && _current.Count >= 2)
            {
                if (_emitSubpath is not null)
                    _emitSubpath(_current, closed);
                else
                {
                    if (_current[^1] != _start) _current.Add(_start);
                    _contours.Add(new ClosedContour(new List<Point>(_current)));
                }
            }
            _current.Clear();
            _open = false;
        }

        internal void FlushIfOpen()
        {
            if (_open) FinishSubpath(false);
        }

        private void EnsureOpen()
        {
            if (!_open)
                MoveTo(_currentPos);
        }

        private void AppendFlattened(CubicBezier curve)
        {
            FlattenCubic(curve, 0);
        }

        private void FlattenCubic(CubicBezier curve, int depth)
        {
            // Bounding the control-point deviations also catches inflections
            // whose midpoint lies exactly on the chord.
            var e1 = Point.SquaredDistance(curve.P1, Point.Lerp(curve.P0, curve.P3, (nfloat)(1.0 / 3)));
            var e2 = Point.SquaredDistance(curve.P2, Point.Lerp(curve.P0, curve.P3, (nfloat)(2.0 / 3)));
            if (depth >= 20 || nfloat.Max(e1, e2) <= _precision * _precision)
            {
                _current.Add(curve.P3);
                return;
            }

            var (left, right) = curve.Subdivide((nfloat)0.5);
            FlattenCubic(left, depth + 1);
            FlattenCubic(right, depth + 1);
        }

        private void AppendFlattened(QuadraticBezier curve)
        {
            AppendFlattenedRecursive(curve, 0, 1);
        }

        private void AppendFlattenedRecursive(QuadraticBezier curve, nfloat t0, nfloat t1)
        {
            var p0 = curve[t0];
            var p1 = curve[t1];
            var mid = curve[(t0 + t1) * 0.5f];
            var linearMid = Point.Lerp(p0, p1, 0.5f);
            var error = Point.SquaredDistance(mid, linearMid);

            if (error <= _precision * _precision)
            {
                _current.Add(p1);
                return;
            }

            var tm = (t0 + t1) * 0.5f;
            AppendFlattenedRecursive(curve, t0, tm);
            AppendFlattenedRecursive(curve, tm, t1);
        }

        private void AppendFlattened(Arc arc)
        {
            AppendFlattenedRecursive(arc, 0, 1);
        }

        private void AppendFlattenedRecursive(Arc arc, nfloat t0, nfloat t1)
        {
            var p0 = arc[t0];
            var p1 = arc[t1];
            var mid = arc[(t0 + t1) * 0.5f];
            var linearMid = Point.Lerp(p0, p1, 0.5f);
            var error = Point.SquaredDistance(mid, linearMid);

            if (error <= _precision * _precision)
            {
                _current.Add(p1);
                return;
            }

            var tm = (t0 + t1) * 0.5f;
            AppendFlattenedRecursive(arc, t0, tm);
            AppendFlattenedRecursive(arc, tm, t1);
        }
    }
}
