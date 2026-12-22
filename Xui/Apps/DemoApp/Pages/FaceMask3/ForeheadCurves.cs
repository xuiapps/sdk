using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceMask3.MaskTrim;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Free curves across the six-sided forehead opening, in head space (mm).</summary>
internal sealed class ForeheadCurves
{
    internal readonly record struct Pair(Cubic First, Cubic Second);

    internal Vector3 Pole { get; }
    internal Vector3[] Corners { get; }
    internal Vector3?[][] Boundaries { get; }
    internal Pair[] Axes { get; }
    internal Pair[] Across { get; }
    internal Pair[] Turns { get; }

    internal ForeheadCurves(MaskContours plan, MaskTrim trim)
    {
        Vector3 Inner(int i) => plan.Inner.Marks[i]!.Value;
        Vector3 Outer(int i) => plan.Outer.Marks[i]!.Value;
        Vector3?[] Return(int side, int anchor)
        {
            var loop = trim.Eyes[Array.FindIndex(plan.Eyes, e => e.Side == side)];
            return loop[Array.IndexOf(loop, Inner(anchor))..];
        }

        var right = Return(-1, 4);
        var left = Return(1, 3);
        var top = trim.Outer[Array.IndexOf(trim.Outer, Outer(3))..(Array.IndexOf(trim.Outer, Outer(4)) + 1)];
        Array.Reverse(top);
        Boundaries = [top, right, left];
        var rj = right[^1]!.Value;
        var lj = left[^1]!.Value;
        Corners = [Outer(4), Outer(3), Inner(4), Inner(3), rj, lj];

        // Two fifths of each temple cap turn into the nose. The other
        // three fifths cross the forehead. Split the lower cap equally.
        var r = Vector3.Lerp(Inner(4), Outer(4), .4f);
        var l = Vector3.Lerp(Inner(3), Outer(3), .4f);
        var foot = (rj + lj) / 2;
        var crown = At(top, .5f);
        var brow = At(plan.Inner.Curve[plan.Inner.Crossings[1]], .5f);
        var pole = Pole = Vector3.Lerp(brow, crown, .22f);
        var x = Vector3.Normalize(l - r);
        var up = Vector3.Normalize(crown - brow - Vector3.Dot(crown - brow, x) * x);

        // Six spokes form three through-curves. Opposite spokes share
        // one derivative at the pole, including its length. The two
        // diagonal spokes end on the selected eyebrow returns.
        static Pair Through(Vector3 a, Vector3 start, Vector3 mid, Vector3 direction, Vector3 d, Vector3 finish)
        {
            float before = Vector3.Distance(a, mid), after = Vector3.Distance(mid, d);
            var handle = Vector3.Normalize(direction) * (Math.Min(before, after) / 3);
            return new(new(a, a + Vector3.Normalize(start) * (before / 3), mid - handle, mid),
                new(mid, mid + handle, d - Vector3.Normalize(finish) * (after / 3), d));
        }

        var rightIn = Vector3.Normalize(Vector3.Lerp(Tangent(right, 0), Tangent(top, 0), .4f));
        var leftIn = Vector3.Normalize(Vector3.Lerp(Tangent(left, 0), -Tangent(top, 1), .4f));
        var down = Vector3.Normalize(Vector3.Lerp(Tangent(right, 1), Tangent(left, 1), .5f));
        Vector3 CrossEye(Vector3?[] edge, float sign)
        {
            var tangent = Tangent(edge, .45f);
            return Vector3.Normalize(Vector3.Cross(Vector3.Cross(x, up), tangent) * sign);
        }
        var vertical = Through(crown, -up, pole, -up, foot, down);
        var fromRight = Through(r, rightIn, pole, x - .58f * up, At(left, .45f), CrossEye(left, 1));
        var fromLeft = Through(l, leftIn, pole, -x - .58f * up, At(right, .45f), CrossEye(right, -1));
        Axes = [vertical, fromRight, fromLeft];

        // Sample a rail between two end caps. Hermite interpolation
        // uses the cap tangents and one shared transverse derivative at
        // the spoke, so both Bézier halves meet without a corner.
        Pair Rail(Vector3 a, Vector3 start, Cubic spoke, float t, Vector3 hint, Vector3 d, Vector3 finish)
        {
            var (first, last) = spoke.Split(t);
            var mid = first.D;
            var axis = Vector3.Normalize(last.B - first.C);
            return Through(a, start, mid, hint - Vector3.Dot(hint, axis) * axis, d, finish);
        }

        Pair Horizontal(float t) => Rail(Vector3.Lerp(Outer(4), r, t),
            Vector3.Lerp(Tangent(top, 0), rightIn, t), vertical.First, t, x,
            Vector3.Lerp(Outer(3), l, t), Vector3.Lerp(Tangent(top, 1), -leftIn, t));
        Across = [Horizontal(1f / 3), Horizontal(2f / 3)];

        Pair Turn(Vector3?[] edge, Vector3 cap, Cubic spoke, Vector3 inward) =>
            Rail((edge[0]!.Value + cap) / 2, Tangent(edge, 0) + inward,
                spoke, .5f, Tangent(edge, .45f), (edge[^1]!.Value + foot) / 2, Tangent(edge, 1) + down);
        Turns = [Turn(right, r, fromLeft.Second, rightIn),
                 Turn(left, l, fromRight.Second, leftIn)];
    }

    // Work in arc length so subdivision of the red trim does not
    // change the location of the return's transverse section.
    private static Vector3 At(Vector3?[] path, float t)
    {
        float total = 0;
        for (int i = 1; i < path.Length; i++)
            total += Vector3.Distance(path[i - 1]!.Value, path[i]!.Value);
        float remaining = t * total;
        for (int i = 1; i < path.Length; i++)
        {
            var a = path[i - 1]!.Value;
            var b = path[i]!.Value;
            float distance = Vector3.Distance(a, b);
            if (distance > 0 && remaining <= distance) return Vector3.Lerp(a, b, remaining / distance);
            remaining -= distance;
        }
        return path[^1]!.Value;
    }

    private static Vector3 Tangent(Vector3?[] path, float t) =>
        Vector3.Normalize(At(path, Math.Min(1, t + .01f)) - At(path, Math.Max(0, t - .01f)));
}
