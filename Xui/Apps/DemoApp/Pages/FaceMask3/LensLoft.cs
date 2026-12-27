using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Returns from the skin-contact sheet around each eye to the lens seat, in mm.</summary>
internal sealed class LensLoft
{
    internal const int Steps = MaskLenses.Steps, Rows = 6;
    internal const float Wall = 1;
    internal TempleMesh Mask { get; }
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Triangle> Faces { get; } = [];
    internal readonly record struct Seat(int LoftEnd, int WallStart, int WallEnd, int LipStart, int LipEnd);
    internal List<Seat> Seats { get; } = [];
    internal List<Range> Returns { get; } = [];

    internal LensLoft(TempleMesh mask, MaskContours plan, LensPlane plane, MaskLenses.Lens[] lenses,
        CancellationToken token)
    {
        var contact = mask.Points.ToArray();
        var vertices = new List<Vector3>();
        for (int eye = 0; eye < 2; eye++)
            Connect(mask, contact, plan, plane, lenses[eye], eye == 0 ? -1 : 1, vertices, token);
        Mask = new(mask, contact);
        Reinforce(vertices, token);
        Points = vertices.ToArray();
        Normals = new Vector3[Points.Length];
        foreach (var (a, b, c) in Faces)
        {
            var n = Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]);
            Normals[a] += n;
            Normals[b] += n;
            Normals[c] += n;
        }
        for (int i = 0; i < Normals.Length; i++)
            Normals[i] = Unit(Normals[i], plane.Normal);

        // Each generator of the extrusion has one outward normal from
        // back to front. The retaining lip lies in a single plane.
        foreach (var seat in Seats)
        for (int i = 0; i < Steps; i++)
        {
            var outward = Points[seat.LipStart + i] - Points[seat.LipEnd + i];
            Normals[seat.WallStart + i] = Normals[seat.WallEnd + i] = Unit(outward, Normals[seat.WallStart + i]);
            Normals[seat.LipStart + i] = Normals[seat.LipEnd + i] = plane.Normal;
        }
    }

    private static Vector3 Unit(Vector3 v, Vector3 fallback) =>
        v.LengthSquared() < 1e-10f ? fallback : Vector3.Normalize(v);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static float Gap(float pink, float green) => Math.Min(5, Math.Min(pink, Wall + .5f * green));

    // A radial section contains the gaze axis and the point on the
    // finished glass. Fade the constraint only on the nasal side.
    private static float Nasal(Vector3 radial, LensPlane plane, int side) =>
        Smooth((-side * Vector3.Dot(Unit(radial, plane.Up), plane.Across) - .18f) / .52f);

    private readonly record struct Section(Vector3 Center, Vector3 Normal, float Weight)
    {
        internal Vector3 Align(Vector3 p) => p - Normal * (Weight * Vector3.Dot(p - Center, Normal));
    }

    // The mask runs cheek -> temple -> brow. Lens angles run the opposite
    // way. Unwrap from the temple and reserve a span for every mask edge,
    // even when a nose pad doubles back in the projection.
    private static int[] Correspondence(Vector3[] rim, MaskLenses.Lens lens, LensPlane plane, int side)
    {
        int n = rim.Length;
        var knots = new int[n + 1];
        for (int i = 0; i < n; i++)
        {
            var d = rim[i] - lens.Center;
            float angle = MathF.Atan2(side * Vector3.Dot(d, plane.Across), Vector3.Dot(d, plane.Up));
            float target = Steps * angle / MathF.Tau;
            float expected = Steps * (.25f + (MaskBands.TempleRow - i) / (float)n);
            target += Steps * MathF.Round((expected - target) / Steps);
            int radial = (int)MathF.Round(target);
            knots[i] = radial;
            float nasal = Nasal(d - plane.Normal * Vector3.Dot(d, plane.Normal), plane, side);
            if (nasal == 0) continue;

            // Prefer a nearby rim point at the bridge. Penalize sliding
            // along the rim to avoid a sudden switch across the nose dip.
            Vector3 At(int k) => lens.Outline[(k % Steps + Steps) % Steps];
            float best = nasal * Vector3.DistanceSquared(rim[i], At(radial));
            for (int k = radial - Steps / 24; k <= radial + Steps / 24; k++)
            {
                float cost = nasal * Vector3.DistanceSquared(rim[i], At(k)) +
                    (1.25f - nasal) * Vector3.DistanceSquared(At(radial), At(k));
                if (cost < best)
                {
                    best = cost;
                    knots[i] = k;
                }
            }
        }
        knots[n] = knots[0] - Steps;
        for (int i = 1; i < n; i++)
            knots[i] = Math.Clamp(knots[i], knots[n] + 3 * (n - i), knots[i - 1] - 3);
        return knots;
    }

    private void Connect(TempleMesh mask, Vector3[] contact, MaskContours plan, LensPlane plane,
        MaskLenses.Lens lens, int side, List<Vector3> vertices, CancellationToken token)
    {
        var opening = mask.Openings[side];
        var rim = opening.Select(pair => mask.Points[pair.Rim]).ToArray();
        int n = rim.Length;
        var knots = Correspondence(rim, lens, plane, side);
        var pad = plan.NoseGuides.FirstOrDefault(g => g.IsPad && g.Side == side)?.Center;
        var root = new Vector3[n];
        var turn = new Vector3[n];
        var normal = new Vector3[n];
        var end = new Vector3[n];

        Section Slice(Vector3 target)
        {
            var radial = target - lens.Center;
            return new(lens.Center, Unit(Vector3.Cross(plane.Normal, radial), plane.Up),
                1 - Nasal(radial, plane, side));
        }

        int Width(int i) => knots[i] - knots[i + 1];
        Vector3 Green(int index) => lens.Outline[(index % Steps + Steps) % Steps];

        for (int i = 0; i < n; i++)
        {
            var (edge, band) = opening[i];
            var intoBand = mask.Points[band] - rim[i];
            normal[i] = mask.Normals[edge];
            end[i] = Green(knots[i]);
            float span = pad is { } p ? 1 + 1.5f * Smooth((Vector3.Distance(p, rim[i]) - 5) / 10) : 2.5f;
            float radius = Math.Min(span, Math.Min(.8f * intoBand.Length(), .45f * Vector3.Distance(rim[i], end[i])));
            root[i] = contact[edge] = rim[i] + radius * Unit(intoBand, normal[i]);
            var departure = Departure(rim[i], intoBand, normal[i], end[i], radius);
            turn[i] = Clear(plan.Profile, departure, normal[i], rim[i], end[i], Slice(end[i]));
        }

        var grid = Relax(turn, end, token);

        // Keep the seat fixed, and round from inside the first mask band
        // through the original purple edge to the departing wall.
        void Tri(int a, int b, int c) => Faces.Add(side > 0 ? new(a, b, c) : new(a, c, b));
        void Strip(int a, int b, int count)
        {
            for (int k = 0; k < count; k++)
            {
                int next = (k + 1) % count;
                Tri(a + k, a + next, b + next);
                Tri(b + next, b + k, a + k);
            }
        }

        int start = vertices.Count;
        vertices.AddRange(root);
        for (int j = 1; j <= 4; j++)
        {
            float t = j / 4f;
            for (int i = 0; i < n; i++)
                vertices.Add(Vector3.Lerp(Vector3.Lerp(root[i], rim[i], t), Vector3.Lerp(rim[i], turn[i], t), t));
            Strip(vertices.Count - 2 * n, vertices.Count - n, n);
        }

        // Three columns per mask edge. The final row fans into every
        // measured lens sample, without moving or decimating the glass.
        int count = 3 * n;
        int previous = start + 4 * n;
        for (int j = 1; j < Rows; j++)
        {
            token.ThrowIfCancellationRequested();
            int row = vertices.Count;
            for (int i = 0; i < n; i++)
            for (int k = 0; k < 3; k++)
            {
                int next = (i + 1) % n;
                float t = k / 3f;
                Vector3 At(Vector3[] a) => Vector3.Lerp(a[i], a[next], t);
                var target = Green(knots[i] - Width(i) * k / 3);
                var p = Vector3.Lerp(grid[j, i], grid[j, next], t) + (target - At(end)) * (j / (float)Rows);
                vertices.Add(Clear(plan.Profile, p, At(normal), At(rim), target, Slice(target)));
            }
            if (j == 1)
            {
                for (int i = 0; i < n; i++)
                {
                    int a = previous + i, b = previous + (i + 1) % n, c = row + 3 * i;
                    Tri(a, b, c + 2);
                    Tri(a, c + 2, c + 1);
                    Tri(a, c + 1, c);
                    Tri(b, row + (3 * i + 3) % count, c + 2);
                }
            }
            else Strip(previous, row, count);
            previous = row;
        }

        // Skin projection can push two adjacent rows past one another,
        // especially on a short return at the nose. Redistribute the
        // samples along their common chord, preserving the transverse lift.
        int firstRow = start + 5 * n;
        for (int i = 0; i < count; i++)
        {
            int m = i / 3;
            var a = Vector3.Lerp(turn[m], turn[(m + 1) % n], i % 3 / 3f);
            var b = Green(knots[m] - Width(m) * (i % 3) / 3);
            a = Slice(b).Align(a);
            var axis = Unit(b - a, plane.Normal);
            float step = Vector3.Distance(a, b) / Rows;
            for (int j = 1; j < Rows; j++)
            {
                int index = firstRow + (j - 1) * count + i;
                var point = vertices[index];
                float shift = Vector3.Dot(point - a, axis) - step * j;
                vertices[index] -= axis * (shift - Math.Clamp(shift, -.35f * step, .35f * step));
            }
        }

        int seat = vertices.Count;
        Returns.Add((start + 4 * n)..seat);
        for (int i = 0; i < Steps; i++) vertices.Add(Green(knots[0] - i));
        for (int i = 0; i < n; i++)
        for (int k = 0; k < 3; k++)
        {
            int a = 3 * i + k;
            int first = knots[0] - knots[i] + Width(i) * k / 3;
            int last = knots[0] - knots[i] + Width(i) * (k + 1) / 3;
            Tri(previous + a, previous + (a + 1) % count, seat + last % Steps);
            for (int v = first; v < last; v++)
                Tri(previous + a, seat + (v + 1) % Steps, seat + v);
        }

        // Coincident rings share positions only. Separate indices stop
        // normal averaging at both hard corners of the lens seat.
        int wallStart = vertices.Count;
        for (int i = 0; i < Steps; i++) vertices.Add(vertices[seat + i]);
        int wallEnd = vertices.Count;
        var depth = MaskOptics.Thickness * plane.Normal;
        var inset = new float[Steps];
        for (int i = 0; i < Steps; i++)
        {
            if (i % 32 == 0) token.ThrowIfCancellationRequested();
            var point = vertices[seat + i];
            vertices.Add(point + depth);
            float distance = plan.Profile.Closest(point, 6) is { } near ? Vector3.Distance(near, point) : 6;
            inset[i] = .5f + 1.5f * Smooth((distance - 2) / 4);
        }
        int lipStart = vertices.Count;
        for (int i = 0; i < Steps; i++) vertices.Add(vertices[wallEnd + i]);
        int lipEnd = vertices.Count;
        for (int i = 0; i < Steps; i++)
        {
            // Offset in the lens plane perpendicular to the local rim.
            float shrink = 0;
            for (int j = -6; j <= 6; j++) shrink += inset[(i + j + Steps) % Steps] * (7 - Math.Abs(j)) / 49;
            var tangent = vertices[seat + (i + 1) % Steps] - vertices[seat + (i + Steps - 1) % Steps];
            var inward = side * Unit(Vector3.Cross(plane.Normal, tangent), Vector3.Zero);
            vertices.Add(vertices[seat + i] + depth + shrink * inward);
        }
        Strip(wallStart, wallEnd, Steps);
        Strip(lipStart, lipEnd, Steps);
        Seats.Add(new(seat, wallStart, wallEnd, lipStart, lipEnd));
    }

    // Keep both boundaries fixed. Bound travel from the ruled surface
    // so the long temple section cannot collapse a short brow section.
    private static Vector3[,] Relax(Vector3[] turn, Vector3[] end, CancellationToken token)
    {
        int n = turn.Length;
        var grid = new Vector3[Rows + 1, n];
        for (int i = 0; i < n; i++)
        for (int j = 0; j <= Rows; j++)
            grid[j, i] = Vector3.Lerp(turn[i], end[i], (float)j / Rows);

        for (int pass = 0; pass < 12; pass++)
        {
            token.ThrowIfCancellationRequested();
            for (int j = 1; j < Rows; j++)
            for (int i = 0; i < n; i++)
            {
                if ((i + j + pass) % 2 != 0) continue;
                var across = (grid[j, (i + n - 1) % n] + grid[j, (i + 1) % n]) / 2;
                var along = (grid[j - 1, i] + grid[j + 1, i]) / 2;
                var p = Vector3.Lerp(grid[j, i], Vector3.Lerp(along, across, .18f), .55f);
                var rest = Vector3.Lerp(turn[i], end[i], (float)j / Rows);
                grid[j, i] = rest + (p - rest) / Math.Max(1, Vector3.Distance(p, rest) / 1.5f);
            }
        }
        return grid;
    }

    // A turn over a nose pad has material between the fitted contact
    // sheet and the returning loft. Check that sheet independently of
    // the scan, since smoothing can lift it away from the skin.
    private void Reinforce(List<Vector3> vertices, CancellationToken token)
    {
        var p = Mask.Points;
        var bounds = Mask.Quads.Select(q =>
        {
            var (a, b, c, d) = q;
            var min = Vector3.Min(Vector3.Min(p[a], p[b]), Vector3.Min(p[c], p[d]));
            var max = Vector3.Max(Vector3.Max(p[a], p[b]), Vector3.Max(p[c], p[d]));
            return (q, min, max);
        }).ToArray();
        foreach (var span in Returns)
        for (int i = span.Start.Value; i < span.End.Value; i++)
        {
            if (i % 64 == 0) token.ThrowIfCancellationRequested();
            var point = vertices[i];
            for (int pass = 0; pass < 3; pass++)
            {
                var before = point;
                foreach (var ((a, b, c, d), min, max) in bounds)
                {
                    if (Vector3.DistanceSquared(point, Vector3.Clamp(point, min, max)) >= Wall * Wall) continue;
                    Offset(a, b, c);
                    Offset(c, d, a);
                }
                if (before == point) break;
            }
            vertices[i] = point;

            void Offset(int a, int b, int c)
            {
                var near = SurfaceProfile.ClosestOnTriangle(point, p[a], p[b], p[c]);
                if (Vector3.DistanceSquared(point, near) >= Wall * Wall) return;
                var normal = Unit(Vector3.Cross(p[b] - p[a], p[c] - p[a]), Mask.Normals[a]);
                var lift = Unit(point - near, normal);
                point = near + (Wall + .01f) * (Vector3.Dot(lift, normal) < 0 ? normal : lift);
            }
        }
    }

    // When the wall turns back over the contact band, lift the return
    // before sweeping it toward the lens. Avoid a knife-edge at a pad.
    internal static Vector3 Departure(Vector3 edge, Vector3 band, Vector3 normal, Vector3 lens, float span)
    {
        var delta = lens - edge;
        if (Vector3.Dot(delta, band) > 0)
            return edge + Math.Max(Wall, span) * normal;
        return edge + span * Unit(normal + Unit(delta, normal), normal);
    }

    private static Vector3 Clear(SurfaceProfile face, Vector3 point, Vector3 normal, Vector3 pink, Vector3 green, Section section)
    {
        point = section.Align(point);
        // First recover the outside of the skin if the chord went through
        // it. Then measure in 3D, including on steep sides of the nose.
        if (face.Snap(point) is { } surface && surface.Z > point.Z)
            point = section.Align(surface);
        for (int pass = 0; pass < 8; pass++)
        {
            float gap = Gap(Vector3.Distance(point, pink), Vector3.Distance(point, green));
            if (face.Closest(point, gap) is not { } nearest) break;
            var direction = Unit(point - nearest, Unit(normal, Vector3.UnitZ));
            if (Vector3.Dot(direction, normal) < 0) direction = Unit(normal, Vector3.UnitZ);
            point = section.Align(nearest + (gap + .01f) * direction);
        }
        return point;
    }
}
