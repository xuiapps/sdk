using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed class MaskContours
{
    internal record Rim(Vector3?[] Marks, Vector3?[] Curve);
    internal HeadSurface Surface { get; }
    internal Rim Inner { get; }
    internal Rim Outer { get; }
    internal Vector3?[] Ridge { get; }
    internal bool Complete => Inner.Marks.All(p => p.HasValue) && Outer.Marks.All(p => p.HasValue);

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
        // Keep the eye-plane stations from the first planner. Both rims visit
        // the same anatomical features in the same order, starting at the nose.
        Rim Trace(Vector3? nose, float cheek, float brow, Vector3? a, Vector3? b)
        {
            Vector3?[] marks = [nose, At(half, cheek), b, At(half, brow), At(0, brow + 4),
                At(-half, brow), a, At(-half, cheek)];
            return new(marks, Spline(marks));
        }
        Inner = Trace(bridge, -20, 25, left.Inner, right.Inner);
        Outer = Trace(lower, -40, 60, left.Outer, right.Outer);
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

    // Interpolate in the unwrapped skin chart so the cubic follows the bridge
    // and wraps around the temples. A missing station or cell leaves an open gap.
    private Vector3?[] Spline(Vector3?[] marks)
    {
        const int steps = 96;
        var curve = new Vector3?[steps * marks.Length + 1];
        Vector2? Knot(int i) => marks[(i + marks.Length) % marks.Length] is { } p ? new(Chart(p).U, p.Y) : null;
        for (int i = 0; i < marks.Length; i++)
        {
            curve[i * steps] = marks[i];
            if (Knot(i) is not { } a || Knot(i + 1) is not { } b) continue;
            Vector2 s = (b - (Knot(i - 1) ?? a)) * .5f, e = ((Knot(i + 2) ?? b) - a) * .5f;
            for (int j = 1; j < steps; j++)
            {
                float t = (float)j / steps, r = 1 - t;
                var uv = Vector2.Lerp(a, b, t * t * (3 - 2 * t)) + t * r * (r * s - t * e);
                curve[i * steps + j] = Sample(uv);
            }
        }
        curve[^1] = curve[0];
        return curve;
    }

    private Vector3? Sample(Vector2 uv)
    {
        int u = (int)MathF.Floor(uv.X), y = (int)MathF.Floor(uv.Y);
        if (u < -HeadSurface.Half || u >= HeadSurface.Half || y < Bottom || y >= Top) return null;
        int k = Id(u, y);
        var a = Surface.Nodes[k];
        var b = Surface.Nodes[k + 1];
        var c = Surface.Nodes[k + Width];
        var d = Surface.Nodes[k + Width + 1];
        if (a.Frames * b.Frames * c.Frames * d.Frames == 0) return null;
        float t = uv.X - u;
        return Vector3.Lerp(Vector3.Lerp(a.Point, b.Point, t), Vector3.Lerp(c.Point, d.Point, t), uv.Y - y);
    }
}
