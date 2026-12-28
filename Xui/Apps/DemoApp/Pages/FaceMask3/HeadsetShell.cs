using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>One housing with two through openings. All construction is in head-local mm.</summary>
internal sealed class HeadsetShell
{
    internal HeadsetMesh Body { get; } = new();
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Triangle> Faces { get; } = [];
    internal List<Range> OuterWalls { get; } = [];
    internal List<Range> Covers { get; } = [];
    internal List<Range> RimSteps { get; } = [];
    internal List<Range> Bevels { get; } = [];
    internal List<Range> Channels { get; } = [];
    private readonly LensPlane plane;
    private readonly Dictionary<Vector3, float> crease = [];

    internal HeadsetShell(MaskOptics optics, ScreenGuide guide, MaskContours plan)
    {
        plane = optics.Plane;
        var skin = plan.Profile;
        var loft = optics.Loft!;
        var mask = loft.Mask;
        // The fitted patch and loft are shaded from the viewer side.
        // On the solid these are inward surfaces, so reverse their winding.
        var p = mask.Points;
        foreach (var (a, b, c, d) in mask.Quads)
        {
            Body.Triangle(p[a], p[c], p[b]);
            Body.Triangle(p[c], p[a], p[d]);
        }
        p = loft.Points;
        foreach (var (a, b, c) in loft.Faces) Body.Triangle(p[c], p[b], p[a]);

        // Share positions in the solid, split shading at the machined edges.
        var breaks = new List<int> { Body.Faces.Count };
        var rims = loft.Grids.SelectMany(g => g.Rim).Select(plane.Project).ToArray();
        var nose = mask.Points[mask.Perimeter[1][0]];
        // The nose can extend beyond the lens plane. Include measured
        // skin below the mask as well as the fitted bridge.
        var nasal = plan.Surface.Active.Select(i => plan.Surface.Nodes[i].Point)
            .Where(p => Math.Abs(plane.Project(p).X) < 26 && Depth(p) > 0).ToArray();
        var tip = nasal.Where(p => plane.Project(p).Y < 0).Select(Depth).DefaultIfEmpty(0).Max();
        var web = new Vector3[2][];
        int half = guide.Outside.Length / 2;
        for (int eye = 0; eye < 2; eye++)
        {
            int side = 2 * eye - 1;
            // Sample both sides of the ledge at the same stations. Keep
            // more segments along the fillets into the divider.
            var stations = Enumerable.Range(0, half + 1)
                .Where(i => i % 4 == 0 || ((i < 32 || i > half - 32) && i % 2 == 0)).ToArray();
            var outside = stations.Select(i => guide.Outside[(2 * half + side * i) % (2 * half)]).ToArray();
            var opening = guide.Openings[eye];
            var inner = stations.Select(i => opening[i]).ToArray();
            web[eye] = [inner[^1], ..opening.Skip(guide.WebStart + 1), inner[0]];

            // Sweep a shoulder around both lenses. The bottom center of
            // the mask can project well beyond the optical plane.
            int outerStart = Body.Faces.Count;
            var shoulder = Shoulder(outside, rims, nose, tip);
            var border = RolledEdge(mask, side, skin);
            // A 2 mm bevel at 60 degrees to the box wall (120 inside).
            // Split normals on both creases, keeping the solid welded.
            var cover = new Vector3[shoulder.Length];
            for (int i = 0; i < cover.Length; i++)
            {
                var t = i == 0 || i == cover.Length - 1 ? side * plane.Across :
                    Vector3.Normalize(shoulder[i + 1] - shoulder[i - 1]);
                if (i == cover.Length - 1) t = -t;
                var axis = Vector3.Normalize(outside[i] - shoulder[i]);
                var outward = side * Vector3.Normalize(Vector3.Cross(axis, t));
                cover[i] = shoulder[i] - MathF.Sqrt(3) * outward - axis;
            }
            // The straight ledge is 2.25 mm deep. Arch the underside up
            // to 1 mm behind the phone over the tip of the nose.
            var land = outside.Select(p => p - 2.25f * plane.Normal).ToArray();
            var arch = new Vector3[land.Length];
            for (int i = 0; i < land.Length; i++)
            {
                var mid = Vector3.Lerp(shoulder[i], land[i], .55f);
                float lift = plane.Project(mid).Y < 0 ? 1 - Smooth((Math.Abs(plane.Project(mid).X) - 5) / 8) : 0;
                arch[i] = mid + lift * (Depth(land[i]) + 1.25f - Depth(mid)) * plane.Normal;
                land[i] += lift * 1.25f * plane.Normal;
            }
            int coverStart = Body.Faces.Count;
            Cover(border, cover, shoulder, arch, side, breaks);
            Covers.Add(coverStart..Body.Faces.Count);
            breaks.Add(Body.Faces.Count);
            Strip(cover, shoulder, side);
            Bevels.Add(breaks[^1]..Body.Faces.Count);
            breaks.Add(Body.Faces.Count);
            Strip(shoulder, arch, side);
            Strip(arch, land, side);
            Strip(land, outside, side);
            OuterWalls.Add(outerStart..Body.Faces.Count);
            breaks.Add(Body.Faces.Count);
            Strip(outside, inner, side);
            breaks.Add(Body.Faces.Count);

            var rim = loft.Grids[eye].Rim;
            var front = rim.Select(v => v + MaskOptics.Thickness * plane.Normal).ToArray();
            var lip = new Vector3[rim.Length];
            for (int i = 0; i < rim.Length; i++)
            {
                var tangent = rim[(i + 1) % rim.Length] - rim[(i + rim.Length - 1) % rim.Length];
                float gap = skin.Closest(rim[i], 6) is { } hit ? Vector3.Distance(hit, rim[i]) : 6;
                lip[i] = front[i] + side * (.5f + 1.5f * Smooth((gap - 2) / 4)) *
                    Vector3.Normalize(Vector3.Cross(plane.Normal, tangent));
            }
            Strip([..rim, rim[0]], [..front, front[0]], side);
            breaks.Add(Body.Faces.Count);
            Strip([..front, front[0]], [..lip, lip[0]], side);
            breaks.Add(Body.Faces.Count);
            var aperture = inner.Concat(web[eye].Skip(1).SkipLast(1)).Reverse().ToArray();
            Channel(lip, aperture, optics.Eyes[eye].Center, side, nasal);
            Channels.Add(breaks[^1]..Body.Faces.Count);
            breaks.Add(Body.Faces.Count);
        }
        Strip(web[0], web[1], 1);
        Body.Triangle(guide.Outside[0], web[0][^1], web[1][^1]);
        Body.Triangle(guide.Outside[half], web[1][0], web[0][0]);
        breaks.Add(Body.Faces.Count);
        Body.Verify();
        // One closed, oriented surface with two through holes has Euler
        // characteristic -2. Each edge occurs in exactly two triangles.
        if (Body.Points.Count - Body.Faces.Count / 2 != -2 ||
            Body.Points.Any(p => !float.IsFinite(p.LengthSquared())))
            throw new InvalidDataException("Incomplete headset housing.");
        (Points, Normals) = Shade(breaks);
    }

