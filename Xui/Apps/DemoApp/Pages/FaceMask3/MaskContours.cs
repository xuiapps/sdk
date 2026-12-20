using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed class MaskContours
{
    internal record Rim(Vector3?[] Marks, Vector3?[] Curve, Vector3?[] Forehead,
        Vector3? LeftCorner, Vector3? RightCorner, Vector3?[] Pad);
    internal readonly record struct Handle(Vector3 Anchor, Vector3 Control);
    internal Handle[] Handles { get; }
    internal record BridgePatch(Vector3?[] Left, Vector3?[] Right, bool[] Vertices);
    internal BridgePatch Bridge { get; }
    internal HeadSurface Surface { get; }
    internal Rim Inner { get; }
    internal Rim Outer { get; }
    internal Vector3?[] Ridge { get; }
    internal readonly record struct Segment(Vector3 A, Vector3 B);
    internal Segment[] EyeLevel { get; }
    internal Segment[] LeftEye { get; }
    internal Segment[] RightEye { get; }
    internal bool Complete => Inner.Marks.All(p => p.HasValue) && Outer.Marks.All(p => p.HasValue)
        && Bridge.Vertices.Contains(true);

    internal static MaskContours Build(FaceModel model, CancellationToken token = default) =>
        new(RegisteredFrame.FuseBursts(model, token));

    internal MaskContours(HeadSurface mesh)
    {
        Surface = mesh;
        var profile = new SurfaceProfile(mesh);
        Ridge = profile.Paths.FirstOrDefault(g => g.Name == "Ridge")?.Samples.Select(h => h?.Point).ToArray() ?? [];
        var (bridge, lower) = Nose(profile);
        var left = Temple(-1);
        var right = Temple(1);
        var half = mesh.EyeHalfSpan;
        // Registration places the eye midpoint at zero, with +X toward the
        // wearer's left eye. Slice the whole sheet, including the temples.
        EyeLevel = Section(Vector3.UnitY, 0);
        LeftEye = Section(Vector3.UnitX, half);
        RightEye = Section(Vector3.UnitX, -half);
        Vector3? At(float x, float y)
        {
            for (int d = 0; d <= 3; d++)
            foreach (int sign in new[] { -1, 1 })
                if (profile.Over(x, y + sign * d) is { } hit) return hit.Point;
            return null;
        }
        var curves = new SkinCurves(mesh, profile);
        // Each rim has seven stations. The forehead is one uninterrupted
        // span between the brows, with no midline control or crease.
        Vector3?[] Marks(Vector3? nose, float cheek, float brow, Vector3? a, Vector3? b) =>
            [nose, At(half, cheek), b, At(half, brow), At(-half, brow), a, At(-half, cheek)];

        Outer = curves.Trace(Marks(lower, -40, 60, left.Outer, right.Outer), true);
        Inner = curves.Trace(Marks(bridge, -20, 25, left.Inner, right.Inner), false);
        Bridge = curves.Bridge(Inner);
        Handles = curves.Handles.Distinct().ToArray();
    }

    // Keep individual triangle cuts so a missing face leaves a visible gap.
    private Segment[] Section(Vector3 normal, float offset)
    {
        var cuts = new List<Segment>();
        var edges = new HashSet<(int, int)>();
        foreach (var (i, j, k) in Surface.Faces)
        {
            var a = Surface.Nodes[i].Point;
            var b = Surface.Nodes[j].Point;
            var c = Surface.Nodes[k].Point;
            float da = Vector3.Dot(a, normal) - offset;
            float db = Vector3.Dot(b, normal) - offset;
            float dc = Vector3.Dot(c, normal) - offset;
            if (da == 0 && db == 0) Edge(i, j, a, b);
            else if (db == 0 && dc == 0) Edge(j, k, b, c);
            else if (dc == 0 && da == 0) Edge(k, i, c, a);
            else if ((da < 0) != (db < 0)) Cut(a, b, c, da, db, dc);
            else if ((db < 0) != (dc < 0)) Cut(b, c, a, db, dc, da);
        }
        return cuts.ToArray();

        void Edge(int i, int j, Vector3 a, Vector3 b)
        {
            if (edges.Add(i < j ? (i, j) : (j, i))) cuts.Add(new(a, b));
        }
        void Cut(Vector3 a, Vector3 b, Vector3 c, float da, float db, float dc)
        {
            var p = Vector3.Lerp(a, b, da / (da - db));
            var q = (da < 0) != (dc < 0) ? Vector3.Lerp(a, c, da / (da - dc))
                : Vector3.Lerp(b, c, db / (db - dc));
            if (Vector3.DistanceSquared(p, q) > 1e-10f) cuts.Add(new(p, q));
        }
    }

    private (Vector3?, Vector3?) Nose(SurfaceProfile profile)
    {
        if (!profile.Marks.TryGetValue("NoseTip", out var tip)) return default;
        // A shallow bridge may have no strict local minimum in forward depth.
        // On that shape use the observed ridge nearest the eye midpoint.
        Vector3? root = profile.Marks.GetValueOrDefault("NoseRoot")?.Point ??
            Ridge.Where(p => p is { Y: >= -6 and <= 14 }).MinBy(p => p!.Value.LengthSquared());
        if (root is not { } start || start.Y - tip.Point.Y < 10) return default;
        var path = new List<Vector3> { start };
        foreach (var sample in Ridge.Reverse())
            if (sample is { } p && p.Y < start.Y && p.Y > tip.Point.Y) path.Add(p);
        path.Add(tip.Point);
        var length = new float[path.Count];
        for (int i = 1; i < path.Count; i++)
            length[i] = length[i - 1] + Vector3.Distance(path[i - 1], path[i]);

        // Use the chord through a break only for estimating arc length.
        // Each anchor needs its own measured support. Never fill the hole.
        Vector3? Along(float fraction)
        {
            float d = fraction * length[^1];
            int i = Array.FindIndex(length, s => s >= d);
            var point = Vector3.Lerp(path[i - 1], path[i], (d - length[i - 1]) / (length[i] - length[i - 1]));
            if (profile.Over(point.X, point.Y) is { } hit && Vector3.DistanceSquared(hit.Point, point) <= 9)
                return hit.Point;
            if (d - length[i - 1] <= 2 && d - length[i - 1] < length[i] - d) return path[i - 1];
            return length[i] - d <= 2 ? path[i] : null;
        }
        return (Along(.10f), Along(.60f));
    }

    // Follow the measured eye-height row around the head, even where an
    // almost vertical temple would collapse in a front projection.
    private (Vector3? Inner, Vector3? Outer) Temple(int sign)
    {
        var eye = new Vector3(sign * Surface.EyeHalfSpan, 0, 0);
        Vector3? first = null, second = null, inner = null, last = null;
        for (int i = (int)Math.Abs(Chart(eye).U); i < HeadSurface.Half; i++)
        {
            var v = Surface.Nodes[Id(i * sign, 0)];
            if (v.Frames == 0) continue;
            var p = v.Point;
            if (first is null && Vector3.Distance(p, eye) >= 25) first = p;
            if (first is not { } a) continue;
            if (p.Z <= a.Z - 10) inner ??= p;
            if (Vector3.Distance(p, a) >= 30) second ??= p;
            if (second is { } b && p.Z <= b.Z - 5) return (inner, p);
            last = p;
        }
        // A shorter observed temple can still provide two distinct anchors.
        return (inner, inner is { } start && last is { } end && start.Z - end.Z >= 8 ? end : null);
    }
}
