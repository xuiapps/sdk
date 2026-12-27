using System.Numerics;
using Edges = Xui.Apps.DemoApp.Pages.FaceModels.SurfaceRaster.Edges;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Returns from the skin-contact sheet around each eye to the lens seat, in mm.</summary>
internal sealed partial class LensLoft
{
    internal const int Steps = MaskLenses.Steps, Rows = 6;
    internal const float Wall = 1;
    internal const int Fillet = 8;
    internal TempleMesh Mask { get; }
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Triangle> Faces { get; } = [];
    internal List<Edges> Outlines { get; } = [];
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
        Normals = VertexNormals(plane.Normal);

        // The root is a smooth continuation of the fitted contact sheet.
        // Match its normals exactly, even though we draw two meshes.
        for (int eye = 0; eye < Returns.Count; eye++)
        {
            var loop = Mask.Openings[eye == 0 ? -1 : 1];
            int root = Returns[eye].Start.Value - Fillet * loop.Count;
            int n = loop.Count;
            for (int i = 0; i < n; i++)
                Normals[root + i] = Mask.Normals[loop[i].Rim];

            // The fan changes sampling density threefold at the join.
            // Filter shading along each ring, never across the seat.
            var ring = new Vector3[3 * n];
            for (int row = root + n; row < Seats[eye].LoftEnd;)
            {
                int count = row <= Returns[eye].Start.Value ? n : 3 * n;
                for (int i = 0; i < count; i++)
                {
                    var before = Normals[row + (i + count - 1) % count];
                    var after = Normals[row + (i + 1) % count];
                    ring[i] = Unit(before + 2 * Normals[row + i] + after, Normals[row + i]);
                }
                Array.Copy(ring, 0, Normals, row, count);
                row += count;
            }
        }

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

