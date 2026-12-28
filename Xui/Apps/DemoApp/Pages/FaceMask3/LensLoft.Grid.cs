using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

internal sealed partial class LensLoft
{
    internal readonly record struct Grid(int Start, int Rows, Vector3[] Rim)
    {
        internal int LoftStart => Start + Rim.Length;
    }
    internal List<Grid> Grids { get; } = [];

    // Negative values leave the usual graphite material and white edges.
    // The mask has only a marked edge, the loft has two marked rings.
    internal float[] MaskWeights { get; } = [];
    internal float[] LoftWeights { get; } = [];

    private const int GridRows = 4;

    internal LensLoft(TempleMesh mask, MaskFitting fitting, CancellationToken token)
    {
        var plane = fitting.Lenses.Plane;
        Mask = new(mask, mask.Points.ToArray());
        MaskWeights = new float[mask.Points.Length];
        Array.Fill(MaskWeights, -1);
        var vertices = new List<Vector3>();
        for (int eye = 0; eye < 2; eye++)
        {
            token.ThrowIfCancellationRequested();
            int side = 2 * eye - 1;
            var loop = mask.Openings[side];
            var root = loop.Select(pair => mask.Points[pair.Rim]).ToArray();
            var rim = Match(root, fitting.Rims[eye], plane, side);
            int n = root.Length;
            var surface = new Vector3[GridRows + 1, n];
            var mobility = new float[n];
            for (int i = 0; i < n; i++)
            {
                var (edge, band) = loop[i];
                var intoMask = mask.Points[band] - root[i];
                var toLens = rim[i] - root[i];
                // Measure the untreated chord. The opening and lens stay fixed.
                float weight = MaskWeights[edge] = Extrusion(intoMask, toLens);
                mobility[i] = 1 - weight;
                var first = FirstStrip(toLens / (GridRows + 1), mask.Normals[edge], weight);
                surface[0, i] = root[i] + first;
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
                float target = Math.Max(Wall, Gap(Distance(point, root, 5), Distance(point, rim, 8)));
                gaps[row, i] = row == 0 ? float.Lerp(Wall, target, mobility[i]) : target;
            }
            void Lift()
            {
                for (int row = 0; row < GridRows; row++)
                {
                    token.ThrowIfCancellationRequested();
                    for (int i = 0; i < n; i++)
                    {
                        surface[row, i] = Clear(fitting.Plan.Profile, surface[row, i],
                            mask.Normals[loop[i].Rim], root, rim, default, gaps[row, i]);
                    }
                }
            }
            Lift();
            Fair(surface, root, mobility, tangentOnly: false, token);
            Lift();

            Grids.Add(new(vertices.Count, GridRows, rim));
            vertices.AddRange(root);
            for (int row = 0; row <= GridRows; row++)
            {
                int start = vertices.Count;
                for (int i = 0; i < n; i++) vertices.Add(surface[row, i]);
                Strip(side, start - n, start, n);
            }
        }
        // The seam touches the mask by definition. Check the return from
        // the far edge of the first strip up to the fixed glass.
        ClearMask(vertices, token);
        LoftWeights = new float[vertices.Count];
        Array.Fill(LoftWeights, -1);
        Points = vertices.ToArray();
        Normals = VertexNormals(plane.Normal);
        for (int eye = 0; eye < Grids.Count; eye++)
        {
            var loop = mask.Openings[2 * eye - 1];
            for (int i = 0; i < loop.Count; i++)
            {
                int edge = loop[i].Rim, start = Grids[eye].Start + i;
                LoftWeights[start] = LoftWeights[start + loop.Count] = MaskWeights[edge];
                Mask.Normals[edge] = Normals[start] = Unit(Mask.Normals[edge] + Normals[start], Mask.Normals[edge]);
            }
        }
    }

