using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Bézier handles in a continuous strip across the face. Use physical
/// X over the nose and unwrap around the temples beyond the front chart.</summary>
internal sealed class SkinCurves(HeadSurface mesh, SurfaceProfile profile)
{
    internal List<MaskContours.Handle> Handles { get; } = [];
    private const float TempleScale = 1.25f, BrowSlope = -.14f;
    private static Vector2 BrowTangent(int side) => new(side, BrowSlope);
    private static Vector2 Unwrap(Vector3 p) => new(Math.Abs(p.X) <= Flat ? p.X :
        MathF.CopySign(Flat + (Math.Abs(Chart(p).U) - Join) * TempleScale, p.X), p.Y);

    private static float Column(float x) =>
        MathF.CopySign(Join + (Math.Abs(x) - Flat) / TempleScale, x);

    private Vector3? SurfaceAt(Vector2 p)
    {
        if (Math.Abs(p.X) <= Flat) return profile.Over(p.X, p.Y)?.Point;
        float column = Column(p.X);
        int u = (int)MathF.Floor(column), y = (int)MathF.Floor(p.Y);
        if (u < -HeadSurface.Half || u >= HeadSurface.Half || y < Bottom || y >= Top) return null;
        int k = Id(u, y);
        var a = mesh.Nodes[k];
        var b = mesh.Nodes[k + 1];
        var c = mesh.Nodes[k + Width];
        var d = mesh.Nodes[k + Width + 1];
        if (a.Frames * b.Frames * c.Frames * d.Frames == 0) return null;
        float t = column - u;
        return Vector3.Lerp(Vector3.Lerp(a.Point, b.Point, t), Vector3.Lerp(c.Point, d.Point, t), p.Y - y);
    }

    // Display the actual chart handles on the skin. A handle can extend
    // beyond coverage. Only its guide uses the anchor depth in that case.
    private void AddHandle(Vector3 anchor, Vector2 control)
    {
        var point = SurfaceAt(control) ?? (Math.Abs(control.X) <= Flat
            ? new Vector3(control, anchor.Z)
            : Position(Column(control.X), control.Y, Chart(anchor).Radius));
        Handles.Add(new(anchor, point));
    }

    // Handles are offsets from the two endpoints. Suppress small depth
    // ripples on the path only. Keep both anchors exact and stop at holes.
    private Vector3?[] Bezier(Vector3? start, Vector2 from, Vector2 to, Vector3? end)
    {
        if (start is not { } a || end is not { } b) return [start, null, end];
        var p = Unwrap(a);
        var q = Unwrap(b);
        AddHandle(a, p + from);
        AddHandle(b, q + to);
        int n = Math.Max(12, (int)MathF.Ceiling(2 * (from.Length() + to.Length() + Vector2.Distance(p + from, q + to))));
        var raw = new Vector3?[n + 1];
        raw[0] = a;
        raw[n] = b;
        for (int i = 1; i < n; i++)
        {
            float t = (float)i / n, r = 1 - t;
            raw[i] = SurfaceAt(r * r * r * p + 3 * r * r * t * (p + from)
                + 3 * r * t * t * (q + to) + t * t * t * q);
        }
        var smooth = (Vector3?[])raw.Clone();
        for (int i = 1; i < n; i++)
        {
            if (raw[i] is not { } v) continue;
            Vector3 sum = default;
            float weight = 1;
            for (int j = 1; j <= 18 && i >= j && i + j <= n; j++)
            {
                if (raw[i - j] is not { } l || raw[i + j] is not { } h) break;
                float d2 = Math.Max(Vector3.DistanceSquared(l, v), Vector3.DistanceSquared(h, v));
                if (d2 > 49) break;
                float w = MathF.Exp(-d2 / 14);
                sum += (l + h - 2 * v) * w;
                weight += 2 * w;
            }
            var delta = sum / weight;
            smooth[i] = v + delta / Math.Max(1, delta.Length() / .8f);
        }
        return smooth;
    }

    private record Side(Vector3?[] Nose, Vector3?[] Rim, Vector3?[] Pad);

