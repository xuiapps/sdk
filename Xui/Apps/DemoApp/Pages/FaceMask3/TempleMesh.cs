using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Indexed quad strips along the fitted mask bands, with open
/// temple strips as a fallback for incomplete landmark coverage.</summary>
internal sealed class TempleMesh
{
    internal const int Steps = 8, Across = 3;
    internal const int Rows = 2 * Steps + 1, Columns = Across + 1;
    private const int Bridge = 8;
    internal readonly record struct Quad(int A, int B, int C, int D);
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Quad> Quads { get; } = [];
    internal int ForeheadPole { get; private set; } = -1;
    internal int NosePole { get; private set; } = -1;

    internal TempleMesh(MaskContours plan, MaskTrim? trim = null, MaskBands? bands = null)
    {
        var points = new List<Vector3>();
        if (trim is not null && bands is not null)
            Connect(plan, trim, bands, points);
        else
        {
            Sweep(3, 2, 1, false);
            Sweep(4, 5, 6, true);
        }
        Points = points.ToArray();
        Normals = ComputeNormals(Points);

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

    internal TempleMesh(TempleMesh source, Vector3[] points)
    {
        Points = points;
        Quads = source.Quads;
        NosePole = source.NosePole;
        ForeheadPole = source.ForeheadPole;
        Normals = ComputeNormals(points);
    }

    private Vector3[] ComputeNormals(Vector3[] points)
    {
        var normals = new Vector3[points.Length];
        foreach (var (a, b, c, d) in Quads)
        {
            var normal = Vector3.Cross(points[c] - points[a], points[d] - points[b]);
            normals[a] += normal;
            normals[b] += normal;
            normals[c] += normal;
            normals[d] += normal;
        }
        for (int i = 0; i < normals.Length; i++)
            normals[i] = normals[i].LengthSquared() > 1e-10f ? Vector3.Normalize(normals[i]) : Vector3.UnitZ;
        return normals;
    }

    private void Join(int a, int b, int c, int d, bool reverse)
        => Quads.Add(reverse ? new(a, d, c, b) : new(a, b, c, d));

    private void Connect(MaskContours plan, MaskTrim trim, MaskBands bands, List<Vector3> points)
    {
        int Add(Vector3 p) { points.Add(p); return points.Count - 1; }
        var upper = bands.Joins[0];
        var lower = bands.Joins[1];
        // The ridge and the three bands above and below it have one set
        // of indices shared by both halves. Each pole has six incident edges.
        var ridge = plan.Spine!.Ridge.Curve;
        Vector3?[] center = [upper.Point,
            .. ridge.Where(p => p!.Value.Y < upper.Point.Y && p.Value.Y > lower.Point.Y),
            lower.Point];
        var spine = Sample(center, 0, center.Length - 1, Bridge).Select(Add).ToArray();
        ForeheadPole = spine[0];
        NosePole = spine[^1];
        int[] Cap(int pole, int index) => [pole,
            Add(bands.AroundMask[1].Curve[index]!.Value),
            Add(bands.AroundMask[2].Curve[index]!.Value),
            Add(bands.Outer[0][index]!.Value)];
        var bottom = Cap(NosePole, 0);
        var top = Cap(ForeheadPole, bands.Stations[0][4]);

        for (int side = 0; side < 2; side++)
        {
            int sign = plan.Eyes[side].Side;
            var stations = bands.Stations[side];
            var loop = trim.Eyes[side];
            var divider = bands.AroundEyes[side].Curve;
            int[] opening = [Array.IndexOf(loop, lower.Branches[side].Curve.D),
                Array.IndexOf(loop, plan.Inner.Marks[sign > 0 ? 1 : 6]),
                Array.IndexOf(loop, plan.Inner.Marks[sign > 0 ? 2 : 5]),
                Array.IndexOf(loop, plan.Inner.Marks[sign > 0 ? 3 : 4]),
                Array.IndexOf(loop, upper.Branches[side].Curve.D)];

            // Walk from the nose around the temple to the forehead. Each
            // span uses equal arc lengths on each rail and shares its last
            // cross-section with the next span.
            int[] start = [Add(loop[opening[0]]!.Value), Add(divider[0]!.Value), .. bottom];
            int[] previous = start;
            void Stitch(int[] row)
            {
                for (int col = 1; col < row.Length; col++)
                    Join(previous[col - 1], previous[col], row[col], row[col - 1], sign < 0);
                previous = row;
            }

            ReadOnlySpan<int> counts = [8, 9, 11, 6];
            for (int part = 0; part < counts.Length; part++)
            {
                int n = counts[part];
                int a = stations[part], b = stations[part + 1];
                var edge = Sample(loop, opening[part], opening[part + 1], n);
                if (part == 0 && plan.NoseGuides.FirstOrDefault(g => g.Side == sign && g.IsPad) is { Origin: { } origin } pad)
                {
                    // Preserve the pad apex even when it falls between stations.
                    var apex = Vector3.Lerp(origin, pad.Center, trim.PadAmount);
                    int at = Array.IndexOf(loop, apex);
                    if (at > opening[0] && at < opening[1])
                    {
                        int k = Enumerable.Range(1, n - 1).MinBy(j => Vector3.DistanceSquared(edge[j], apex));
                        edge = [.. Sample(loop, opening[0], at, k), .. Sample(loop, at, opening[1], n - k).Skip(1)];
                    }
                }
                var eye = Sample(divider, a, b, n);
                var rim = Sample(bands.Outer[side], a, b, n);
                var rails = bands.AroundMask.Select(path => side == 0
                    ? Sample(path.Curve, a, b, n)
                    : Sample(path.Curve, path.Curve.Length - 1 - a, path.Curve.Length - 1 - b, n)).ToArray();
                for (int j = 1; j <= n; j++)
                {
                    int[] row = new int[6];
                    row[0] = Add(edge[j]);
                    row[1] = Add(eye[j]);
                    if (part == 3 && j == n) top.CopyTo(row, 2);
                    else
                    {
                        for (int r = 0; r < 3; r++) row[r + 2] = Add(rails[r][j]);
                        row[5] = Add(rim[j]);
                    }
                    Stitch(row);
                }
            }

            // Only the two eye bands continue down the bridge. The first
            // and last rows lie on the two red branches.
            Vector3?[] inside = [.. loop[opening[4]..], .. loop[1..(opening[0] + 1)]];
            var inner = Sample(inside, 0, inside.Length - 1, Bridge);
            var middle = Sample(divider, stations[4], divider.Length - 1, Bridge);
            for (int j = 1; j < Bridge; j++)
                Stitch([Add(inner[j]), Add(middle[j]), spine[j]]);
            Stitch(start[..3]);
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