    private Vector3[] VertexNormals(Vector3 fallback)
    {
        var normals = new Vector3[Points.Length];
        foreach (var (a, b, c) in Faces)
        {
            var n = Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]);
            normals[a] += n;
            normals[b] += n;
            normals[c] += n;
        }
        for (int i = 0; i < normals.Length; i++)
            normals[i] = Unit(normals[i], fallback);
        return normals;
    }

    // Preserve the polygon edges across winding changes and omit
    // internal fan diagonals where the sample count changes.
    private void Tri(int side, int a, int b, int c, Edges edges = Edges.Quad)
    {
        if (side < 0)
        {
            (a, c) = (c, a);
            if ((edges & Edges.Quad) is Edges.AB or Edges.BC) edges ^= Edges.Quad;
        }
        Faces.Add(new(a, b, c));
        Outlines.Add(edges);
    }
    private void Strip(int side, int a, int b, int count, Edges edges = Edges.Quad)
    {
        for (int k = 0; k < count; k++)
        {
            int next = (k + 1) % count;
            Tri(side, a + k, a + next, b + next, edges);
            Tri(side, b + next, b + k, a + k, edges);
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
            turn[i] = Clear(plan.Profile, departure, normal[i], rim, lens.Outline, Slice(end[i]));
        }

        // A rolling blend at the opening should flow into the wall.
        // Take out isolated peaks before building the rounded seam.
        var buffer = new Vector3[n];
        for (int pass = 0; pass < 4; pass++)
        {
            for (int i = 0; i < n; i++)
            {
                var center = turn[i];
                var before = turn[(i + n - 1) % n];
                var after = turn[(i + 1) % n];
                var p = Vector3.Lerp(center, Midpoint(before, center, after), .32f);
                buffer[i] = Clear(plan.Profile, p, normal[i], rim, lens.Outline, Slice(end[i]));
            }
            (turn, buffer) = (buffer, turn);
        }

        // Leave enough length to round the joint without turning back
        // over the brow. Move along the cleared span, preserving short pads.
        for (int i = 0; i < n; i++)
        {
            float span = Vector3.Distance(turn[i], end[i]);
            float run = Math.Min(3, span * .4f) * Smooth((span - 3) / 4);
            var p = turn[i] + run * Unit(end[i] - turn[i], normal[i]);
            turn[i] = Clear(plan.Profile, p, normal[i], rim, lens.Outline, Slice(end[i]));
        }

        // Three columns per mask edge. The final row fans into every
        // measured lens sample, without moving or decimating the glass.
        int count = 3 * n;
        var surface = new Vector3[Rows + 1, count];
        var sections = new Section[count];
        for (int i = 0; i < count; i++)
        {
            int m = i / 3;
            Vector3 At(Vector3[] v) => Vector3.Lerp(v[m], v[(m + 1) % n], i % 3 / 3f);
            var target = Green(knots[m] - Width(m) * (i % 3) / 3);
            sections[i] = Slice(target);
            surface[0, i] = sections[i].Align(At(turn));
            surface[Rows, i] = target;
            for (int j = 1; j < Rows; j++)
            {
                var p = Vector3.Lerp(surface[0, i], target, j / (float)Rows);
                surface[j, i] = Clear(plan.Profile, p, At(normal), rim, lens.Outline, sections[i]);
            }
        }
        Relax(surface, sections, token);

        // Skin projection can push two adjacent rows past one another,
        // especially on a short return at the nose. Redistribute the
        // samples along their common chord, preserving the transverse lift.
        for (int i = 0; i < count; i++)
        {
            int m = i / 3;
            Vector3 At(Vector3[] v) => Vector3.Lerp(v[m], v[(m + 1) % n], i % 3 / 3f);
            var a = surface[0, i];
            var b = surface[Rows, i];
            var axis = Unit(b - a, plane.Normal);
            float step = Vector3.Distance(a, b) / Rows;
            for (int j = 1; j < Rows; j++)
            {
                var point = Clear(plan.Profile, surface[j, i], At(normal), rim, lens.Outline, sections[i]);
                float shift = Vector3.Dot(point - a, axis) - step * j;
                surface[j, i] = point - axis * (shift - Math.Clamp(shift, -.35f * step, .35f * step));
            }
        }

        // Match the direction of the departing wall on the last row
        // of the fillet, even where the brow turns sharply into the seat.
        var startHandles = new Vector3[n];
        var endHandles = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            var outwards = Unit(surface[1, 3 * i] - turn[i], normal[i]);
            float length = Vector3.Distance(root[i], turn[i]);
            startHandles[i] = root[i] + Math.Min(.30f * length, Vector3.Distance(root[i], rim[i])) *
                Unit(rim[i] - root[i], normal[i]);
            endHandles[i] = turn[i] - .35f * length * outwards;
        }

        // Smooth both handle lengths along the opening, keeping the
        // tangent directions and reducing isolated changes in curvature.
        void SmoothHandles(Vector3[] handles, Vector3[] anchors)
        {
            for (int i = 0; i < n; i++)
            {
                var direction = handles[i] - anchors[i];
                var before = handles[(i + n - 1) % n];
                var after = handles[(i + 1) % n];
                var change = Midpoint(before, handles[i], after) - handles[i];
                float shift = Vector3.Dot(change, direction) / Math.Max(.001f, direction.LengthSquared());
                buffer[i] = handles[i] + Math.Clamp(.5f * shift, -.18f, .18f) * direction;
            }
            buffer.CopyTo(handles, 0);
        }
        SmoothHandles(startHandles, root);
        SmoothHandles(endHandles, turn);

        int start = vertices.Count;
        vertices.AddRange(root);
        for (int j = 1; j <= Fillet; j++)
        {
            float t = j / (float)Fillet, u = 1 - t;
            for (int i = 0; i < n; i++)
                vertices.Add(u * u * u * root[i] + 3 * u * u * t * startHandles[i] +
                    3 * u * t * t * endHandles[i] + t * t * t * turn[i]);
            Strip(side, vertices.Count - 2 * n, vertices.Count - n, n);
        }

        int previous = start + Fillet * n;
        for (int j = 1; j < Rows; j++)
        {
            int row = vertices.Count;
            for (int i = 0; i < count; i++) vertices.Add(surface[j, i]);
            if (j == 1)
            {
                for (int i = 0; i < n; i++)
                {
                    int a = previous + i, b = previous + (i + 1) % n, c = row + 3 * i;
                    Tri(side, a, b, c + 2, Edges.AB);
                    Tri(side, a, c + 2, c + 1, Edges.BC);
                    Tri(side, a, c + 1, c, Edges.BC | Edges.CA);
                    Tri(side, b, row + (3 * i + 3) % count, c + 2);
                }
            }
            else Strip(side, previous, row, count);
            previous = row;
        }

        int seat = vertices.Count;
        Returns.Add((start + Fillet * n)..seat);
        for (int i = 0; i < Steps; i++) vertices.Add(Green(knots[0] - i));
        for (int i = 0; i < n; i++)
        for (int k = 0; k < 3; k++)
        {
            int a = 3 * i + k;
            int first = knots[0] - knots[i] + Width(i) * k / 3;
            int last = knots[0] - knots[i] + Width(i) * (k + 1) / 3;
            Tri(side, previous + a, previous + (a + 1) % count, seat + last % Steps);
            for (int v = first; v < last; v++)
                Tri(side, previous + a, seat + (v + 1) % Steps, seat + v,
                    v == first ? Edges.BC | Edges.CA : Edges.BC);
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
        Strip(side, wallStart, wallEnd, Steps, Edges.None);
        Strip(side, lipStart, lipEnd, Steps, Edges.None);
        Seats.Add(new(seat, wallStart, wallEnd, lipStart, lipEnd));
    }

    // Linear interpolation at the current arc length avoids pulling
    // short edges toward widely spaced knots at the brow.
    private static Vector3 Midpoint(Vector3 a, Vector3 p, Vector3 b)
    {
        float l = Vector3.Distance(a, p), r = Vector3.Distance(p, b);
        return Vector3.Lerp(a, b, l / Math.Max(.001f, l + r));
    }

    private static void Relax(Vector3[,] surface, Section[] sections, CancellationToken token)
    {
        int count = sections.Length;
        var limits = (Vector3[,])surface.Clone();
        for (int pass = 0; pass < 24; pass++)
        {
            token.ThrowIfCancellationRequested();
            for (int j = 1; j < Rows; j++)
            for (int i = 0; i < count; i++)
            {
                if ((i + j + pass) % 2 != 0) continue;
                var point = surface[j, i];
                var before = surface[j, (i + count - 1) % count];
                var after = surface[j, (i + 1) % count];
                var across = Midpoint(before, point, after);
                var along = (surface[j - 1, i] + surface[j + 1, i]) / 2;
                var candidate = Vector3.Lerp(point, Vector3.Lerp(along, across, .53f), .68f);
                var rest = Vector3.Lerp(surface[0, i], surface[Rows, i], j / (float)Rows);
                var fair = Vector3.Lerp(candidate, rest, .04f);
                // Diffuse the necessary skin lift into nearby rows instead
                // of letting a single sample protrude from a smooth patch.
                var lift = limits[j, i] - rest;
                float deficit = Vector3.Dot(limits[j, i] - fair, lift);
                if (deficit > 0 && lift.LengthSquared() > .001f)
                    fair += lift * (deficit / lift.LengthSquared());
                surface[j, i] = sections[i].Align(fair);
            }
        }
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
        var direction = Unit(delta, normal);
        float fold = Smooth((Vector3.Dot(direction, Unit(band, normal)) + .5f) * 2);
        var exit = Unit(normal + (1 - fold) * direction, normal);
        return edge + Math.Max(fold * Wall, span) * exit;
    }

    // A diagonal section at the inner brow can be much longer than
    // the shortest path to either boundary. Use the actual curves.
    private static float Distance(Vector3 p, Vector3[] loop, float limit)
    {
        float best = limit * limit;
        var a = loop[^1];
        foreach (var b in loop)
        {
            var d = b - a;
            float t = Math.Clamp(Vector3.Dot(p - a, d) / Math.Max(1e-8f, d.LengthSquared()), 0, 1);
            best = Math.Min(best, Vector3.DistanceSquared(p, a + t * d));
            a = b;
        }
        return MathF.Sqrt(best);
    }

    private static Vector3 Clear(SurfaceProfile face, Vector3 point, Vector3 normal, Vector3[] pink, Vector3[] green, Section section,
        float? target = null)
    {
        point = section.Align(point);
        // First recover the outside of the skin if the chord went through
        // it. Then measure in 3D, including on steep sides of the nose.
        if (face.Snap(point) is { } surface && surface.Z > point.Z)
            point = section.Align(surface);
        for (int pass = 0; pass < 8; pass++)
        {
            float gap = target ?? Math.Max(Wall, Gap(Distance(point, pink, 5), Distance(point, green, 8)));
            if (face.Closest(point, gap) is not { } nearest) break;
            var direction = Unit(point - nearest, Unit(normal, Vector3.UnitZ));
            if (Vector3.Dot(direction, normal) < 0) direction = Unit(normal, Vector3.UnitZ);
            point = section.Align(nearest + (gap + .01f) * direction);
        }
        return point;
    }
}
