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
    private static Vector2 OuterBrowTangent(int side) => new(side, BrowSlope);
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

    private readonly record struct HandlePair(Vector2 Inward, Vector2 Outward,
        Vector3? InnerControl = null, Vector3? OuterControl = null);

    private Vector3 HorizontalTangent(Vector3 anchor, bool brow)
    {
        // Intersect the horizontal plane with the smooth tangent plane at
        // the brow. Orient the line toward +X before choosing the side.
        if (brow && profile.Over(anchor.X, anchor.Y) is { } hit)
        {
            var (a, b, c) = hit.Face;
            var w = hit.Barycentric;
            var normal = w.X * mesh.Nodes[a].Normal + w.Y * mesh.Nodes[b].Normal + w.Z * mesh.Nodes[c].Normal;
            var tangent = Vector3.Cross(Vector3.UnitY, normal);
            if (Math.Abs(tangent.X) > 1e-5f)
                return Vector3.Normalize(tangent.X < 0 ? -tangent : tangent);
        }

        // Retain the section fit for cheeks and degenerate brow normals.
        float xz = 0, xx = 0;
        for (int dx = -4; dx <= 4; dx++)
        {
            if (dx == 0 || profile.Over(anchor.X + dx, anchor.Y) is not { } sample) continue;
            xz += dx * (sample.Point.Z - anchor.Z);
            xx += dx * dx;
        }
        return Vector3.Normalize(new Vector3(1, 0, xx > 0 ? xz / xx : 0));
    }

    private HandlePair HorizontalHandles(int side, Vector3? point, Vector3? inner, Vector3? temple, bool brow)
    {
        if (point is not { } anchor) return default;
        var axis = side * HorizontalTangent(anchor, brow);
        var direction = Unwrap(anchor + axis * .5f) - Unwrap(anchor - axis * .5f);
        float HorizontalDistance(Vector3 target) =>
            new Vector2(target.X - anchor.X, target.Z - anchor.Z).Length();
        float inward = inner is { } n ? HorizontalDistance(n) / (brow ? 4 : 3) : 0;
        // Brow handles use length along the tangent. Cheeks retain their X displacement.
        float outward = temple is not { } t ? 0 : brow
            ? HorizontalDistance(t) / 3
            : (t.X - anchor.X) * (2f / 3) / axis.X;
        return new(-direction * inward, direction * outward, anchor - axis * inward, anchor + axis * outward);
    }

    internal MaskContours.Rim Trace(Vector3?[] marks, bool outer)
    {
        HandlePair Brow(int side, Vector3? anchor, Vector3? opposite, Vector3? temple)
        {
            if (!outer) return HorizontalHandles(side, anchor, opposite, temple, brow: true);
            float width = temple is { } t ? Math.Abs(Unwrap(t).X) - mesh.EyeHalfSpan : 0;
            var tangent = OuterBrowTangent(side);
            return new(-20 * tangent, tangent * (width * .53f));
        }

        var leftBrow = Brow(1, marks[3], marks[4], marks[2]);
        var rightBrow = Brow(-1, marks[4], marks[3], marks[5]);
        var forehead = Bezier(marks[3], leftBrow.Inward, rightBrow.Inward, marks[4],
            leftBrow.InnerControl, rightBrow.InnerControl);
        Vector3?[] HalfRim(int sign, Vector3? cheek, Vector3? temple, Vector3? brow, HandlePair topHandles)
        {
            var nose = marks[0];
            float LengthTo(Vector3? target) => target is { } v && temple is { } c ? (v.Y - c.Y) * (2f / 3) : 0;
            float down = LengthTo(cheek), up = LengthTo(brow);

            var bottomHandles = HorizontalHandles(sign, cheek, nose, temple, brow: false);
            var bottom = Bezier(cheek, bottomHandles.Outward, new(0, down), temple,
                bottomHandles.OuterControl, temple + Vector3.UnitY * down);
            var top = Bezier(temple, new(0, up), topHandles.Outward, brow,
                temple + Vector3.UnitY * up, topHandles.OuterControl);
            var lateral = new Vector2(sign * (outer ? 12 : .15f * (2 * mesh.EyeHalfSpan)), 0);
            var lower = Bezier(nose, lateral, bottomHandles.Inward, cheek,
                nose + new Vector3(lateral, 0), bottomHandles.InnerControl);
            return [.. lower, .. bottom.Skip(1), .. top.Skip(1)];
        }
        var left = HalfRim(1, marks[1], marks[2], marks[3], leftBrow);
        var right = HalfRim(-1, marks[6], marks[5], marks[4], rightBrow);
        return new(marks, [.. left, .. forehead.Skip(1), .. right.Reverse().Skip(1)]);
    }
}
