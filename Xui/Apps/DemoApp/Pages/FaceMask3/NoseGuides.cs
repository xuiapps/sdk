using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed partial class SkinCurves
{
    internal List<MaskContours.NoseGuide> NoseGuides { get; } = [];

    private void AddNoseGuides(int side, Vector3 bridge, Vector3 junction, Vector3 exit,
        Vector3 brow, Vector3 browHandle, Vector3?[] toBrow, Vector3?[] toCheek)
    {
        void Guide(bool pad, Vector3 start, Vector3 first, Vector3 middle, Vector3 tangent,
            Vector3 last, Vector3 end)
        {
            var upper = SampleCubic(start, first, middle - tangent, middle);
            var lower = SampleCubic(middle, middle + tangent, last, end);
            Vector3?[] curve = [.. upper, .. lower.Skip(1)];
            NoseGuides.Add(new(side, pad, curve, Snap(curve), upper.Length - 1, middle - tangent, middle + tangent));
        }

        // The brow span is level and the measured ridge follows X = 0 here.
        // The midpoint is only a construction point, never a new ridge anchor.
        if (profile.Over(0, brow.Y) is { } top && top.Point.Y > bridge.Y)
        {
            var cut = (bridge + top.Point) / 2 + side * 3 * Vector3.UnitX;
            var down = Vector3.Normalize(bridge - top.Point);
            Guide(false, brow, browHandle, cut, 3 * down, exit, junction);
        }

        // Both sampled arcs start at the junction. Reverse the first tangent
        // to travel down from the brow and continue toward the cheek.
        if (Along(toBrow, 5) is not { } upper || Along(toCheek, Length(toCheek) / 2) is not { } lower ||
            PadCenter(side, junction) is not { } pad) return;
        float a = Vector3.Distance(upper.Point, pad), b = Vector3.Distance(pad, lower.Point);
        if (Math.Min(a, b) < 1 || Vector3.DistanceSquared(upper.Point, lower.Point) < 1) return;
        var tangent = Vector3.Normalize(lower.Point - upper.Point) * (Math.Min(a, b) / 2);
        Guide(true, upper.Point, upper.Point - upper.Direction * (a / 3), pad, tangent,
            lower.Point - lower.Direction * (b / 3), lower.Point);
    }

    private Vector3? PadCenter(int side, Vector3 junction)
    {
        // Project the 24 mm eye circle into the front view. Walk the skin
        // from the junction's footprint to the near edge of that circle.
        const float eyeRadius = 12;
        var from = new Vector2(junction.X, junction.Y);
        var eye = new Vector2(side * mesh.EyeHalfSpan, 0);
        float distance = Vector2.Distance(from, eye);
        if (distance <= eyeRadius) return null;
        var edge = Vector2.Lerp(from, eye, 1 - eyeRadius / distance);
        int steps = (int)MathF.Ceiling((distance - eyeRadius) * 4);
        var path = new Vector3?[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            var p = Vector2.Lerp(from, edge, (float)i / steps);
            if (profile.Over(p.X, p.Y) is not { } hit) return null;
            path[i] = hit.Point;
        }
        return Along(path, Length(path) / 2)?.Point;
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
