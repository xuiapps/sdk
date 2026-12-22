using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Three quads across each temple. Two bands close around the oval,
/// and the inner band returns along each side of the nose.</summary>
internal sealed class TempleMesh
{
    internal const int Steps = 8, Across = 3;
    internal const int Rows = 2 * Steps + 1, Columns = Across + 1;
    private const int Upper = 4, Lower = 5, Bridge = 4;
    internal readonly record struct Quad(int A, int B, int C, int D);
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Quad> Quads { get; } = [];
    internal int ForeheadPole { get; private set; } = -1;
    internal int NosePole { get; private set; } = -1;

    internal TempleMesh(MaskContours plan, MaskTrim? trim = null)
    {
        var points = new List<Vector3>();
        Sweep(3, 2, 1, false);
        Sweep(4, 5, 6, true);
        if (trim is not null) Connect(plan, trim, points);
        Points = points.ToArray();
        Normals = new Vector3[Points.Length];
        foreach (var (a, b, c, d) in Quads)
        {
            var normal = Vector3.Cross(Points[c] - Points[a], Points[d] - Points[b]);
            Normals[a] += normal;
            Normals[b] += normal;
            Normals[c] += normal;
            Normals[d] += normal;
        }
        for (int i = 0; i < Normals.Length; i++)
            Normals[i] = Normals[i].LengthSquared() > 1e-10f ? Vector3.Normalize(Normals[i]) : Vector3.UnitZ;

        void Sweep(int brow, int temple, int cheek, bool reverse)
        {
            var inner = Rail(plan.Inner, brow, temple, cheek);
            var outer = Rail(plan.Outer, brow, temple, cheek);
            for (int row = 0; row < Rows; row++)
            for (int col = 0; col < Columns; col++)
            {
                int i = points.Count;
                points.Add(Vector3.Lerp(inner[row], outer[row], (float)col / Across));
                if (row > 0 && col > 0) Join(i - Columns - 1, i - 1, i, i - Columns, reverse);
            }
        }
    }

    private void Join(int a, int b, int c, int d, bool reverse)
        => Quads.Add(reverse ? new(a, d, c, b) : new(a, b, c, d));

