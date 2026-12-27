using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed partial class LensLoft
{
    internal readonly record struct Grid(int Start, int Rows, Vector3[] Rim)
    {
        internal int LoftStart => Start + Rim.Length;
    }
    internal List<Grid> Grids { get; } = [];

    private const int GridRows = 4;

    internal LensLoft(TempleMesh mask, MaskFitting fitting, CancellationToken token)
    {
        var plane = fitting.Lenses.Plane;
        var contact = mask.Points.ToArray();
        var vertices = new List<Vector3>();
        for (int eye = 0; eye < 2; eye++)
        {
            token.ThrowIfCancellationRequested();
            int side = 2 * eye - 1;
            var loop = mask.Openings[side];
            var root = loop.Select(pair => mask.Points[pair.Rim]).ToArray();
            var rim = Match(root, fitting.Rims[eye], plane, side);
            int n = root.Length;
            var pad = fitting.Plan.NoseGuides.FirstOrDefault(g => g.IsPad && g.Side == side)?.Center;
            float padEnd = side * (pad?.X ?? 0) + 5;
            float run = Math.Max(1, root.Max(p => side * p.X) - padEnd);
            float Span(int i) => Math.Min(1 + 4 * Smooth((side * root[i].X - padEnd) / run),
                Math.Max(Wall, .4f * Vector3.Distance(root[i], rim[i])));
            var surface = new Vector3[GridRows + 1, n];
            var mobility = new float[n];
            for (int i = 0; i < n; i++)
            {
                var (edge, band) = loop[i];
                var intoMask = mask.Points[band] - root[i];
                float length = Span(i);
                var toLens = rim[i] - root[i];
                var direction = BandDirection(intoMask, mask.Normals[edge], toLens);
                // Protect tight returns. Ease the ring into the solve over
                // the first 20 degrees beyond a right angle.
                float cosine = Vector3.Dot(Unit(intoMask, default), Unit(toLens, default));
                mobility[i] = Smooth(-cosine / .342f);
                // Reserve the distance consumed by the final rounding. Solve
                // |travel * direction - shift| = length along the same ray.
                float reach = Math.Min(length, 1.75f * intoMask.Length());
                var shift = .25f * reach * (Unit(intoMask, default) + direction);
                float along = Vector3.Dot(direction, shift);
                float travel = along + MathF.Sqrt(length * length - (shift - along * direction).LengthSquared());
                surface[0, i] = root[i] + travel * direction;
                surface[GridRows, i] = rim[i];
                for (int row = 1; row < GridRows; row++)
                    surface[row, i] = Vector3.Lerp(surface[0, i], rim[i], row / (float)GridRows);
            }

            Fair(surface, root, mobility, tangentOnly: true, token);

            // Measure once before lifting. Recomputing the ramp on the
            // displaced mesh lets a bump increase its own clearance target.
            var gaps = new float[GridRows + 1, n];
            for (int row = 0; row < GridRows; row++)
            for (int i = 0; i < n; i++)
            {
                var point = surface[row, i];
                gaps[row, i] = Math.Max(Wall, Gap(Distance(point, root, 5), Distance(point, rim, 8)));
            }
            void Lift()
            {
                for (int row = 0; row < GridRows; row++)
                {
                    token.ThrowIfCancellationRequested();
                    for (int i = 0; i < n; i++)
                    {
                        if (row == 0 && mobility[i] == 0) continue;
                        surface[row, i] = Clear(fitting.Plan.Profile, surface[row, i],
                            mask.Normals[loop[i].Rim], root, rim, default, gaps[row, i]);
                    }
                }
            }
            Lift();
            Fair(surface, root, mobility, tangentOnly: false, token);
            Lift();

            // Sample a quadratic roundover with its control point at the
            // original seam. The mask side may span more than one quad.
            for (int i = 0; i < n; i++)
            {
                var (edge, band) = loop[i];
                var intoMask = mask.Points[band] - root[i];
                var departure = surface[0, i] - root[i];
                float width = intoMask.Length();
                float reach = Math.Min(Span(i), Math.Min(1.75f * width, departure.Length()));
                var shift = .25f * reach * (Unit(intoMask, default) + Unit(departure, default));
                contact[edge] = root[i] + shift;
                // Mask smoothing can leave the other end of the band
                // under the brow. Keep the rounded seam just off the skin.
                if (mobility[i] > 0)
                    contact[edge] = Clear(fitting.Plan.Profile, contact[edge], mask.Normals[edge],
                        root, rim, default, .15f);
                if (width < reach)
                {
                    float remaining = 1 - width / reach;
                    contact[band] += remaining * remaining * shift;
                }
            }

            Grids.Add(new(vertices.Count, GridRows, rim));
            foreach (var (edge, _) in loop) vertices.Add(contact[edge]);
            for (int row = 0; row <= GridRows; row++)
            {
                int start = vertices.Count;
                for (int i = 0; i < n; i++) vertices.Add(surface[row, i]);
                Strip(side, start - n, start, n);
            }
        }
        Mask = new(mask, contact);
        Points = vertices.ToArray();
        Normals = VertexNormals(plane.Normal);
        for (int eye = 0; eye < Grids.Count; eye++)
        {
            var loop = mask.Openings[2 * eye - 1];
            for (int i = 0; i < loop.Count; i++)
            {
                int edge = loop[i].Rim, start = Grids[eye].Start + i;
                Mask.Normals[edge] = Normals[start] = Unit(Mask.Normals[edge] + Normals[start], Mask.Normals[edge]);
            }
        }
    }

    // Opposite rays form a straight continuation. At a right angle
    // or tighter, leave the skin along its normal before turning.
    internal static Vector3 BandDirection(Vector3 intoMask, Vector3 normal, Vector3 toLens)
    {
        var towardLens = Unit(toLens, normal);
        float fold = Smooth(1 + Vector3.Dot(Unit(intoMask, normal), towardLens));
        return Unit(Vector3.Lerp(towardLens, normal, fold), normal);
    }

    // The mask and lens bound the grid. Row zero lies on the shared
    // edge between the transition band and the first loft quad.
    private static void Fair(Vector3[,] surface, Vector3[] root, float[] mobility,
        bool tangentOnly, CancellationToken token)
    {
        int n = surface.GetLength(1);
        var buffer = (Vector3[,])surface.Clone();
        for (int pass = 0; pass < 6; pass++)
        {
            token.ThrowIfCancellationRequested();
            for (int row = 0; row < GridRows; row++)
            for (int i = 0; i < n; i++)
            {
                var p = surface[row, i];
                var a = surface[row, (i + n - 1) % n];
                var b = surface[row, (i + 1) % n];
                var c = row == 0 ? root[i] : surface[row - 1, i];
                var d = surface[row + 1, i];
                var across = tangentOnly ? (a + b) * .5f : Midpoint(a, p, b);
                // The band can be narrower than a loft row. Preserve
                // that spacing instead of dragging it halfway to row one.
                var along = row == 0 ? Midpoint(c, p, d) : (c + d) * .5f;
                var delta = (across + along) * .5f - p;
                if (tangentOnly)
                {
                    var normal = Unit(Vector3.Cross(b - a, d - c), default);
                    delta -= normal * Vector3.Dot(delta, normal);
                }
                buffer[row, i] = p + .4f * (row == 0 ? mobility[i] : 1) * delta;
            }
            Array.Copy(buffer, surface, buffer.Length);
        }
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
