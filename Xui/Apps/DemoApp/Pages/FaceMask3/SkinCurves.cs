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
    private Vector3?[] Bezier(Vector3? start, Vector2 from, Vector2 to, Vector3? end,
        Vector3? startHandle = null, Vector3? endHandle = null)
    {
        if (start is not { } a || end is not { } b) return [start, null, end];
        var p = Unwrap(a);
        var q = Unwrap(b);
        if (startHandle is { } h1) Handles.Add(new(a, h1)); else AddHandle(a, p + from);
        if (endHandle is { } h2) Handles.Add(new(b, h2)); else AddHandle(b, q + to);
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
        // Ease the projected surface back in after leaving a shared tangent.
        // At the ridge, keep lateral travel independent of the depth slope.
        void MatchTangent(int index, int direction, Vector3 anchor, Vector3 control)
        {
            var tangent = Vector3.Normalize(control - anchor);
            float reach = Math.Clamp(Vector3.Distance(anchor, control) / 3, 2, 4);
            for (int j = index + direction; j > 0 && j < n && smooth[j] is { } point; j += direction)
            {
                float distance = Vector3.Distance(point, anchor);
                if (distance >= reach) break;
                float u = distance / reach;
                var onTangent = anchor + tangent * Vector3.Dot(point - anchor, tangent);
                smooth[j] = Vector3.Lerp(onTangent, point, u * u * (3 - 2 * u));
            }
        }
        if (startHandle is { } first) MatchTangent(0, 1, a, first);
        if (endHandle is { } last) MatchTangent(n, -1, b, last);
        return smooth;
    }

    // Intersect the constant-Z plane through the temple with the side mesh.
    // Fit X against Y through the anchor over a small neighborhood so a
    // single noisy triangle cannot swing both handles.
    private Vector3 TempleTangent(Vector3 anchor, int side)
    {
        float xy = 0, yy = 0;
        for (int dy = -4; dy <= 4; dy++)
        {
            if (dy == 0 || profile.Over(anchor.Z, anchor.Y + dy, side) is not { } hit) continue;
            xy += dy * (hit.Point.X - anchor.X);
            yy += dy * dy;
        }
        return yy > 0 ? Vector3.Normalize(new(xy / yy, 1, 0)) : Vector3.UnitY;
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
            var axis = temple is { } center ? TempleTangent(center, sign) : Vector3.UnitY;
            // Map the same 3D tangent into the unwrapped chart for both spans.
            var direction = temple is { } p ? Unwrap(p + axis * .5f) - Unwrap(p - axis * .5f) : Vector2.UnitY;
            float LengthTo(Vector3? target) => target is { } v && temple is { } c ? (v.Y - c.Y) * (2f / 3) : 0;
            float down = LengthTo(cheek), up = LengthTo(brow);
            var bottom = Bezier(cheek, Out(width * .64f), direction * down, temple, endHandle: temple + axis * down);
            var top = Bezier(temple, direction * up, towardBrow * (width * .53f), brow, startHandle: temple + axis * up);
            var rim = bottom.Concat(top.Skip(1)).ToArray();
            // Both sides share the ridge height and depth, even on an asymmetric nose.
            var lateral = Out(outer ? 12 : 3.8f);
            var noseHandle = nose + new Vector3(lateral, 0);
            if (outer)
            {
                // One uninterrupted span from the lower ridge to the cheek.
                return new(Bezier(nose, lateral, Out(-12), cheek, startHandle: noseHandle), rim, []);
            }

            // One cubic crosses the bridge to the pad turn. The green rail
            // attaches to an existing sample, without subdividing the cubic.
            var corner = nose is { } upper ? SurfaceAt(Unwrap(upper) + Out(11, -7)) : null;
            Vector3? tangent = null;
            if (corner is { } c)
            {
                var uv = Unwrap(c);
                var above = SurfaceAt(uv + Vector2.UnitY);
                var below = SurfaceAt(uv - Vector2.UnitY);
                float slope = above is { } hi && below is { } lo ? (hi.Z - lo.Z) / 2 : 0;
                tangent = new Vector3(0, 5, 5 * slope);
            }
            var cap = Bezier(nose, lateral, new(0, 5), corner, startHandle: noseHandle, endHandle: corner + tangent);
            var edge = Bezier(corner, new(0, -5), Out(-15), cheek, startHandle: corner - tangent);
            int join = nose is { } root
                ? Array.FindIndex(cap, v => v is { } sample && sign * (sample.X - root.X) >= 6.5f) : -1;
            return new(cap, [.. edge, .. rim.Skip(1)], join > 0 ? cap[..(join + 1)] : [nose, null]);
        }
        var right = HalfRim(1, marks[1], marks[2], marks[3]);
        var left = HalfRim(-1, marks[6], marks[5], marks[4]);
        Vector3?[] loop = [.. right.Nose, .. right.Rim.Skip(1), .. forehead.Skip(1),
            .. left.Rim.Reverse().Skip(1), .. left.Nose.Reverse().Skip(1)];
        Vector3?[] pad = [.. left.Pad.Reverse(), .. right.Pad.Skip(1)];
        return new(marks, loop, forehead, outer ? null : left.Nose[^1], outer ? null : right.Nose[^1], pad);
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
