using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed partial class SkinCurves
{
    internal List<MaskContours.NoseGuide> NoseGuides { get; } = [];

    private void Guide(int side, bool pad, Vector3 start, Vector3 first, Vector3 middle, Vector3 incoming,
        Vector3 outgoing, Vector3 last, Vector3 end)
    {
        var upper = SampleCubic(start, first, incoming, middle);
        var lower = SampleCubic(middle, outgoing, last, end);
        Vector3?[] curve = [.. upper, .. lower.Skip(1)];
        NoseGuides.Add(new(side, pad, curve, Snap(curve), upper.Length - 1, incoming, outgoing, first, last));
    }

    private void AddNoseGuides(int side, Vector3 bridge, Vector3 junction, Vector3 exit,
        Vector3 brow, Vector3 browHandle, Vector3?[] toCheek)
    {
        // The brow span is level and the measured ridge follows X = 0 here.
        // The centerline reference is only a construction point.
        if (profile.Over(0, brow.Y) is { } top && top.Point.Y > bridge.Y)
        {
            var cut = Vector3.Lerp(bridge, top.Point, 1f / 3) + side * 3 * Vector3.UnitX;
            var up = Vector3.Normalize(top.Point - bridge);
            Guide(side, false, brow, browHandle, cut, cut + 6 * up, cut - 3 * up, exit, junction);
        }

        if (Along(toCheek, Length(toCheek) * (2f / 3)) is not { } lower ||
            EyePath(side, junction) is not { } path) return;
        pads.Add(new(side, junction, exit, lower.Point, lower.Direction, path, Eyes.Single(e => e.Side == side).Loop));
    }

    private record Pad(int Side, Vector3 Start, Vector3 Exit, Vector3 End, Vector3 Direction,
        Vector3?[] Path, Vector3?[] Purple);

    private readonly List<Pad> pads = [];

    // Use the finite 3D segments actually drawn, including depth, rather
    // than comparing horizontal displacements in the front view.
    internal static Vector3 Closest(Vector3 point, Vector3?[] path)
    {
        float best = float.PositiveInfinity;
        Vector3 foot = default;
        for (int i = 1; i < path.Length; i++)
        {
            if (path[i - 1] is not { } a || path[i] is not { } b) continue;
            var d = b - a;
            float t = Math.Clamp(Vector3.Dot(point - a, d) / Math.Max(d.LengthSquared(), 1e-12f), 0, 1);
            var q = a + d * t;
            float distance = Vector3.DistanceSquared(point, q);
            if (distance < best) (best, foot) = (distance, q);
        }
        return foot;
    }

    private readonly record struct Candidate(float Fraction, Vector3 Center, Vector3 Foot)
    {
        internal float Distance => Vector3.Distance(Center, Foot);
    }

    internal void BalancePads()
    {
        if (pads.Count != 2) return;
        Candidate? Sample(Pad p, float fraction)
        {
            if (Along(p.Path, Length(p.Path) * fraction) is not { } middle ||
                profile.Over(middle.Point.X, middle.Point.Y - 5) is not { } hit) return null;
            return new(fraction, hit.Point, Closest(hit.Point, p.Purple));
        }

        // Find the overlap of attainable lengths without assuming the
        // distance grows monotonically across an asymmetric nose.
        var samples = pads.Select(p => Enumerable.Range(-40, 81)
            .Select(i => Sample(p, .5f + i / 240f)).OfType<Candidate>().ToArray()).ToArray();
        if (samples.Any(s => s.Length == 0)) return;
        float min = samples.Max(s => s.Min(c => c.Distance));
        float max = samples.Min(s => s.Max(c => c.Distance));
        float preferred = samples.Average(s => s.MinBy(c => Math.Abs(c.Fraction - .5f)).Distance);
        float target = Math.Min(max, Math.Max(min, preferred));
        if (target < 1e-4f) return;

        Vector3 Fit(Pad p, Candidate[] choices)
        {
            var upper = choices.Where(c => c.Distance >= target).MinBy(c => c.Distance);
            for (int i = 1; i < choices.Length; i++)
            {
                var a = choices[i - 1];
                var b = choices[i];
                if (b.Fraction - a.Fraction > .005f) continue;
                if (a.Distance > b.Distance) (a, b) = (b, a);
                if (a.Distance > target || b.Distance < target) continue;
                for (int j = 0; j < 20; j++)
                {
                    if (Sample(p, (a.Fraction + b.Fraction) / 2) is not { } mid) break;
                    if (mid.Distance < target) a = mid;
                    else b = mid;
                }
                if (b.Distance < upper.Distance) upper = b;
            }
            // With disjoint ranges, shorten the longer offset along the
            // segment to its closest point. That point stays closest along
            // the entire segment. The final mesh is projected onto the scan.
            return upper.Foot + (upper.Center - upper.Foot) * (target / upper.Distance);
        }

        var left = Fit(pads[0], samples[0]);
        var right = Fit(pads[1], samples[1]);
        if (!Valid(pads[0], left) || !Valid(pads[1], right)) return;
        AddPad(pads[0], left);
        AddPad(pads[1], right);
    }

    private static bool Valid(Pad p, Vector3 center) =>
        Vector3.DistanceSquared(p.Start, center) >= 1 && Vector3.DistanceSquared(center, p.End) >= 1 &&
        Vector3.DistanceSquared(p.Start, p.End) >= 1 && Vector3.DistanceSquared(p.Start, p.Exit) >= 1e-6f;

    private void AddPad(Pad p, Vector3 center)
    {
        float a = Vector3.Distance(p.Start, center), b = Vector3.Distance(center, p.End);
        var tangent = Vector3.Normalize(p.End - p.Start) * (Math.Min(a, b) / 2);
        var first = p.Start + Vector3.Normalize(p.Start - p.Exit) * (a / 3);
        Guide(p.Side, true, p.Start, first, center, center - tangent, center + tangent,
            p.End - p.Direction * (b / 3), p.End);
    }

    private Vector3?[]? EyePath(int side, Vector3 junction)
    {
        var from = new Vector2(junction.X, junction.Y);
        var eye = new Vector2(side * mesh.EyeHalfSpan, 0);
        float distance = Vector2.Distance(from, eye);
        if (distance <= MaskContours.EyeRadius) return null;
        var edge = Vector2.Lerp(from, eye, 1 - MaskContours.EyeRadius / distance);
        int steps = (int)MathF.Ceiling((distance - MaskContours.EyeRadius) * 4);
        var path = new Vector3?[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            var p = Vector2.Lerp(from, edge, (float)i / steps);
            if (profile.Over(p.X, p.Y) is not { } hit) return null;
            path[i] = hit.Point;
        }
        return path;
    }

    private static float Length(Vector3?[] path)
    {
        float length = 0;
        for (int i = 1; i < path.Length; i++)
        {
            if (path[i - 1] is not { } a || path[i] is not { } b) return float.NaN;
            length += Vector3.Distance(a, b);
        }
        return length;
    }

    private static (Vector3 Point, Vector3 Direction)? Along(Vector3?[] path, float distance)
    {
        for (int i = 1; i < path.Length; i++)
        {
            if (path[i - 1] is not { } a || path[i] is not { } b) return null;
            float length = Vector3.Distance(a, b);
            if (length > 0 && distance <= length)
                return (Vector3.Lerp(a, b, distance / length), (b - a) / length);
            distance -= length;
        }
        return null;
    }
}
