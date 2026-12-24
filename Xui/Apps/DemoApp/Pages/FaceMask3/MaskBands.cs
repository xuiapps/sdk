using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Five bands from cheek to temple to brow. Two continue along the bridge.</summary>
internal sealed class MaskBands
{
    internal MaskSpine.Path[] AroundMask { get; }
    internal MaskSpine.Path[] AroundEyes { get; }
    // A row starts at the eye. Column two is the seam between the two
    // eye bands and the three outer bands. Both sides share the ridge.
    internal List<Vector3[]>[] Rows { get; } = [new(), new()];
    internal const int CheekRow = 8, TempleRow = CheekRow + 9, BrowRow = TempleRow + 11;
    internal const int Bridge = 8;
    private const int Density = 8;

    internal MaskBands(MaskContours plan, MaskTrim trim, MaskSpine.Join[] joins, bool traceGuides = true)
    {
        var spine = plan.Spine!;
        var upper = joins[0];
        var lower = joins[1];
        Vector3?[] ridge = [upper.Point,
            .. spine.Ridge.Curve.Where(p => p!.Value.Y < upper.Point.Y && p.Value.Y > lower.Point.Y),
            lower.Point];
        var center = TempleMesh.Sample(ridge, 0, ridge.Length - 1, Bridge * Density);
        var halves = new List<Vector3?>[2][];
        AroundEyes = traceGuides ? new MaskSpine.Path[2] : [];

        for (int i = 0; i < 2; i++)
        {
            int side = plan.Eyes[i].Side;
            int[] marks = side > 0 ? [1, 2, 3] : [6, 5, 4];
            var loop = trim.Eyes[i];
            var bottom = lower.Branches[i].Curve;
            var top = upper.Branches[i].Curve;
            int[] opening = [Array.IndexOf(loop, bottom.D),
                .. marks.Select(m => Array.IndexOf(loop, plan.Inner.Marks[m])), Array.IndexOf(loop, top.D)];
            var rim = side > 0 ? trim.Outer : trim.Outer.Reverse().ToArray();
            int[] outside = [0, .. marks.Select(m => Array.IndexOf(rim, plan.Outer.Marks[m]))];
            Vector3?[] crown = [.. rim.Skip(outside[3]).TakeWhile(p => side * p!.Value.X > 0), spine.Forehead];

            var eye = new List<Vector3?>();
            var rails = halves[i] = [new(), new(), new()];
            var bottomMid = bottom.Split(.5f).Left.D;
            var topMid = top.Split(.5f).Left.D;
            var bottomShift = bottomMid - (bottom.A + bottom.D) / 2;
            var topShift = topMid - (top.A + top.D) / 2;
            ReadOnlySpan<int> counts = [CheekRow, TempleRow - CheekRow, BrowRow - TempleRow, 6];
            for (int part = 0; part < counts.Length; part++)
            {
                int n = counts[part] * Density;
                var inner = TempleMesh.Sample(loop, opening[part], opening[part + 1], n);
                var outer = part == 3 ? TempleMesh.Sample(crown, 0, crown.Length - 1, n)
                    : TempleMesh.Sample(rim, outside[part], outside[part + 1], n);
                if (part == 0 && plan.NoseGuides.FirstOrDefault(g => g.Side == side && g.IsPad) is { Origin: { } origin } pad)
                {
                    // A row must land on the moving pad apex at every slider setting.
                    int at = Array.IndexOf(loop, Vector3.Lerp(origin, pad.Center, trim.PadAmount));
                    if (at > opening[0] && at < opening[1])
                    {
                        int k = Density * Enumerable.Range(1, counts[0] - 1)
                            .MinBy(j => Vector3.DistanceSquared(inner[j * Density], loop[at]!.Value));
                        inner = [.. TempleMesh.Sample(loop, opening[0], at, k),
                            .. TempleMesh.Sample(loop, at, opening[1], n - k).Skip(1)];
                    }
                }

                // At each cap the two-fifths divider ends on the red junction.
                // All other rails follow from the same cross-section.
                MaskTrim.Cubic? cap = part switch
                {
                    0 => Divider(bottom.A, inner, outer, false),
                    3 => Divider(top.A, inner, outer, true),
                    _ => null
                };
                for (int k = part == 0 ? 0 : 1; k <= n; k++)
                {
                    float t = (float)k / n;
                    var seam = cap is { } span ? span.Split(t).Left.D : Vector3.Lerp(inner[k], outer[k], .4f);
                    var mid = (inner[k] + seam) / 2;
                    // Carry the red arm's midpoint offset down to zero at the
                    // brow or cheek, so the purple divider meets it without a step.
                    if (part == 0) mid = k == 0 ? bottomMid : mid + (1 - t) * bottomShift;
                    if (part == 3) mid = k == n ? topMid : mid + t * topShift;
                    var one = Vector3.Lerp(seam, outer[k], 1f / 3);
                    var two = Vector3.Lerp(seam, outer[k], 2f / 3);
                    eye.Add(mid);
                    rails[0].Add(seam);
                    rails[1].Add(one);
                    rails[2].Add(two);
                    if (k % Density == 0) Rows[i].Add([inner[k], mid, seam, one, two, outer[k]]);
                }
            }

            Vector3?[] inside = [.. loop[opening[4]..], .. loop[1..(opening[0] + 1)]];
            var border = TempleMesh.Sample(inside, 0, inside.Length - 1, Bridge * Density);
            for (int k = 1; k < border.Length - 1; k++)
            {
                var mid = (border[k] + center[k]) / 2 +
                    Vector3.Lerp(topShift, bottomShift, (float)k / (border.Length - 1));
                eye.Add(mid);
                if (k % Density == 0) Rows[i].Add([border[k], mid, center[k]]);
            }
            if (traceGuides) AroundEyes[i] = spine.Trace([.. eye, eye[0]]);
        }

        AroundMask = traceGuides ? new MaskSpine.Path[3] : [];
        for (int j = 0; j < AroundMask.Length; j++)
            AroundMask[j] = spine.Trace([.. halves[0][j], .. halves[1][j].AsEnumerable().Reverse().Skip(1)]);
    }

    // Both rails are sampled in the sweep direction at equal arc fractions.
    // Blend their unit tangents 3:2, then scale the handle to a third of the span.
    private static MaskTrim.Cubic Divider(Vector3 pole, Vector3[] purple, Vector3[] green, bool upper)
    {
        var a = upper ? Vector3.Lerp(purple[0], green[0], .4f) : pole;
        var d = upper ? pole : Vector3.Lerp(purple[^1], green[^1], .4f);
        float reach = Vector3.Distance(a, d) / 3;
        Vector3 Handle(int at, int toward)
        {
            var eye = Vector3.Normalize(purple[toward] - purple[at]);
            var rim = Vector3.Normalize(green[toward] - green[at]);
            return reach * Vector3.Normalize(Vector3.Lerp(eye, rim, 2f / 5));
        }
        int n = purple.Length - 1;
        return new(a, a + Handle(0, 1), d + Handle(n, n - 1), d);
    }
}
