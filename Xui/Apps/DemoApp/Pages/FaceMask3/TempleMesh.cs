using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Indexed quad strips along the fitted mask bands, with open
/// temple strips as a fallback for incomplete landmark coverage.</summary>
internal sealed class TempleMesh
{
    internal const int Steps = 8, Across = 3;
    internal const int Rows = 2 * Steps + 1, Columns = Across + 1;
    internal readonly record struct Quad(int A, int B, int C, int D);
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Quad> Quads { get; } = [];
    internal List<int[]> TempleRows { get; } = [];
    // Ordered pairs along each purple boundary and its first adjacent band.
    internal Dictionary<int, List<(int Rim, int Band)>> Openings { get; } = [];
    // Each half runs from the nose to the middle of the forehead.
    internal Dictionary<int, List<int>> Perimeter { get; } = [];
    internal int ForeheadPole { get; private set; } = -1;
    internal int NosePole { get; private set; } = -1;

    internal TempleMesh(MaskContours plan, MaskBands? bands = null)
    {
        var points = new List<Vector3>();
        if (bands is not null)
            Connect(plan, bands, points);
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
        TempleRows = source.TempleRows;
        Openings = source.Openings;
        Perimeter = source.Perimeter;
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

    private void Connect(MaskContours plan, MaskBands bands, List<Vector3> points)
    {
        int Add(Vector3 p) { points.Add(p); return points.Count - 1; }
        var rows = bands.Rows[0];
        int brow = rows.Count - MaskBands.Bridge;
        // Reuse the four center vertices at each cap and the entire
        // bridge centerline. The eye strips close on their starting row.
        var lower = rows[0][2..].Select(Add).ToArray();
        var upper = rows[brow][2..].Select(Add).ToArray();
        NosePole = lower[0];
        ForeheadPole = upper[0];
        var ridge = rows.Skip(brow + 1).Select(row => Add(row[2])).ToArray();

        for (int side = 0; side < 2; side++)
        {
            rows = bands.Rows[side];
            int[] start = [Add(rows[0][0]), Add(rows[0][1]), .. lower];
            int[] previous = start;
            var outside = Perimeter[plan.Eyes[side].Side] = [start[^1]];
            var opening = Openings[plan.Eyes[side].Side] = [(start[0], start[1])];
            void Stitch(int[] row)
            {
                for (int col = 1; col < row.Length; col++)
                    Join(previous[col - 1], previous[col], row[col], row[col - 1], plan.Eyes[side].Side < 0);
                previous = row;
            }
            for (int j = 1; j < rows.Count; j++)
            {
                var row = rows[j];
                if (j < brow) Stitch(row.Select(Add).ToArray());
                else if (j == brow) Stitch([Add(row[0]), Add(row[1]), .. upper]);
                else Stitch([Add(row[0]), Add(row[1]), ridge[j - brow - 1]]);

                if (j <= brow) outside.Add(previous[^1]);
                opening.Add((previous[0], previous[1]));
                if (j == MaskBands.TempleRow) TempleRows.Add(previous);
            }
            Stitch(start[..3]);
        }
    }

    internal static Vector3[] Sample(Vector3?[] curve, int start, int end, int steps)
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
