using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed partial class SkinCurves
{
    internal List<MaskContours.NoseGuide> NoseGuides { get; } = [];

    private void Guide(int side, bool pad, Vector3 start, Vector3 first, Vector3 middle, Vector3 incoming,
        Vector3 outgoing, Vector3 last, Vector3 end, Vector3? origin = null, Vector3? tangent = null)
    {
        var upper = SampleCubic(start, first, incoming, middle);
        var lower = SampleCubic(middle, outgoing, last, end);
        Vector3?[] curve = [.. upper, .. lower.Skip(1)];
        NoseGuides.Add(new(side, pad, curve, Snap(curve), upper.Length - 1, incoming, outgoing, first, last, origin, tangent));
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

        if (toCheek[^1] is not { } cheek) return;

        // Reserve the first third for the S into the pad. The longer
        // return runs uninterrupted to the under-eye anchor.
        var cubic = MaskTrim.Lower(Handles, junction, cheek, side);
        var first = cubic.Split(PadSplit).Left;
        var origin = first.D;
        var tangent = Vector3.Normalize(origin - first.C);
        if (PadTarget(side, origin, tangent) is not { } center) return;

        float a = Vector3.Distance(junction, center), b = Vector3.Distance(center, cheek);
        // Give the junction more leverage than the crest. Opposed crest
        // handles share a tangent, with separate lengths for each span.
        var start = junction + Vector3.Normalize(junction - exit) * (.46f * a);
        var end = cheek + Vector3.Normalize(cubic.C - cheek) * (.46f * b);
        Guide(side, true, junction, start, center, center - tangent * (.38f * a),
            center + tangent * (.32f * b), end, cheek, origin, tangent);
    }

    internal const float PadSplit = 1f / 3;
    internal const float PadLength = 10;

    private Vector3? PadTarget(int side, Vector3 origin, Vector3 tangent)
    {
        // Intersect the normal plane's 10 mm circle with the measured
        // sheet. Choose the root on the eye side, never across the bridge.
        var eye = new Vector3(side * mesh.EyeHalfSpan, 0, 0);
        var toward = eye - origin;
        var axis = Vector3.Normalize(toward - tangent * Vector3.Dot(toward, tangent));
        var across = Vector3.Normalize(Vector3.Cross(tangent, axis));
        Vector3 Point(float angle) => origin + PadLength * (MathF.Cos(angle) * axis + MathF.Sin(angle) * across);
        float Gap(float angle)
        {
            var p = Point(angle);
            return profile.Over(p.X, p.Y) is { } hit ? p.Z - hit.Point.Z : float.NaN;
        }

        Vector3? best = null;
        float score = 0;
        float previous = float.NaN;
        const float step = MathF.PI / 90;
        for (int i = -45; i <= 45; i++)
        {
            float angle = i * step;
            float gap = Gap(angle);
            if (previous * gap <= 0)
            {
                float lo = angle - step, hi = angle;
                for (int j = 0; j < 16; j++)
                {
                    float mid = (lo + hi) / 2;
                    float g = Gap(mid);
                    if (!float.IsFinite(g)) break;
                    if (previous * g <= 0) hi = mid;
                    else lo = mid;
                }
                float root = (lo + hi) / 2;
                var point = Point(root);
                var delta = point - origin;
                float alignment = Vector3.Dot(delta, toward);
                if (alignment > score && side * delta.X > 0 &&
                    delta.X * toward.X + delta.Y * toward.Y > 0 && Math.Abs(Gap(root)) < .01f)
                    (best, score) = (point, alignment);
            }
            previous = gap;
        }
        return best;
    }
}
