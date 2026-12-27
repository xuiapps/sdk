using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed partial class LensLoft
{
    internal readonly record struct Grid(int Start, int Rows, Vector3[] Rim);
    internal List<Grid> Grids { get; } = [];

    // Inspect the ruled surface in isolation. Only the correspondence changes,
    // never the fitted mask or the points along a generator.
    internal LensLoft(TempleMesh mask, LensPlane plane, MaskLenses.Lens[] lenses, CancellationToken token)
    {
        Mask = mask;
        var vertices = new List<Vector3>();
        for (int eye = 0; eye < 2; eye++)
        {
            token.ThrowIfCancellationRequested();
            int side = 2 * eye - 1;
            var root = mask.Openings[side].Select(pair => mask.Points[pair.Rim]).ToArray();
            var rim = Match(root, lenses[eye], plane, side);
            int n = root.Length;
            int longest = 0;
            for (int i = 1; i < n; i++)
                if (Vector3.DistanceSquared(root[i], rim[i]) > Vector3.DistanceSquared(root[longest], rim[longest]))
                    longest = i;

            // Both adjacent columns, measured at both ends of the longest span.
            float Width(Vector3[] loop) => (Vector3.Distance(loop[longest], loop[(longest + 1) % n]) +
                Vector3.Distance(loop[longest], loop[(longest + n - 1) % n])) / 2;
            float width = (Width(root) + Width(rim)) / 2;
            int rows = Math.Max(1, (int)MathF.Round(Vector3.Distance(root[longest], rim[longest]) / width));
            Grids.Add(new(vertices.Count, rows, rim));
            vertices.AddRange(root);
            for (int row = 1; row <= rows; row++)
            {
                int start = vertices.Count;
                for (int i = 0; i < n; i++)
                    vertices.Add(row == rows ? rim[i] : Vector3.Lerp(root[i], rim[i], row / (float)rows));
                Strip(side, start - n, start, n);
            }
        }
        Points = vertices.ToArray();
        Normals = VertexNormals(plane.Normal);
    }

    private static Vector3[] Match(Vector3[] root, MaskLenses.Lens lens, LensPlane plane, int side)
    {
        int n = root.Length;
        var radial = Correspondence(root, lens, plane, side);
        var knots = radial.ToArray();
        Vector3 At(int k) => lens.Outline[(k % Steps + Steps) % Steps];

        // Score both corners of each generator against the two boundary edges.
        // Penalize taper as well, so neighboring columns keep similar widths.
        static float Cost(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var u = Unit(b - a, default);
            var v = Unit(d - c, default);
            var x = Unit(c - a, default);
            var y = Unit(d - b, default);
            static float Square(float f) => f * f;
            float width = Vector3.Distance(a, b), end = Vector3.Distance(c, d);
            return Square(Vector3.Dot(u, x)) + Square(Vector3.Dot(u, y)) +
                Square(Vector3.Dot(v, x)) + Square(Vector3.Dot(v, y)) +
                2 * Square((end - width) / Math.Max(.01f, end + width));
        }

        // Choose existing lens samples only. Keep the cyclic order even where
        // the nose pad doubles back, and stay close to the gaze sections.
        for (int pass = 0; pass < 6; pass++)
        {
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                int prev = (i + n - 1) % n, next = (i + 1) % n;
                int low = Math.Max(radial[i] - 12, knots[next] - (next == 0 ? Steps : 0) + 3);
                int high = Math.Min(radial[i] + 12, knots[prev] + (i == 0 ? Steps : 0) - 3);
                int best = knots[i];
                float score = float.PositiveInfinity;
                for (int k = low; k <= high; k++)
                {
                    float cost = Cost(root[prev], root[i], At(knots[prev]), At(k)) +
                        Cost(root[i], root[next], At(k), At(knots[next])) +
                        .012f * Vector3.DistanceSquared(At(k), At(radial[i]));
                    if (cost < score) (score, best) = (cost, k);
                }
                changed |= knots[i] != best;
                knots[i] = best;
            }
            if (!changed) break;
        }
        return knots.Take(n).Select(At).ToArray();
    }
}
