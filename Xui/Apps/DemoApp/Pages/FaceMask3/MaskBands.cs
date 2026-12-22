using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Four dividers across each temple. The second runs through both red junctions.</summary>
internal sealed class MaskBands
{
    internal MaskSpine.Path[] AroundMask { get; }
    internal MaskSpine.Path[] AroundEyes { get; }
    internal MaskSpine.Join[] Joins { get; }
    // Per half, the pole, cheek, temple, brow and other pole have
    // matching sample indices on the dividers and outer boundary.
    internal int[][] Stations { get; } = new int[2][];
    internal Vector3?[][] Outer { get; } = new Vector3?[2][];

    internal MaskBands(MaskContours plan, MaskTrim trim, MaskSpine.Join[] joins)
    {
        var spine = plan.Spine!;
        Joins = joins;
        var upper = joins[0];
        // The pad only reshapes the edge of the opening. Use the same
        // bridge cut with the pad off for the entire second purple ring,
        // including its turn around the lower junction.
        var guide = trim.PadAmount == 0 ? trim : MaskTrim.Create(plan, trim.CutAmount, 0);
        var lower = guide == trim ? joins[1] : spine.FitLower(guide);
        if (lower.Branches.Length != 2) (guide, lower) = (trim, joins[1]);
        var halves = new List<Vector3>[2][];
        Vector3[] ridge = [upper.Point,
            .. spine.Ridge.Curve.OfType<Vector3>().Where(p => p.Y < upper.Point.Y && p.Y > lower.Point.Y),
            lower.Point];
        AroundEyes = new MaskSpine.Path[2];

        for (int i = 0; i < 2; i++)
        {
            // Corresponding stations run from the nose, under the eye,
            // through the temple and brow to the center of the forehead.
            bool left = plan.Eyes[i].Side > 0;
            int[] stations = left ? [1, 2, 3] : [6, 5, 4];
            var inner = Half(plan.Inner, spine.Brow, left, stations);
            var outer = Half(plan.Outer, spine.Forehead, left, stations);
            var loop = guide.Eyes[i];
            var bottom = lower.Branches[i].Curve;
            var top = upper.Branches[i].Curve;
            int[] indices = [Array.IndexOf(loop, bottom.D),
                .. stations.Select(s => Array.IndexOf(loop, plan.Inner.Marks[s])), Array.IndexOf(loop, top.D)];

            List<Vector3>[] rows = halves[i] = [new(), new(), new()];
            var guideSeam = new List<Vector3>();
            var eye = new List<Vector3>();
            var landmarks = Stations[i] = new int[5];
            var rimSamples = new List<Vector3?>();
            for (int part = 0; part < 4; part++)
            {
                var a = inner[part];
                var b = outer[part];
                var purple = loop[indices[part]..(indices[part + 1] + 1)].Select(p => p!.Value).ToArray();
                int count = Math.Max(a.Length, b.Length) - 1;
                for (int k = part == 0 ? 0 : 1; k <= count; k++)
                {
                    float t = (float)k / count;
                    var rim = Sample(b, t);
                    rimSamples.Add(rim);
                    var baseline = Vector3.Lerp(Sample(a, t), rim, .4f);
                    // This smooth guide sets the spacing of the two outer
                    // dividers. Only the innermost green touches the joins.
                    Vector3 Seam(Vector3 noseJoin)
                    {
                        if (part is 1 or 2) return baseline;
                        bool nose = part == 0;
                        float u = nose ? 1 - t : t;
                        var pole = nose ? noseJoin : upper.Point;
                        var original = Vector3.Lerp(nose ? a[0] : a[^1], nose ? b[0] : b[^1], .4f);
                        return u == 1 ? pole : baseline + (pole - original) * (u * u * (3 - 2 * u));
                    }
                    var seam = Seam(joins[1].Point);
                    rows[0].Add(seam);
                    rows[1].Add(Vector3.Lerp(seam, rim, 1f / 3));
                    rows[2].Add(Vector3.Lerp(seam, rim, 2f / 3));
                    guideSeam.Add(Seam(lower.Point));
                    eye.Add(Sample(purple, t));
                }
                landmarks[part + 1] = eye.Count - 1;
            }
            Outer[i] = rimSamples.ToArray();
            int brow = landmarks[3];

            EnterJoin(rows[0], joins[1].Branches[i].Curve, spine.Nose, 0, 1);
            EnterJoin(guideSeam, bottom, spine.Nose, 0, 1);
            for (int k = 0; k <= brow; k++)
                eye[k] = (guideSeam[k] + eye[k]) / 2;

            // Close the eye loop up the bridge. Pair the inside edge of
            // this eye with the yellow spine, including the free cubic in
            // depth. Never project these rows into the measured nose dip.
            Vector3?[] inside = [.. loop[indices[4]..], .. loop[1..(indices[0] + 1)]];
            int bridge = eye.Count - 1;
            for (int k = 1; k < inside.Length - 1; k++)
                eye.Add((inside[k]!.Value + Sample(ridge, (float)k / (inside.Length - 1))) / 2);
            eye[0] = bottom.Split(.5f).Left.D;
            eye[bridge] = top.Split(.5f).Left.D;
            // Give the green divider its own sweep into the junction.
            // The purple brow can then follow the opening all the way in.
            BrowArc(rows[0], brow, bridge, -JoinDirection(top, spine.Forehead), .40f, .34f);
            RoundTurn(eye, bridge, top, brow);
            RoundTurn(eye, 0, bottom);
            AroundEyes[i] = spine.Trace([.. eye, eye[0]]);
        }

        AroundMask = new MaskSpine.Path[3];
        for (int j = 0; j < AroundMask.Length; j++)
            AroundMask[j] = spine.Trace([.. halves[0][j], .. halves[1][j].AsEnumerable().Reverse().Skip(1)]);
    }

