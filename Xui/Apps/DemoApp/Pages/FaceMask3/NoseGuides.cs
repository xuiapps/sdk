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
        pads.Add(new(side, junction, exit, lower.Point, lower.Direction, path, toCheek));
    }

    private record Pad(int Side, Vector3 Start, Vector3 Exit, Vector3 End, Vector3 Direction,
        Vector3?[] Path, Vector3?[] Cheek)
    {
        // Compare apparent widths in the front view at the actual pad height.
        internal float Width(Vector3 point)
        {
            for (int i = 1; i < Cheek.Length; i++)
            {
                var a = Cheek[i - 1]!.Value;
                var b = Cheek[i]!.Value;
                if (a.Y >= point.Y && b.Y < point.Y)
                    return Side * (point.X - float.Lerp(a.X, b.X, (point.Y - a.Y) / (b.Y - a.Y)));
            }
            return Side * (point.X - Start.X);
        }
    }

    private readonly List<Pad> pads = [];

    internal void BalancePads()
    {
        // Sample both admissible intervals. A displaced nose can make the
        // width nonmonotone, so compare pairs rather than assuming a slope.
        var candidates = pads.Select(p =>
        {
            var samples = new List<(Vector3 Point, float Width, int Offset)>();
            float length = Length(p.Path);
            for (int i = -40; i <= 40; i++)
            {
                if (Along(p.Path, length * (.5f + i / 240f)) is not { } middle ||
                    profile.Over(middle.Point.X, middle.Point.Y - 5) is not { } hit) continue;
                samples.Add((hit.Point, p.Width(hit.Point), i));
            }
            return samples;
        }).ToArray();
        if (pads.Count == 2 && candidates.All(c => c.Count > 0))
        {
            // Prefer the two midpoints once the mismatch is below 0.05 mm.
            var pair = (from a in candidates[0] from b in candidates[1]
                        select (a, b)).MinBy(v => (Math.Max(0, Math.Abs(v.a.Width - v.b.Width) - .05f),
                            v.a.Offset * v.a.Offset + v.b.Offset * v.b.Offset));
            AddPad(pads[0], pair.a.Point);
            AddPad(pads[1], pair.b.Point);
        }
        else
            for (int i = 0; i < pads.Count; i++)
                if (candidates[i].Count > 0)
                    AddPad(pads[i], candidates[i].MinBy(c => Math.Abs(c.Offset)).Point);
    }

    private void AddPad(Pad p, Vector3 center)
    {
        float a = Vector3.Distance(p.Start, center), b = Vector3.Distance(center, p.End);
        if (Math.Min(a, b) < 1 || Vector3.DistanceSquared(p.Start, p.End) < 1 ||
            Vector3.DistanceSquared(p.Start, p.Exit) < 1e-6f) return;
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