    private void Connect(MaskContours plan, MaskTrim trim, List<Vector3> points)
    {
        int Add(Vector3 p) { points.Add(p); return points.Count - 1; }
        var top = plan.Outer.Curve;
        int Start(int mark) => Array.IndexOf(top, plan.Outer.Marks[mark]);
        var crown = Sample(top, Start(3), Start(4), 2 * Upper);
        var nose = plan.Outer.Marks[0]!.Value;
        var ni = plan.Inner.Marks[0]!.Value;
        float browY = plan.Inner.Marks[3]!.Value.Y;
        var junction = (trim.Eyes[0][0]!.Value + trim.Eyes[1][0]!.Value) / 2;

        // Both halves reuse these vertices. At each pole, one edge runs
        // out to the oval, two around it, two to the eyes and one along
        // the bridge. No duplicated or collapsed vertices at the turns.
        Vector3 Ridge(float y)
        {
            var sample = plan.Ridge.Where(p => p.HasValue).MinBy(p => Math.Abs(p!.Value.Y - y));
            return sample ?? Vector3.Lerp(ni, nose, Math.Clamp((ni.Y - y) / (ni.Y - nose.Y), 0, 1));
        }
        var spine = new int[Bridge + 1];
        spine[0] = ForeheadPole = Add(Ridge(float.Lerp(browY, crown[Upper].Y, .2f)));
        spine[Bridge] = NosePole = Add(Ridge(float.Lerp(junction.Y, nose.Y, .17f)));
        for (int i = 1; i < Bridge; i++)
            spine[i] = Add(Ridge(float.Lerp(points[ForeheadPole].Y, points[NosePole].Y, (float)i / Bridge)));

        int[] Center(int pole, Vector3 edge) =>
            [pole, Add(Ridge((points[pole].Y + edge.Y) / 2)), Add(edge)];
        var upper = Center(ForeheadPole, crown[Upper]);
        var lower = Center(NosePole, nose);

        for (int side = 0; side < plan.Eyes.Length; side++)
        {
            bool left = plan.Eyes[side].Side > 0;
            int first = left ? 0 : Rows * Columns;
            int last = first + (Rows - 1) * Columns;
            var loop = trim.Eyes[side];
            int brow = Array.IndexOf(loop, plan.Inner.Marks[left ? 3 : 4]);
            int cheek = Array.IndexOf(loop, plan.Inner.Marks[left ? 1 : 6]);
            var eyeTop = Sample(loop, brow, loop.Length - 1, Upper + Bridge);
            // The moving pad vertex must stay on the white guide at every
            // slider value. Sample the two sides of that vertex separately.
            var pad = plan.NoseGuides.FirstOrDefault(g => g.Side == plan.Eyes[side].Side && g.IsPad);
            int padIndex = pad?.Origin is { } origin
                ? Array.IndexOf(loop, Vector3.Lerp(origin, pad.Center, trim.PadAmount)) : -1;
            Vector3[] eyeBottom = padIndex <= 0 ? Sample(loop, cheek, 0, Lower) :
                [.. Sample(loop, cheek, padIndex, Lower - 2), .. Sample(loop, padIndex, 0, 2).Skip(1)];
            var outerBottom = Sample(top, Start(left ? 1 : 6), left ? 0 : top.Length - 1, Lower);
            var browLine = left ? crown[..(Upper + 1)] : crown.Reverse().Take(Upper + 1).ToArray();

            int Cap(bool above, int edge, Vector3[] outside, Vector3[] inside, int[] center)
            {
                int n = outside.Length - 1;
                int[] previous = [edge, edge + 1, edge + 2, edge + 3];
                for (int i = 1; i <= n; i++)
                {
                    int[] row = new int[Columns];
                    row[0] = Add(inside[i]);
                    if (i == n) center.CopyTo(row, 1);
                    else
                    {
                        float t = (float)i / n;
                        // Fade the first interior rail into the pole. Keep
                        // the second halfway between that rail and the rim.
                        var rail = Vector3.Lerp(points[edge + 1], points[center[0]], t);
                        if (!above)
                        {
                            var chord = Vector3.Lerp(outside[0], outside[n], t);
                            rail += (outside[i] - chord) * .55f;
                        }
                        row[1] = Add(rail);
                        row[2] = Add((rail + outside[i]) * .5f);
                        row[3] = Add(outside[i]);
                    }
                    for (int j = 0; j < Across; j++)
                        Join(previous[j], row[j], row[j + 1], previous[j + 1], above == left);
                    previous = row;
                }
                return previous[0];
            }

            int hole = Cap(true, first, browLine, eyeTop, upper);
            int end = Cap(false, last, outerBottom, eyeBottom, lower);
            for (int i = 1; i <= Bridge; i++)
            {
                int next = i == Bridge ? end : Add(eyeTop[Upper + i]);
                Join(hole, next, spine[i], spine[i - 1], left);
                hole = next;
            }
        }
    }

    private static Vector3[] Sample(Vector3?[] curve, int start, int end, int steps)
    {
        int direction = Math.Sign(end - start);
        var distance = new float[Math.Abs(end - start) + 1];
        Vector3 At(int i) => curve[start + i * direction]!.Value;
        for (int i = 1; i < distance.Length; i++)
            distance[i] = distance[i - 1] + Vector3.Distance(At(i - 1), At(i));
        var samples = new Vector3[steps + 1];
        samples[0] = At(0);
        samples[steps] = At(distance.Length - 1);
        int k = 1;
        for (int j = 1; j < steps; j++)
        {
            float target = distance[^1] * j / steps;
            while (distance[k] < target) k++;
            float fraction = (target - distance[k - 1]) / (distance[k] - distance[k - 1]);
            samples[j] = Vector3.Lerp(At(k - 1), At(k), fraction);
        }
        return samples;
    }

    private static Vector3[] Rail(MaskContours.Rim rim, int brow, int temple, int cheek)
    {
        int Index(int mark) => Array.IndexOf(rim.Curve, rim.Marks[mark]);
        var upper = Sample(rim.Curve, Index(brow), Index(temple), Steps);
        var lower = Sample(rim.Curve, Index(temple), Index(cheek), Steps);
        return [.. upper, .. lower.Skip(1)];
    }
}