    // The phone rim rests on the bed. Flip both Y and Z to preserve winding.
    internal HeadsetMesh OnBed()
    {
        var bed = new HeadsetMesh();
        var vertices = Body.Points.Select(p =>
        {
            var q = plane.Project(p);
            float height = ScreenGuide.Distance + MaskOptics.Thickness - Vector3.Dot(p - plane.Origin, plane.Normal);
            return new Vector3(q.X, -q.Y, Math.Abs(height) < .0001f ? 0 : height);
        }).ToArray();
        foreach (var (a, b, c) in Body.Faces) bed.Triangle(vertices[a], vertices[b], vertices[c]);
        bed.Verify();
        return bed;
    }

    private float Depth(Vector3 p) => Vector3.Dot(p - plane.Origin, plane.Normal);

    // Curl away from the contact patch. The ellipse spans 3 mm
    // through the wall and reaches 3 mm past the fitted edge.
    private Vector3[] RolledEdge(TempleMesh mask, int side, SurfaceProfile skin)
    {
        var ids = mask.Perimeter[side].AsEnumerable().Reverse().ToArray();
        var border = ids.Select(i => mask.Points[i]).ToArray();
        const int steps = 8;
        var rings = Enumerable.Range(0, steps).Select(_ => new Vector3[ids.Length]).ToArray();
        for (int i = 0; i < ids.Length; i++)
        {
            // Shorten the roll to a quarter circle as it reaches the bridge.
            float blend = Smooth((ids.Length - 1 - i) / 8f);
            float sweep = (.5f + .38f * blend * blend) * MathF.PI;
            var n = Vector3.Normalize(Vector3.Lerp(plane.Normal, mask.Normals[ids[i]], blend));
            var tangent = i == 0 ? side * plane.Across : i == ids.Length - 1 ? -side * plane.Across :
                border[i + 1] - border[i - 1];
            var outward = side * Vector3.Normalize(Vector3.Cross(n, tangent));
            for (int step = 1; step <= steps; step++)
            {
                var (sin, cos) = MathF.SinCos(sweep * step / steps);
                rings[step - 1][i] = border[i] + (1 - cos) * (2 - .5f * blend) * n + (2 + blend) * sin * outward;
            }

            // Leave room for the cover to span the cheek without a straight
            // chord cutting through the nose. Keep the contact edge fixed.
            if (i < ids.Length - 9) continue;
            var q = rings[^1][i];
            if (skin.Snap(q) is { } hit && hit.Z >= q.Z) q.Z = hit.Z + .1f;
            if (skin.Closest(q, 2.25f) is { } nearest)
                q = nearest + Vector3.Normalize(q - nearest) * 2.25f;
            var extra = q - rings[^1][i] + (1 - blend) * plane.Normal +
                side * 2 * blend * (1 - blend) * plane.Across;
            for (int step = 1; step <= steps; step++)
                rings[step - 1][i] += extra * Smooth(step / (float)steps);
        }
        var previous = border;
        foreach (var ring in rings)
        {
            Strip(previous, ring, side);
            previous = ring;
        }
        return previous;
    }