    private static Vector3[][] Half(MaskContours.Rim rim, Vector3 center, bool left, int[] stations)
    {
        var path = left ? rim.Curve : rim.Curve.Reverse().ToArray();
        int[] index = [0, .. stations.Select(s => Array.IndexOf(path, rim.Marks[s]))];
        var spans = new Vector3[4][];
        for (int j = 0; j < 3; j++)
            spans[j] = path[index[j]..(index[j + 1] + 1)].Select(p => p!.Value).ToArray();
        var brow = path.Skip(index[3]).Select(p => p!.Value).TakeWhile(p => left ? p.X > 0 : p.X < 0);
        spans[3] = [.. brow, center];
        return spans;
    }

    private static Vector3 Sample(Vector3[] curve, float t)
    {
        if (curve.Length == 1) return curve[0];
        float s = t * (curve.Length - 1);
        int i = Math.Min((int)s, curve.Length - 2);
        return Vector3.Lerp(curve[i], curve[i + 1], s - i);
    }

    // At each red junction the two halves share only the position.
    private static Vector3 JoinDirection(MaskTrim.Cubic arm, Vector3 rim) =>
        Vector3.Normalize(Vector3.Normalize(rim - arm.A) + Vector3.Normalize(arm.B - arm.A));

    // One cubic from above the eye to the red branch. Carry the temple
    // tangent inward before turning down, with no intermediate seam samples.
    private static void BrowArc(List<Vector3> loop, int start, int end, Vector3 tangent,
        float browReach, float endReach)
    {
        var a = loop[start];
        var d = loop[end];
        float length = Vector3.Distance(a, d);
        var curve = new MaskTrim.Cubic(a, a + length * browReach * Vector3.Normalize(a - loop[start - 1]),
            d - length * endReach * tangent, d);
        for (int k = start + 1; k < end; k++)
            loop[k] = curve.Split((float)(k - start) / (end - start)).Left.D;
    }

    private static void EnterJoin(List<Vector3> seam,
        MaskTrim.Cubic arm, Vector3 rim, int start, int step)
    {
        var stem = rim - arm.A;
        var direction = JoinDirection(arm, rim);
        // Ease back into the previous flow before reaching the cheek or brow.
        // Shorten the blend on a narrow nose to clear the next green band.
        float reach = Math.Min(24, 2 * stem.Length());
        int end = start;
        float length = 0;
        while (length < reach && Math.Abs(end - start) < seam.Count / 4)
        {
            length += Vector3.Distance(seam[end], seam[end + step]);
            end += step;
        }
        var chord = seam[end] - arm.A;
        var outgoing = Vector3.Normalize(seam[end + step] - seam[end]);
        float handle = chord.Length() / 3;
        var span = new MaskTrim.Cubic(arm.A, arm.A + direction * handle, seam[end] - outgoing * handle, seam[end]);
        float distance = 0;
        var previous = arm.A;
        for (int k = start + step; k != end; k += step)
        {
            distance += Vector3.Distance(previous, seam[k]);
            previous = seam[k];
            seam[k] = span.Split(distance / length).Left.D;
        }
    }

    // The cubics crossing the red arm share a tangent.
    // Use millimeters along the loop so the corner radius doesn't depend
    // on how densely the two adjoining spans happened to be sampled.
    private static void RoundTurn(List<Vector3> loop, int center, MaskTrim.Cubic arm, int? brow = null)
    {
        int n = loop.Count;
        int Index(int offset) => (center + offset + n) % n;
        Vector3 At(int offset) => loop[Index(offset)];
        int Extent(int sign)
        {
            int k = sign;
            float length = Vector3.Distance(At(k), At(0));
            while (length < 9 && Math.Abs(k) < n / 4)
            {
                length += Vector3.Distance(At(k), At(k + sign));
                k += sign;
            }
            return k;
        }

        int before = Extent(-1), after = Extent(1);
        var (first, last) = arm.Split(.5f);
        var normal = Vector3.Normalize(last.B - first.C);
        var chord = At(after) - At(before);
        var tangent = Vector3.Normalize(chord - normal * Vector3.Dot(chord, normal));
        void Blend(int end)
        {
            int sign = Math.Sign(end);
            var a = At(0);
            var d = At(end);
            float reach = Vector3.Distance(a, d) / 3;
            var curve = new MaskTrim.Cubic(a, a + sign * reach * tangent,
                d - reach * Vector3.Normalize(At(end + sign) - d), d);
            for (int k = sign; k != end; k += sign)
                loop[Index(k)] = curve.Split((float)k / end).Left.D;
        }
        if (brow is { } start)
            BrowArc(loop, start, center, tangent, .46f, .25f);
        else
            Blend(before);
        Blend(after);
    }
}
