using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceMask3.MaskTrim;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>The free center curve and two three-way joins in head-local millimeters.</summary>
internal sealed class MaskSpine
{
    internal sealed record Path(Vector3?[] Curve, Vector3?[] Reference);
    internal sealed record Branch(Cubic Curve, Path Path);
    internal sealed record Join(Vector3 Point, Vector3? Reference, Branch[] Branches);

    internal Vector3 Forehead { get; }
    internal Vector3 Brow { get; }
    internal Cubic Bridge { get; }
    internal Vector3 Nose { get; }
    internal Path Ridge { get; }

    private readonly MaskContours plan;

    internal MaskSpine(MaskContours plan)
    {
        this.plan = plan;
        Forehead = Center(plan.Outer);
        Brow = Center(plan.Inner);
        var inner = plan.Inner.Marks[0]!.Value;
        Nose = plan.Outer.Marks[0]!.Value;
        float reach = Vector3.Distance(Brow, inner) / 4;
        Bridge = new(Brow, Brow + reach * Vector3.Normalize(Brow - Forehead),
            inner - reach * Vector3.Normalize(Nose - inner), inner);

        // Only use the skin for visibility. Projecting the bridge samples
        // back into the scan would reintroduce the dip between the eyes.
        var samples = new List<Vector3?> { Forehead };
        Straight(Forehead, Brow);
        Bridge.Append(samples);
        Straight(inner, Nose);
        Ridge = Trace(samples.ToArray());

        void Straight(Vector3 a, Vector3 b)
        {
            int n = Math.Max(1, (int)MathF.Ceiling(3 * Vector3.Distance(a, b)));
            for (int i = 1; i < n; i++) samples.Add(Vector3.Lerp(a, b, (float)i / n));
            samples.Add(b);
        }
    }

    internal Path Trace(Vector3?[] samples) =>
        new(samples, samples.Select(p => plan.Profile.Snap(p!.Value)).ToArray());

    // Intersect the actual brow span with the eye midplane, accounting
    // for unequal depths and asymmetric handles.
    private static Vector3 Center(MaskContours.Rim rim)
    {
        int i = Array.IndexOf(rim.Curve, rim.Marks[3]);
        while (rim.Curve[i + 1]!.Value.X > 0) i++;
        var a = rim.Curve[i]!.Value;
        var b = rim.Curve[i + 1]!.Value;
        return Vector3.Lerp(a, b, a.X / (a.X - b.X));
    }

    internal Join[] Fit(MaskTrim trim) =>
        [Fit(trim, Brow, Forehead, true), FitLower(trim)];

    internal Join FitLower(MaskTrim trim) => Fit(trim, Bridge.D, Nose, false);

    private readonly record struct Target(Vector3 Point, Vector3 Tangent);

    private Join Fit(MaskTrim trim, Vector3 start, Vector3 end, bool upper)
    {
        var stem = Vector3.Normalize(end - start);
        var across = Vector3.Normalize(Vector3.UnitX - stem.X * stem);
        // In the local cross-section the two arms and the yellow stem
        // divide the plane into thirds. The through-ridge stays continuous.
        Vector3 Direction(int i) => -.5f * stem + plan.Eyes[i].Side * (.5f * MathF.Sqrt(3)) * across;

        Target[] Targets(int i)
        {
            var loop = trim.Eyes[i];
            bool left = plan.Eyes[i].Side > 0;
            var mark = plan.Inner.Marks[upper ? (left ? 3 : 4) : (left ? 1 : 6)];
            int at = Array.IndexOf(loop, mark);
            int first = upper ? at : 1, last = upper ? loop.Length - 2 : at;
            var targets = new List<Target>();
            for (int k = first; k <= last; k++)
            {
                var tangent = loop[k + 1]!.Value - loop[k - 1]!.Value;
                if (tangent.LengthSquared() > 1e-8f)
                    targets.Add(new(loop[k]!.Value, Vector3.Normalize(tangent)));
            }
            return targets.ToArray();
        }

        // Search both purple returns for each shared ridge position.
        // Prefer short chords already near the desired endpoint tangents,
        // so enforcing them with the cubic handles needs little bending.
        var targets = new[] { Targets(0), Targets(1) };
        float Score(int i, Vector3 origin, out Target selected)
        {
            float best = float.PositiveInfinity;
            selected = default;
            var direction = Direction(i);
            foreach (var target in targets[i])
            {
                var delta = target.Point - origin;
                float length = delta.Length();
                if (length < .01f) continue;
                var chord = delta / length;
                float along = Vector3.Dot(chord, target.Tangent);
                if (MathF.Abs(along) > .9999f) continue;
                float score = Vector3.DistanceSquared(chord, direction) + along * along + .0002f * length * length;
                if (score < best) (best, selected) = (score, target);
            }
            return best;
        }

        float minimum = float.PositiveInfinity;
        Vector3 point = start;
        for (int step = 5; step <= 90; step++)
        {
            var p = Vector3.Lerp(start, end, step / 100f);
            float score = Score(0, p, out _) + Score(1, p, out _);
            if (score < minimum) (minimum, point) = (score, p);
        }

        if (!float.IsFinite(minimum)) return new(point, null, []);

        Branch Arm(int i)
        {
            Score(i, point, out var target);
            var delta = target.Point - point;
            var tangent = target.Tangent;
            var normal = delta - Vector3.Dot(delta, tangent) * tangent;
            float handle = delta.Length() / 3;
            var c = new Cubic(point, point + handle * Direction(i),
                target.Point - handle * Vector3.Normalize(normal), target.Point);
            return new(c, Trace(SkinCurves.SampleCubic(c.A, c.B, c.C, c.D)));
        }
        return new(point, plan.Profile.Snap(point), [Arm(0), Arm(1)]);
    }
}