    // Ease both recesses into the underside before reaching the nose.
    private float Detail(Vector3 point)
    {
        var xy = plane.Project(point);
        return xy.Y >= 0 ? 1 : Smooth((Math.Abs(xy.X) - 21) / 30);
    }

    private void Cover(Vector3[] border, Vector3[] cover, Vector3[] shoulder, Vector3[] arch, int side, List<int> breaks)
    {
        var u = Stations(border);
        var v = Stations(shoulder);
        var mid = new Vector3[cover.Length];
        int k = 1;
        for (int i = 0; i < mid.Length; i++)
        {
            while (u[k] < v[i]) k++;
            var p = i == mid.Length - 1 ? border[^1] :
                Vector3.Lerp(border[k - 1], border[k], (v[i] - u[k - 1]) / (u[k] - u[k - 1]));
            float detail = Detail(shoulder[i]);
            var q = Vector3.Lerp(Vector3.Lerp(p, shoulder[i], .46f), Vector3.Lerp(p, cover[i], .5f), detail);
            var xy = plane.Project(q);
            if (xy.Y < 0 && Math.Abs(xy.X) < 26)
            {
                float lift = 1 - Smooth((Math.Abs(xy.X) - 12) / 14);
                float flare = i == mid.Length - 1 ? 0 : Smooth(Math.Abs(xy.X) / 9);
                q += lift * (2 * plane.Normal + side * 3 * flare * plane.Across);
            }
            mid[i] = q;
            if (detail >= 1) continue;

            // Replace the sharp step with two samples of a quadratic
            // turn from the underside of the cover to the screen ledge.
            var corner = shoulder[i];
            var a = Vector3.Lerp(corner, q, .3f);
            var b = Vector3.Lerp(corner, arch[i], .3f);
            Vector3 Turn(float t) => Vector3.Lerp(Vector3.Lerp(a, corner, t), Vector3.Lerp(corner, b, t), t);
            cover[i] = Vector3.Lerp(Turn(.25f), cover[i], detail);
            shoulder[i] = Vector3.Lerp(Turn(.75f), corner, detail);
            crease[cover[i]] = crease[shoulder[i]] = detail;
        }

        // Roll over the outside of the contact rim before cutting a
        // second 120 degree step. Use the fitted perimeter's own stations.
        var crest = new Vector3[border.Length];
        var inset = new Vector3[border.Length];
        k = 1;
        for (int i = 0; i < border.Length; i++)
        {
            while (v[k] < u[i]) k++;
            var target = Vector3.Lerp(mid[k - 1], mid[k], (u[i] - v[k - 1]) / (v[k] - v[k - 1]));
            if (i == border.Length - 1) target = mid[^1];
            var tangent = i == 0 ? side * plane.Across : i == border.Length - 1 ? -side * plane.Across :
                border[i + 1] - border[i - 1];
            var axis = Vector3.Normalize(target - border[i]);
            var outward = side * Vector3.Normalize(Vector3.Cross(axis, tangent));
            float length = Vector3.Distance(target, border[i]);
            float detail = Detail(border[i]) * Smooth((length - 3) / 4);
            float run = Math.Min(3, length * .35f);
            crest[i] = border[i] + run * axis + detail * 1.2f * outward;
            inset[i] = crest[i] + Math.Min(1, length * .2f) * axis - detail * MathF.Sqrt(3) * outward;
            if (detail < 1) crease[crest[i]] = crease[inset[i]] = detail;
        }
        Strip(border, crest, side);
        breaks.Add(Body.Faces.Count);
        Strip(crest, inset, side);
        RimSteps.Add(breaks[^1]..Body.Faces.Count);
        breaks.Add(Body.Faces.Count);
        Join(inset, mid, side);
        Strip(mid, cover, side);
    }