    internal MaskContours.Rim Trace(Vector3?[] marks, bool outer)
    {
        // The same brow tangent serves the temple, forehead and bridge spans.
        var forehead = Bezier(marks[3], -20 * BrowTangent(1), -20 * BrowTangent(-1), marks[4]);
        Side HalfRim(int sign, Vector3? cheek, Vector3? temple, Vector3? brow)
        {
            var nose = marks[0];
            float width = temple is { } t ? Math.Abs(Unwrap(t).X) - mesh.EyeHalfSpan : 0;
            Vector2 Out(float x, float y = 0) => new(sign * x, y);
            var towardBrow = BrowTangent(sign);
            // Long horizontal handles keep the underside level. Vertical
            // temple handles carry both arcs farther back before turning.
            var bottom = Bezier(cheek, Out(width * .64f), new(0, outer ? -27 : -15), temple);
            var top = Bezier(temple, new(0, outer ? 39 : 17), towardBrow * (width * .53f), brow);
            var rim = bottom.Concat(top.Skip(1)).ToArray();
            Vector3? corner = null;
            if (nose is { } root)
            {
                // Relieve the lower edge beside the ridge before dropping
                // to the cheek. The upper edge turns onto a short upright pad.
                var offset = outer ? Out(7, 2.5f) : Out(11, -7);
                corner = SurfaceAt(Unwrap(root) + offset);
            }
            if (outer)
            {
                var lift = Bezier(nose, Out(3), Out(-3), corner);
                var fall = Bezier(corner, Out(9), Out(-12), cheek);
                return new(lift, [.. fall, .. rim.Skip(1)], []);
            }

            // The short bridge joins the top of the purple pad, before
            // it turns down the nasal wall and rounds out onto the cheek.
            var join = nose is { } upper ? SurfaceAt(Unwrap(upper) + Out(6, -1.5f)) : null;
            var tangent = Out(2.5f, -1.5f);
            var cap = Bezier(nose, Out(3), -tangent, join);
            var turn = Bezier(join, tangent, new(0, 3.5f), corner);
            float drop = corner is { } c && cheek is { } e ? Math.Clamp(c.Y - e.Y, 0, 16) : 0;
            var edge = Bezier(corner, new(0, -.92f * drop), Out(-15), cheek);
            return new([.. cap, .. turn.Skip(1)], [.. edge, .. rim.Skip(1)], cap);
        }
        var right = HalfRim(1, marks[1], marks[2], marks[3]);
        var left = HalfRim(-1, marks[6], marks[5], marks[4]);
        Vector3?[] loop = [.. right.Nose, .. right.Rim.Skip(1), .. forehead.Skip(1),
            .. left.Rim.Reverse().Skip(1), .. left.Nose.Reverse().Skip(1)];
        Vector3?[] pad = [.. left.Pad.Reverse(), .. right.Pad.Skip(1)];
        return new(marks, loop, forehead, left.Nose[^1], right.Nose[^1], pad);
    }

    internal MaskContours.BridgePatch Bridge(MaskContours.Rim inner)
    {
        // The patch shares its top and bottom boundaries with the inner rim.
        // Its sides finish on the pad and never reference the outer nose point.
        Vector3?[] Rail(int sign, Vector3? brow, Vector3? join) =>
            Bezier(brow, -22 * BrowTangent(sign), new(-3 * sign, 10), join);
        var left = Rail(-1, inner.Marks[4], inner.Pad[0]);
        var right = Rail(1, inner.Marks[3], inner.Pad[^1]);
        Vector3?[] boundary = [.. inner.Forehead, .. left, .. inner.Pad, .. right.Reverse()];
        return new(left, right, Interior(boundary));
    }

    private bool[] Interior(Vector3?[] boundary)
    {
        var inside = new bool[Count];
        var loop = boundary.OfType<Vector3>().ToArray();
        if (loop.Length < 3 || loop.Length != boundary.Length) return inside;
        for (int row = Bottom; row < Top; row++)
        {
            var crossings = new List<float>();
            for (int j = 1; j < loop.Length; j++)
            {
                var a = loop[j - 1];
                var b = loop[j];
                if ((a.Y > row) == (b.Y > row)) continue;
                crossings.Add(float.Lerp(a.X, b.X, (row - a.Y) / (b.Y - a.Y)));
            }
            crossings.Sort();
            for (int j = 1; j < crossings.Count; j += 2)
            for (int u = -HeadSurface.Half; u <= HeadSurface.Half; u++)
            {
                int k = Id(u, row);
                var v = mesh.Nodes[k];
                if (v.Frames > 0 && v.Point.X >= crossings[j - 1] && v.Point.X <= crossings[j])
                    inside[k] = true;
            }
        }
        return inside;
    }
}
