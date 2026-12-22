using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>One outer boundary and two closed eye holes. Amounts are in [0,1].</summary>
internal sealed record MaskTrim(Vector3?[] Outer, Vector3?[][] Eyes, float PadAmount)
{
    internal readonly record struct Cubic(Vector3 A, Vector3 B, Vector3 C, Vector3 D)
    {
        internal (Cubic Left, Cubic Right) Split(float t)
        {
            var a = Vector3.Lerp(A, B, t);
            var b = Vector3.Lerp(B, C, t);
            var c = Vector3.Lerp(C, D, t);
            var d = Vector3.Lerp(a, b, t);
            var e = Vector3.Lerp(b, c, t);
            var f = Vector3.Lerp(d, e, t);
            return (new(A, a, d, f), new(f, e, c, D));
        }

        internal void Append(List<Vector3?> points)
            => points.AddRange(SkinCurves.SampleCubic(A, B, C, D).Skip(1));

        internal void Blend(List<Vector3?> points, MaskContours.NoseGuide guide, float amount)
        {
            // Split the original cubic exactly, so both alternatives have two
            // spans. Interpolating corresponding handles preserves the tangents.
            var (first, last) = Split(.5f);
            var center = Vector3.Lerp(guide.Origin ?? first.D, guide.Center, amount);
            new Cubic(A, Vector3.Lerp(first.B, guide.StartHandle, amount),
                Vector3.Lerp(first.C, guide.FirstHandle, amount), center).Append(points);
            new Cubic(center, Vector3.Lerp(last.B, guide.SecondHandle, amount),
                Vector3.Lerp(last.C, guide.EndHandle, amount), D).Append(points);
        }
    }

    internal static Cubic Lower(IEnumerable<MaskContours.Handle> handles, Vector3 junction, Vector3 cheek, int side)
    {
        var handle = handles.Single(h => h.Anchor == cheek && (h.Control.X - cheek.X) * side < 0);
        var exit = handles.Single(h => h.Anchor == junction).Control;
        return new(junction, 2 * junction - exit, Vector3.Lerp(cheek, handle.Control, 2f / 3), cheek);
    }

    internal static MaskTrim Create(MaskContours plan, float cut, float pad)
    {
        Vector3?[] Loop(MaskContours.EyeOpening eye)
        {
            var side = eye.Side;
            var loop = eye.Loop;
            var cheek = plan.Inner.Marks[side > 0 ? 1 : 6]!.Value;
            var brow = plan.Inner.Marks[side > 0 ? 3 : 4]!.Value;
            var junction = eye.Junction!.Value;
            int bottom = Array.IndexOf(loop, cheek), top = Array.IndexOf(loop, brow);
            var red = plan.NoseGuides.FirstOrDefault(g => g.Side == side && !g.IsPad);
            var green = plan.NoseGuides.FirstOrDefault(g => g.Side == side && g.IsPad);
            var points = new List<Vector3?> { junction };
            int start = 1;
            if (green is not null)
            {
                var lower = Lower(plan.Handles, junction, cheek, side);
                var (before, after) = lower.Split(Parameter(loop, bottom, green.Curve[^1]!.Value));
                before.Blend(points, green, pad);
                after.Append(points);
                start = bottom + 1;
            }
            for (int i = start; i <= top; i++) points.Add(loop[i]);
            if (red is not null && cut > 0)
                new Cubic(brow, red.StartHandle, red.EndHandle, junction).Blend(points, red, cut);
            else points.AddRange(loop.Skip(top + 1));
            return points.ToArray();
        }
        return new(plan.Outer.Curve, plan.Eyes.Select(Loop).ToArray(), pad);
    }

    // The green rejoin is specified by arc length. Recover its original
    // Bézier parameter from the uniformly sampled junction-to-cheek span.
    internal static float Parameter(Vector3?[] loop, int end, Vector3 target)
    {
        float best = float.MaxValue, parameter = 0;
        for (int i = 0; i < end; i++)
        {
            var a = loop[i]!.Value;
            var delta = loop[i + 1]!.Value - a;
            float t = Math.Clamp(Vector3.Dot(target - a, delta) / delta.LengthSquared(), 0, 1);
            float d = Vector3.DistanceSquared(a + t * delta, target);
            if (d < best) (best, parameter) = (d, (i + t) / end);
        }
        return parameter;
    }
}