    private static float[] Stations(Vector3[] ring)
    {
        var s = new float[ring.Length];
        for (int k = 1; k < ring.Length; k++) s[k] = s[k - 1] + Vector3.Distance(ring[k], ring[k - 1]);
        for (int k = 1; k < ring.Length; k++) s[k] /= s[^1];
        return s;
    }

    private Vector3[] Shoulder(Vector3[] outside, Vector2[] rims, Vector3 nose, float tip)
    {
        float width = outside.Max(p => Math.Abs(plane.Project(p).X));
        float height = plane.Project(outside[0]).Y;
        float x = Math.Max(width + 2, rims.Max(p => Math.Abs(p.X)) + 9);
        float y = Math.Max(height + 2, rims.Max(p => Math.Abs(p.Y)) + 8);
        float peak = Math.Min(-12, plane.Project(nose).Y - 2);
        float depth = Math.Clamp(Math.Max(Depth(nose) + 7, tip + 5), 22f, 28.5f);
        return outside.Select(p =>
        {
            var v = plane.Project(p);
            float relief = v.Y < 0 ? 1 - Smooth(Math.Abs(v.X) / 22) : 0;
            float u = v.X / width;
            float setback = 24 * u * u * (.55f + .45f * u * u);
            return plane.ToHead(new(v.X * x / width, float.Lerp(v.Y * y / height, peak, relief))) +
                plane.Normal * float.Lerp(2 - setback, depth, v.Y < 0 ? 1 - Smooth((Math.Abs(v.X) - 12) / 45) : 0);
        }).ToArray();
    }

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private void Channel(Vector3[] lip, Vector3[] aperture, Vector3 center, int side, Vector3[] nasal)
    {
        // Match radial directions around this eye without resampling
        // either boundary. The last station wraps back to the first.
        float Angle(Vector3 p)
        {
            var v = plane.Project(p) - plane.Project(center);
            return MathF.Atan2(v.Y, side * v.X);
        }
        float start = Angle(lip[0]);
        float Phase(Vector3 p) => (Angle(p) - start + MathF.Tau) % MathF.Tau;
        int first = Enumerable.Range(0, aperture.Length).MinBy(i => Math.Abs(MathF.IEEERemainder(Angle(aperture[i]) - start, MathF.Tau)));
        var end = aperture.Skip(first).Concat(aperture.Take(first + 1)).ToArray();
        // Lift the inside of the channel over the central nose relief.
        // Keep the seat and the plane supporting the phone fixed.
        var startPoints = end.Select(v =>
        {
            var axis = Vector3.Normalize(v - center - Vector3.Dot(v - center, plane.Normal) * plane.Normal);
            var perp = Vector3.Cross(plane.Normal, axis);
            float best = float.PositiveInfinity;
            for (int i = 0; i < lip.Length; i++)
            {
                var a = lip[i] - center;
                var d = lip[(i + 1) % lip.Length] - lip[i];
                float t = -Vector3.Dot(perp, a) / Vector3.Dot(perp, d);
                if (t is < 0 or > 1) continue;
                float r = Vector3.Dot(axis, a + t * d);
                if (r > 0) best = Math.Min(best, r);
            }
            if (!float.IsFinite(best)) throw new InvalidDataException("Lens opening misses the gaze axis.");
            return center + axis * best + MaskOptics.Thickness * plane.Normal;
        }).ToArray();

        // Clearance from the measured nose, mask and underside of the
        // box. Work along each radial generator so the winding stays
        // ordered as the channel bows around the nose.
        var obstacles = NoseObstacles(nasal);
        const int rows = 16;
        int count = end.Length - 1;
        var pull = new float[rows + 1, count];
        for (int i = 0; i < count; i++)
        {
            if (Math.Min(Math.Abs(plane.Project(startPoints[i]).X), Math.Abs(plane.Project(end[i]).X)) > 30) continue;
            var axis = Vector3.Normalize(startPoints[i] - center - MaskOptics.Thickness * plane.Normal);
            var tangent = Vector3.Cross(plane.Normal, axis);
            float radius = Vector3.Dot(startPoints[i] - center, axis);
            float delta = Vector3.Dot(end[i] - startPoints[i], axis);
            foreach (var obstacle in obstacles)
            {
                var offset = obstacle - center;
                float transverse = Vector3.Dot(offset, tangent);
                if (Math.Abs(transverse) > 5) continue;
                float r = Vector3.Dot(offset, axis);
                if (r <= 0) continue;
                float z = Depth(obstacle) - MaskOptics.Thickness;
                for (int row = 1; row < rows; row++)
                {
                    float dz = z - row * ScreenGuide.Distance / rows;
                    float d2 = dz * dz + transverse * transverse;
                    if (d2 > 25) continue;
                    float limit = r - 4.4f + .10f * d2;
                    pull[row, i] = Math.Max(pull[row, i], radius + delta * row / rows - limit);
                }
            }
        }
        // Spread the correction through neighbouring stations without
        // ever reducing the clearance at a constrained station.
        for (int pass = 0; pass < 8; pass++)
        {
            var next = (float[,])pull.Clone();
            for (int row = 1; row < rows; row++)
            for (int i = 0; i < count; i++)
                next[row, i] = Math.Max(pull[row, i], .25f * (pull[row - 1, i] + pull[row + 1, i] +
                    pull[row, (i + 1) % count] + pull[row, (i + count - 1) % count]));
            pull = next;
        }
        Vector3[] previous = [..lip, lip[0]];
        for (int row = 1; row < rows; row++)
        {
            var ring = new Vector3[end.Length];
            for (int i = 0; i < count; i++)
            {
                var axis = Vector3.Normalize(startPoints[i] - center - MaskOptics.Thickness * plane.Normal);
                ring[i] = Vector3.Lerp(startPoints[i], end[i], row / (float)rows) - pull[row, i] * axis;
            }
            ring[^1] = ring[0];
            if (row == 1) Join(previous, ring, side, Phase);
            else Strip(previous, ring, side);
            previous = ring;
        }
        Strip(previous, end, side);
    }

