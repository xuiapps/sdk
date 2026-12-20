using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed class MaskContours
{
    internal record Rim(Vector3?[] Marks, Vector3?[] Curve, Vector3?[] Forehead,
        Vector3? LeftCorner, Vector3? RightCorner);
    internal readonly record struct Handle(Vector3 Anchor, Vector3 Control);
    internal Handle[] Handles { get; }
    internal record BridgePatch(Vector3?[] Left, Vector3?[] Right, bool[] Vertices);
    internal BridgePatch Bridge { get; }
    internal HeadSurface Surface { get; }
    internal Rim Inner { get; }
    internal Rim Outer { get; }
    internal Vector3?[] Ridge { get; }
    internal bool Complete => Inner.Marks.All(p => p.HasValue) && Outer.Marks.All(p => p.HasValue)
        && Bridge.Vertices.Contains(true);

    internal static MaskContours Build(FaceModel model, CancellationToken token = default) =>
        new(RegisteredFrame.FuseBursts(model, token));

    private MaskContours(HeadSurface mesh)
    {
        Surface = mesh;
        var profile = new SurfaceProfile(mesh);
        Ridge = profile.Paths.FirstOrDefault(g => g.Name == "Ridge")?.Samples.Select(h => h?.Point).ToArray() ?? [];
        var (bridge, lower) = Nose(profile);
        var left = Temple(-1);
        var right = Temple(1);
        var half = mesh.EyeHalfSpan;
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
        Bridge = curves.Bridge(Inner, lower);
        Handles = curves.Handles.Distinct().ToArray();
    }

    private (Vector3?, Vector3?) Nose(SurfaceProfile profile)
    {
        if (!profile.Marks.TryGetValue("NoseRoot", out var root) ||
            !profile.Marks.TryGetValue("NoseTip", out var tip)) return default;
        var path = new List<Vector3> { root.Point };
        foreach (var sample in Ridge.Reverse())
            if (sample is { } p && p.Y < root.Point.Y && p.Y > tip.Point.Y) path.Add(p);
        path.Add(tip.Point);
        var length = new float[path.Count];
        for (int i = 1; i < path.Count; i++)
        {
            float step = Vector3.Distance(path[i - 1], path[i]);
            if (step > 6) return default;
            length[i] = length[i - 1] + step;
        }
        Vector3? Along(float fraction)
        {
            float d = fraction * length[^1];
            int i = Array.FindIndex(length, s => s >= d);
            var point = Vector3.Lerp(path[i - 1], path[i], (d - length[i - 1]) / (length[i] - length[i - 1]));
            return profile.Over(point.X, point.Y)?.Point;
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
