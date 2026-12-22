using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceMask3.MaskTrim;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Two junctions connected by five continuous bands around each temple.</summary>
internal sealed class MaskBands
{
    internal enum Kind { Guide, Outer, Eye, Rim, Opening }
    internal readonly record struct Line(Kind Kind, Vector3?[] Path, Vector3?[] Reference);
    internal List<Line> Lines { get; } = [];
    internal MaskJunction Brow { get; }
    internal MaskJunction Nose { get; }
    internal List<MaskJunction.Pair> Temples { get; } = [];

    internal MaskBands(MaskContours plan, MaskTrim trim)
    {
        Brow = new(plan, trim);
        Nose = new(plan, trim, lower: true);

        void Add(Kind kind, Vector3?[] path, Vector3?[]? reference = null) =>
            Lines.Add(new(kind, path, reference ?? path.Select(p => plan.Profile.Snap(p!.Value)).ToArray()));
        void Cap(Vector3 a, Vector3 b) =>
            Add(Kind.Guide, SkinCurves.SampleCubic(a, Vector3.Lerp(a, b, 1f / 3), Vector3.Lerp(a, b, 2f / 3), b));
        static Vector3?[] Sample(Cubic c) => SkinCurves.SampleCubic(c.A, c.B, c.C, c.D);
        void Draw(Kind kind, MaskJunction.Pair pair) =>
            Add(kind, [.. Sample(pair.First), .. Sample(pair.Second).Skip(1)]);

        Cap(Brow.Corners[4], Brow.Corners[5]);
        foreach (var junction in new[] { Brow, Nose })
        {
            var c = junction.Corners;
            Cap(c[0], c[2]);
            Cap(c[1], c[3]);
            foreach (var axis in junction.Axes) Draw(Kind.Guide, axis);
            foreach (var line in junction.Across) Draw(Kind.Outer, line);
            foreach (var line in junction.Turns) Draw(Kind.Eye, line);
        }

        foreach (var eye in plan.Eyes)
        {
            int side = eye.Side, index = side > 0 ? 2 : 5;
            var inner = plan.Inner.Marks[index]!.Value;
            var outer = plan.Outer.Marks[index]!.Value;
            Cap(inner, outer);
            var top = Brow.Cap(side);
            var bottom = Nose.Cap(side);
            for (int i = 0; i < top.Length; i++)
            {
                var a = top[i];
                var b = bottom[i];
                var center = Vector3.Lerp(inner, outer, (i + 1) / 5f);
                // Continue the cap tangents and the original vertical temple
                // handles. The two sides can have different cheek depths.
                Vector3 Control(Cubic c)
                {
                    var v = Vector3.Normalize(c.A - c.B);
                    var span = Vector2.Distance(new Vector2(c.A.X, c.A.Z), new Vector2(center.X, center.Z));
                    return c.A + v * (span / 2);
                }
                Vector3 Temple(Vector3 point) => center + Vector3.UnitY * ((point.Y - center.Y) * (2f / 3));
                var pair = new MaskJunction.Pair(new(a.A, Control(a), Temple(a.A), center),
                    new(center, Temple(b.A), Control(b), b.A));
                Temples.Add(pair);
                Draw(i switch { 0 => Kind.Eye, 1 => Kind.Guide, _ => Kind.Outer }, pair);
            }
        }
        Add(Kind.Rim, trim.Outer, plan.Outer.Snapped);
        foreach (var loop in trim.Eyes) Add(Kind.Opening, loop);
    }
}
