using System;
using System.Collections.Generic;
using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Runtime.Software.Tessellate;

/// <summary>A quadratic A-B-C carries shader coordinates (0,0), (1/2,0), (1,1).
/// Keep v >= u*u on the chord side, or v &lt; u*u on the control-point side.</summary>
public readonly record struct QuadraticPatch(Polygon Triangle, bool ChordSide);

/// <summary>Interior triangles and disjoint analytic boundary patches in path coordinates.</summary>
public sealed record QuadraticFillMesh(IReadOnlyList<Polygon> Interior, IReadOnlyList<QuadraticPatch> Patches);

public partial class PathTesselator
{
    public static QuadraticFillMesh FillWithPatches(Path2D path, FillRule rule = FillRule.NonZero) =>
        FillWithPatches(path, rule, (nfloat)0.25);

    /// <summary>Retains isolated quadratic boundaries. For intersecting control hulls or an
    /// edge crossing a hull, tessellates the path with the supplied flattening tolerance.</summary>
    public static QuadraticFillMesh FillWithPatches(Path2D path, FillRule rule, nfloat flatness)
    {
        var contours = new List<ClosedContour>();
        var candidates = new List<(int Contour, int Edge, Polygon Hull)>();
        var visitor = new Contouring(flatness,
            (points, _) => contours.Add(new ClosedContour(points.ToArray())),
            (edge, hull) =>
            {
                if (Side(hull.A, hull.B, hull.C) != 0)
                    candidates.Add((contours.Count, edge, hull));
            });
        path.Visit(visitor);
        visitor.FlushIfOpen();
        var patches = new List<QuadraticPatch>();
        var insertions = new Dictionary<(int, int), Point>();
        foreach (var (contour, edge, hull) in candidates)
        {
            // The chord mesh has constant winding inside an isolated open hull.
            // Replacing AC with the curve changes only the chord-side region by +/-1.
            var probe = new Point((hull.A.X + hull.B.X + hull.C.X) / 3,
                (hull.A.Y + hull.B.Y + hull.C.Y) / 3);
            int winding = 0;
            foreach (var loop in contours)
            for (int i = 0; i < loop.Count; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Count];
                if (CrossesHull(hull, a, b)) return Flattened();
                var side = Side(a, b, probe);
                if (a.Y <= probe.Y && b.Y > probe.Y && side > 0) winding++;
                if (b.Y <= probe.Y && a.Y > probe.Y && side < 0) winding--;
            }
            foreach (var other in candidates)
            {
                if (other.Contour == contour && other.Edge == edge) continue;
                var t = other.Hull;
                if (CrossesHull(hull, t.A, t.B) || CrossesHull(hull, t.B, t.C) ||
                    StrictlyInside(t, probe)) return Flattened();
            }
            bool baseFilled = Filled(winding);
            bool chordFilled = Filled(winding + nfloat.Sign(Side(hull.A, hull.B, hull.C)));
            if (baseFilled == chordFilled) continue;
            patches.Add(new(hull, chordFilled));
            if (baseFilled) insertions.Add((contour, edge), hull.B);
        }
        if (insertions.Count > 0)
        {
            for (int c = 0; c < contours.Count; c++)
            {
                var points = new List<Point>();
                for (int i = 0; i < contours[c].Count; i++)
                {
                    points.Add(contours[c][i]);
                    if (insertions.TryGetValue((c, i), out var control)) points.Add(control);
                }
                contours[c] = new ClosedContour(points);
            }
        }
        return new(ScanlineSweep.Fill(contours, rule), patches);

        bool Filled(int winding) => rule == FillRule.NonZero ? winding != 0 : (winding & 1) != 0;
        QuadraticFillMesh Flattened() => new(Fill(path, rule, flatness).Polygons, Array.Empty<QuadraticPatch>());
    }

    private static nfloat Side(Point a, Point b, Point p) => Vector.Cross(b - a, p - a);

    private static bool StrictlyInside(Polygon t, Point p) => CrossesHull(t, p, p);

    // Clip a segment to the three open half-planes. Shared vertices and edges are allowed.
    private static bool CrossesHull(Polygon t, Point a, Point b)
    {
        int sign = nfloat.Sign(Side(t.A, t.B, t.C));
        nfloat lo = 0, hi = 1;
        return Clip(t.A, t.B) && Clip(t.B, t.C) && Clip(t.C, t.A);

        bool Clip(Point p, Point q)
        {
            var start = sign * Side(p, q, a);
            var end = sign * Side(p, q, b);
            if (start <= 0 && end <= 0) return false;
            if (start <= 0) lo = nfloat.Max(lo, start / (start - end));
            if (end <= 0) hi = nfloat.Min(hi, start / (start - end));
            return lo < hi;
        }
    }
}