    private List<Vector3> NoseObstacles(Vector3[] nasal)
    {
        var obstacles = new List<Vector3>(nasal);
        foreach (var (a, b, c) in Body.Faces[..OuterWalls[0].Start.Value].Concat(Body.Faces[OuterWalls[^1]]))
        {
            var x = Body.Points[a]; var y = Body.Points[b]; var z = Body.Points[c];
            if (Math.Max(Depth(x), Math.Max(Depth(y), Depth(z))) < 0 ||
                Math.Min(Math.Abs(plane.Project(x).X), Math.Min(Math.Abs(plane.Project(y).X), Math.Abs(plane.Project(z).X))) > 26) continue;
            int steps = (int)MathF.Ceiling(Math.Max(Vector3.Distance(x, y), Math.Max(Vector3.Distance(y, z), Vector3.Distance(x, z))));
            for (int i = 0; i <= steps; i++)
            for (int j = 0; j <= steps - i; j++)
                obstacles.Add(x + ((y - x) * i + (z - x) * j) / steps);
        }
        return obstacles;
    }

    private void Strip(Vector3[] a, Vector3[] b, int side)
    {
        for (int i = 1; i < a.Length; i++)
        {
            if (side > 0) Body.Quad(a[i - 1], b[i - 1], b[i], a[i]);
            else Body.Quad(a[i - 1], a[i], b[i], b[i - 1]);
        }
    }