    // A long loft edge can skim a pad even when both ends are clear.
    // Find a supporting plane on each nearby mask triangle, then lift
    // the whole return triangle to its clear side. Never move the glass.
    private void ClearMask(List<Vector3> vertices, CancellationToken token)
    {
        var p = Mask.Points;
        var bounds = Mask.Quads.Select(q =>
        {
            var (a, b, c, d) = q;
            var min = Vector3.Min(Vector3.Min(p[a], p[b]), Vector3.Min(p[c], p[d]));
            var max = Vector3.Max(Vector3.Max(p[a], p[b]), Vector3.Max(p[c], p[d]));
            return (q, min, max);
        }).ToArray();

        int first = 0;
        foreach (var grid in Grids)
        {
            int n = grid.Rim.Length, glass = grid.LoftStart + grid.Rows * n;
            first += 2 * n; // Skip the strip attached to the mask.
            int end = first + 2 * n * grid.Rows;
            for (int pass = 0; pass < 4; pass++)
            {
                bool changed = false;
                for (int f = first; f < end; f++)
                {
                    if (f % 32 == 0) token.ThrowIfCancellationRequested();
                    var (i, j, k) = Faces[f];
                    var min = Vector3.Min(vertices[i], Vector3.Min(vertices[j], vertices[k])) - new Vector3(Wall);
                    var max = Vector3.Max(vertices[i], Vector3.Max(vertices[j], vertices[k])) + new Vector3(Wall);
                    foreach (var ((a, b, c, d), low, high) in bounds)
                    {
                        if (low.X > max.X || low.Y > max.Y || low.Z > max.Z ||
                            high.X < min.X || high.Y < min.Y || high.Z < min.Z) continue;
                        ClearTriangle(p[a], p[b], p[c]);
                        ClearTriangle(p[c], p[d], p[a]);
                    }

                    void ClearTriangle(Vector3 a, Vector3 b, Vector3 c)
                    {
                        var x = vertices[i];
                        var y = vertices[j];
                        var z = vertices[k];
                        var sample = (x + y + z) / 3;
                        var normal = Unit(Vector3.Cross(b - a, c - a), Vector3.UnitZ);
                        for (int step = 0; step < 12; step++)
                        {
                            var near = SurfaceProfile.ClosestOnTriangle(sample, a, b, c);
                            var axis = Unit(sample - near, normal);
                            // The nearest point defines a support plane of the
                            // convex triangle. All three corners must clear it.
                            float gap = Math.Min(Vector3.Dot(x - near, axis),
                                Math.Min(Vector3.Dot(y - near, axis), Vector3.Dot(z - near, axis)));
                            if (gap >= Wall) return;
                            if (Vector3.DistanceSquared(sample, near) > Wall * Wall && step < 11)
                            {
                                sample = SurfaceProfile.ClosestOnTriangle(near, x, y, z);
                                continue;
                            }
                            if (Vector3.Dot(axis, normal) < 0) axis = normal;
                            LiftCorner(i);
                            LiftCorner(j);
                            LiftCorner(k);
                            return;

                            void LiftCorner(int index)
                            {
                                float delta = Wall - Vector3.Dot(vertices[index] - near, axis);
                                if (index >= glass || delta <= 0) return;
                                vertices[index] += (delta + .01f) * axis;
                                changed = true;
                            }
                        }
                    }
                }
                if (!changed) break;
            }
            first = end;
        }
    }

    // Measure the interior angle between rays leaving the shared edge.
    // A flat continuation is 180 degrees, a tight return approaches zero.
    internal static float Extrusion(Vector3 intoMask, Vector3 toLens)
    {
        float cosine = Vector3.Dot(Unit(intoMask, default), Unit(toLens, default));
        float angle = MathF.Acos(Math.Clamp(cosine, -1, 1));
        return Smooth(2 - angle * (3 / MathF.PI));
    }

    internal static Vector3 FirstStrip(Vector3 straight, Vector3 normal, float weight)
    {
        if (weight <= 0) return straight;
        var direction = Unit(Vector3.Lerp(Unit(straight, normal), normal, weight), normal);
        return direction * float.Lerp(straight.Length(), 2, weight);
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
