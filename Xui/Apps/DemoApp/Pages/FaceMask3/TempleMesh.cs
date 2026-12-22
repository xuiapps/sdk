using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Two independent open strips. Rows run from brow to temple to
/// cheek. Columns run from the inner Bézier to the outer Bézier.</summary>
internal sealed class TempleMesh
{
    internal const int Steps = 8, Across = 3;
    internal const int Rows = 2 * Steps + 1, Columns = Across + 1;
    internal readonly record struct Quad(int A, int B, int C, int D);
    internal Vector3[] Points { get; } = new Vector3[2 * Rows * Columns];
    internal Vector3[] Normals { get; } = new Vector3[2 * Rows * Columns];
    internal List<Quad> Quads { get; } = [];

    internal TempleMesh(MaskContours plan)
    {
        Sweep(0, 3, 2, 1);
        Sweep(Rows * Columns, 4, 5, 6);
        for (int i = 0; i < Normals.Length; i++)
            Normals[i] = Normals[i].LengthSquared() > 1e-10f ? Vector3.Normalize(Normals[i]) : Vector3.UnitZ;

        void Sweep(int offset, int brow, int temple, int cheek)
        {
            var inner = Rail(plan.Inner, brow, temple, cheek);
            var outer = Rail(plan.Outer, brow, temple, cheek);
            for (int row = 0; row < Rows; row++)
            for (int col = 0; col < Columns; col++)
            {
                int i = offset + row * Columns + col;
                Points[i] = Vector3.Lerp(inner[row], outer[row], (float)col / Across);
                if (row == 0 || col == 0) continue;
                int a = i - Columns - 1, b = i - 1, d = i - Columns;
                // Reverse winding on the opposite side. The two spans
                // share their temple row, including both center anchors.
                if (offset != 0) (b, d) = (d, b);
                Quads.Add(new(a, b, i, d));
                var normal = Vector3.Cross(Points[i] - Points[a], Points[d] - Points[b]);
                Normals[a] += normal;
                Normals[b] += normal;
                Normals[i] += normal;
                Normals[d] += normal;
            }
        }
    }

    private static Vector3[] Rail(MaskContours.Rim rim, int brow, int temple, int cheek)
    {
        var rail = new Vector3[Rows];
        SpanBetween(brow, temple, 0);
        SpanBetween(temple, cheek, Steps);
        return rail;

        void SpanBetween(int from, int to, int row)
        {
            // Use equal arc fractions on each side of the temple separately.
            // A whole-rim resample would miss the CI–CO station.
            int start = Array.IndexOf(rim.Curve, rim.Marks[from]);
            int end = Array.IndexOf(rim.Curve, rim.Marks[to]);
            int direction = Math.Sign(end - start);
            var distance = new float[Math.Abs(end - start) + 1];
            Vector3 At(int i) => rim.Curve[start + i * direction]!.Value;
            for (int i = 1; i < distance.Length; i++)
                distance[i] = distance[i - 1] + Vector3.Distance(At(i - 1), At(i));
            rail[row] = At(0);
            rail[row + Steps] = At(distance.Length - 1);
            int k = 1;
            for (int j = 1; j < Steps; j++)
            {
                float target = distance[^1] * j / Steps;
                while (distance[k] < target) k++;
                float fraction = (target - distance[k - 1]) / (distance[k] - distance[k - 1]);
                rail[row + j] = Vector3.Lerp(At(k - 1), At(k), fraction);
            }
        }
    }
}
