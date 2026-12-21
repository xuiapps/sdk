using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Free cubic rims in head-local millimeters, plus a separate
/// surface projection of each sample for comparison.</summary>
internal sealed class SkinCurves(HeadSurface mesh, SurfaceProfile profile)
{
    internal List<MaskContours.Handle> Handles { get; } = [];

    private Vector3?[] Bezier(Vector3? start, Vector3? first, Vector3? last, Vector3? end)
    {
        if (start is not { } a || first is not { } b || last is not { } c || end is not { } d)
            return [start, null, end];
        Handles.Add(new(a, b));
        Handles.Add(new(d, c));
        float length = Vector3.Distance(a, b) + Vector3.Distance(b, c) + Vector3.Distance(c, d);
        int n = Math.Max(12, (int)MathF.Ceiling(3 * length));
        var samples = new Vector3?[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = (float)i / n, r = 1 - t;
            samples[i] = r * r * r * a + 3 * r * r * t * b + 3 * r * t * t * c + t * t * t * d;
        }
        return samples;
    }

    private readonly record struct HandlePair(Vector3? Inward, Vector3? Outward);

    private Vector3 BrowTangent(Vector3 anchor, Vector3 planeNormal)
    {
        // The intersection of the brow plane and the skin tangent plane is
        // perpendicular to both normals. Orient the result toward +X.
        if (profile.Over(anchor.X, anchor.Y) is { } hit)
        {
            var (a, b, c) = hit.Face;
            var w = hit.Barycentric;
            var normal = w.X * mesh.Nodes[a].Normal + w.Y * mesh.Nodes[b].Normal + w.Z * mesh.Nodes[c].Normal;
            var tangent = Vector3.Cross(planeNormal, normal);
            if (Math.Abs(tangent.X) > 1e-5f)
                return Vector3.Normalize(tangent.X < 0 ? -tangent : tangent);
        }
        var fallback = CheekTangent(anchor);
        return Vector3.Normalize(fallback - planeNormal * Vector3.Dot(fallback, planeNormal));
    }

    private Vector3 CheekTangent(Vector3 anchor)
    {
        float xz = 0, xx = 0;
        for (int dx = -4; dx <= 4; dx++)
        {
            if (dx == 0 || profile.Over(anchor.X + dx, anchor.Y) is not { } sample) continue;
            xz += dx * (sample.Point.Z - anchor.Z);
            xx += dx * dx;
        }
        return Vector3.Normalize(new Vector3(1, 0, xx > 0 ? xz / xx : 0));
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b) =>
        new Vector2(a.X - b.X, a.Z - b.Z).Length();

    internal MaskContours.Rim Trace(Vector3?[] marks, MaskContours.Rim? inner)
    {
        bool outer = inner is not null;
        HandlePair Brow(int side, int index, int opposite, int temple)
        {
            if (marks[index] is not { } anchor) return default;
            var planeNormal = inner?.Marks[index] is { } below
                ? Vector3.Normalize(anchor - below) : Vector3.UnitY;
            var axis = side * BrowTangent(anchor, planeNormal);
            float inward = marks[opposite] is { } other ? Vector3.Distance(anchor, other) / 4 : 0;
            float outward = marks[temple] is { } t ? HorizontalDistance(anchor, t) / (outer ? 2 : 3) : 0;
            return new(anchor - axis * inward, anchor + axis * outward);
        }

        var leftBrow = Brow(1, 3, 4, 2);
        var rightBrow = Brow(-1, 4, 3, 5);
        var forehead = Bezier(marks[3], leftBrow.Inward, rightBrow.Inward, marks[4]);
        // A missing cheek still leaves the horizontal span between eye columns known.
        float cheekSpan = marks[1] is { } leftCheek && marks[6] is { } rightCheek
            ? Vector3.Distance(leftCheek, rightCheek) : 2 * mesh.EyeHalfSpan;
        var noseHandle = Vector3.UnitX * (cheekSpan / 3);
        Vector3?[] HalfRim(int sign, Vector3? cheek, Vector3? temple, Vector3? brow, HandlePair topHandles)
        {
            var nose = marks[0];
            float LengthTo(Vector3? target) => target is { } v && temple is { } c ? (v.Y - c.Y) * (2f / 3) : 0;
            float down = LengthTo(cheek), up = LengthTo(brow);
            var axis = cheek is { } p ? sign * CheekTangent(p) : sign * Vector3.UnitX;
            float inward = cheek is { } a && nose is { } n ? HorizontalDistance(a, n) / 2 : 0;
            float outward = cheek is { } b && temple is { } t ? (t.X - b.X) * (2f / 3) / axis.X : 0;
            var bottom = Bezier(cheek, cheek + axis * outward, temple + Vector3.UnitY * down, temple);
            var top = Bezier(temple, temple + Vector3.UnitY * up, topHandles.Outward, brow);
            var lower = Bezier(nose, nose + sign * noseHandle, cheek - axis * inward, cheek);
            return [.. lower, .. bottom.Skip(1), .. top.Skip(1)];
        }
        var left = HalfRim(1, marks[1], marks[2], marks[3], leftBrow);
        var right = HalfRim(-1, marks[6], marks[5], marks[4], rightBrow);
        Vector3?[] curve = [.. left, .. forehead.Skip(1), .. right.Reverse().Skip(1)];
        return new(marks, curve, curve.Select(p => p is { } v ? profile.Snap(v) : null).ToArray());
    }
}
