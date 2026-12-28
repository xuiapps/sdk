using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed class MaskContours
{
    internal record Rim(Vector3?[] Marks, Vector3?[] Curve, Vector3?[] Snapped, Range[] Crossings);
    internal record EyeOpening(int Side, Vector3? Junction, Vector3?[] Loop, Vector3?[] Snapped);
    internal const float EyeRadius = 12;
    internal Vector3?[][] EyeCircles { get; }
    internal EyeOpening[] Eyes { get; }
    internal record NoseGuide(int Side, bool IsPad, Vector3?[] Curve, Vector3?[] Snapped,
        int CenterIndex, Vector3 FirstHandle, Vector3 SecondHandle, Vector3 StartHandle, Vector3 EndHandle,
        Vector3? Origin = null, Vector3? Tangent = null)
    {
        internal Vector3 Center => Curve[CenterIndex]!.Value;
    }
    internal NoseGuide[] NoseGuides { get; }
    internal readonly record struct Handle(Vector3 Anchor, Vector3 Control);
    internal Handle[] Handles { get; }
    internal SurfaceProfile Profile { get; }
    internal HeadSurface Surface { get; }
    internal Rim Inner { get; }
    internal Rim Outer { get; }
    internal Vector3?[] Ridge { get; }
    internal Vector3? NoseDip { get; }
    internal MaskSpine? Spine { get; }
    internal readonly record struct Segment(Vector3 A, Vector3 B);
    internal Segment[] EyeLevel { get; }
    internal Segment[] LeftEye { get; }
    internal Segment[] RightEye { get; }
    internal bool Complete => Inner.Marks.All(p => p.HasValue) && Outer.Marks.All(p => p.HasValue);

    internal static MaskContours Build(FaceModel model, CancellationToken token = default) =>
        new(RegisteredFrame.FuseBursts(model, token));

    internal MaskContours(HeadSurface mesh)
    {
        Surface = mesh;
        var profile = Profile = new SurfaceProfile(mesh);
        Ridge = profile.Paths.FirstOrDefault(g => g.Name == "Ridge")?.Samples.Select(h => h?.Point).ToArray() ?? [];
        // A shallow bridge may have no strict local minimum in forward depth.
        // On that shape use the observed ridge nearest the eye midpoint.
        NoseDip = profile.Marks.GetValueOrDefault("NoseRoot")?.Point ??
            Ridge.Where(p => p is { Y: >= -6 and <= 14 }).MinBy(p => Vector3.DistanceSquared(p!.Value, mesh.EyeMidDepth * Vector3.UnitZ));
        var half = mesh.EyeHalfSpan;
        EyeCircles = new[] { -half, half }.Select(x => Enumerable.Range(0, 129).Select(i =>
        {
            float angle = MathF.Tau * (i % 128) / 128;
            return profile.Over(x + EyeRadius * MathF.Cos(angle), EyeRadius * MathF.Sin(angle))?.Point;
        }).ToArray()).ToArray();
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
        // Move paired anchors together if a hole interrupts either eye column.
        (Vector3? Left, Vector3? Right) HorizontalPair(float y)
        {
            (Vector3? Left, Vector3? Right) partial = default;
            ReadOnlySpan<int> offsets = [0, -1, 1, -2, 2, -3, 3];
            foreach (int d in offsets)
            {
                float row = y + d;
                Vector3? Hit(float x) => profile.Over(x, row) is { } hit ? new Vector3(x, row, hit.Point.Z) : null;
                var left = Hit(half);
                var right = Hit(-half);
                if (left.HasValue && right.HasValue) return (left, right);
                if (partial == default) partial = (left, right);
            }
            return partial;
        }
        var curves = new SkinCurves(mesh, profile);
        // Each rim has seven stations. The forehead is one uninterrupted
        // span between the brows, with no midline control or crease.
        Rim BuildRim(Vector3? nose, (Vector3? Left, Vector3? Right) bottom, float brow, float radius, Rim? inner = null)
        {
            bool outer = inner is not null;
            var left = EyeCrossing(1, radius);
            var right = EyeCrossing(-1, radius);
            if (left is { } l && right is { } r)
            {
                // Re-intersect at the mean depth. Keep the two X coordinates
                // independent, even when the head is asymmetric.
                float z = (l.Z + r.Z) / 2;
                Vector3? AtDepth(int side) => profile.Over(z, 0, side) is { } hit
                    ? new Vector3(hit.Point.X, 0, z) : null;
                left = AtDepth(1);
                right = AtDepth(-1);
            }
            var top = outer ? (Left: At(half, brow), Right: At(-half, brow)) : HorizontalPair(brow);
            if (outer && top.Left is { } lt && top.Right is { } rt)
            {
                float y = (lt.Y + rt.Y) / 2;
                // Keep the mean height even if a small coverage gap prevents
                // resampling one side at that exact row.
                Vector3 Level(Vector3 p) => new(p.X, y, profile.Over(p.X, y)?.Point.Z ?? p.Z);
                top = (Level(lt), Level(rt));
            }
            return curves.Trace([nose, bottom.Left, left, top.Left, top.Right, right, bottom.Right], inner);
        }

        const float innerY = -25, outerY = -45;
        var innerCheeks = HorizontalPair(innerY);
        var outerCheeks = HorizontalPair(outerY);
        float innerRow = innerCheeks.Left?.Y ?? innerCheeks.Right?.Y ?? innerY;
        float outerRow = outerCheeks.Left?.Y ?? outerCheeks.Right?.Y ?? outerY;
        var (bridge, lower) = Nose(profile, innerRow - outerRow);
        Inner = BuildRim(bridge, innerCheeks, 25, 35);
        Outer = BuildRim(lower, outerCheeks, 60, 55, Inner);
        if (Complete) Spine = new(this);
        Eyes = curves.Eyes.ToArray();
        NoseGuides = curves.NoseGuides.ToArray();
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

    private (Vector3?, Vector3?) Nose(SurfaceProfile profile, float cheekSpacing)
    {
        if (!profile.Marks.TryGetValue("NoseTip", out var tip)) return default;
        if (NoseDip is not { } start || start.Y <= tip.Point.Y) return default;
        var path = new List<Vector3> { start };
        foreach (var sample in Ridge.Reverse())
            if (sample is { } p && p.Y < start.Y && p.Y > tip.Point.Y) path.Add(p);
        path.Add(tip.Point);
        var length = new float[path.Count];
        for (int i = 1; i < path.Count; i++)
            length[i] = length[i - 1] + Vector3.Distance(path[i - 1], path[i]);

        // Use the chord through a break only for estimating arc length.
        // Each anchor needs its own measured support. Never fill the hole.
        Vector3? Along(float d)
        {
            int i = Array.FindIndex(length, s => s >= d);
            if (i < 1) return null;
            var point = Vector3.Lerp(path[i - 1], path[i], (d - length[i - 1]) / (length[i] - length[i - 1]));
            if (profile.Over(point.X, point.Y) is { } hit && Vector3.DistanceSquared(hit.Point, point) <= 9)
                return hit.Point;
            if (d - length[i - 1] <= 2 && d - length[i - 1] < length[i] - d) return path[i - 1];
            return length[i] - d <= 2 ? path[i] : null;
        }
        const float innerOffset = 5;
        return (Along(innerOffset), Along(innerOffset + cheekSpacing + 5));
    }

    // First outward intersection of the measured eye-level section with
    // a sphere about the eye. Solve on each edge, never across missing data.
    internal Vector3? EyeCrossing(int side, float radius)
    {
        var eye = Surface.EyeCenter(side);
        Vector3? first = null;
        float best = float.PositiveInfinity;
        foreach (var (a, b) in EyeLevel)
        {
            if (Math.Max(side * a.X, side * b.X) <= Surface.EyeHalfSpan) continue;
            var d = b - a;
            var v = a - eye;
            float dd = d.LengthSquared(), dv = Vector3.Dot(d, v);
            float det = dv * dv - dd * (v.LengthSquared() - radius * radius);
            if (dd == 0 || det < 0) continue;
            float root = MathF.Sqrt(det);
            Check((-dv - root) / dd);
            Check((-dv + root) / dd);

            void Check(float t)
            {
                if (t < 0 || t > 1) return;
                var point = a + t * d;
                if (side * point.X <= Surface.EyeHalfSpan) return;
                float u = side * Chart(point).U;
                if (u >= best) return;
                best = u;
                first = point;
            }
        }
        return first;
    }
}