    // Merge the two ordered lists of stations. Each boundary segment
    // occurs exactly once even where the rings have different resolutions.
    private void Join(Vector3[] a, Vector3[] b, int side, Func<Vector3, float>? phase = null)
    {
        float[] Progress(Vector3[] ring) => phase == null ? Stations(ring) :
            ring.Select(phase).SkipLast(1).Append(MathF.Tau).ToArray();
        var u = Progress(a);
        var v = Progress(b);
        int i = 0, j = 0;
        while (i + 1 < a.Length || j + 1 < b.Length)
        {
            var x = a[i];
            var y = b[j];
            var z = j + 1 == b.Length || i + 1 < a.Length && u[i + 1] <= v[j + 1] ? a[++i] : b[++j];
            if (side > 0) Body.Triangle(x, y, z);
            else Body.Triangle(y, x, z);
        }
    }

    private (Vector3[], Vector3[]) Shade(List<int> breaks)
    {
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var index = new Dictionary<int, int>();
        int Add(int vertex, Vector3 normal)
        {
            if (!index.TryGetValue(vertex, out int i))
            {
                index[vertex] = i = points.Count;
                points.Add(Body.Points[vertex]);
                normals.Add(default);
            }
            normals[i] += normal;
            return i;
        }
        for (int i = 1; i < breaks.Count; i++)
        {
            index.Clear();
            for (int j = breaks[i - 1]; j < breaks[i]; j++)
            {
                var (a, b, c) = Body.Faces[j];
                var p = Body.Points;
                var n = Vector3.Normalize(Vector3.Cross(p[b] - p[a], p[c] - p[a]));
                Faces.Add(new(Add(a, n), Add(b, n), Add(c, n)));
            }
        }
        // The break between shading groups must fade with the physical
        // crease, otherwise a visible seam survives on the smooth panel.
        var shared = new Dictionary<Vector3, Vector3>();
        for (int i = 0; i < points.Count; i++)
        {
            normals[i] = Vector3.Normalize(normals[i]);
            if (crease.ContainsKey(points[i]))
                shared[points[i]] = shared.GetValueOrDefault(points[i]) + normals[i];
        }
        for (int i = 0; i < points.Count; i++)
            if (crease.TryGetValue(points[i], out float strength))
                normals[i] = Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(shared[points[i]]), normals[i], strength));
        return (points.ToArray(), normals.ToArray());
    }
}
