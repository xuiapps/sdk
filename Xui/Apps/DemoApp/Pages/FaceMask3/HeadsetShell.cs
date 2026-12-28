using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Welded housing with two through openings, in head-local mm.</summary>
internal sealed class HeadsetShell
{
    internal HeadsetMesh Body { get; } = new();
    internal Vector3[] Points { get; }
    internal Vector3[] Normals { get; }
    internal List<Triangle> Faces { get; } = [];
    internal List<Range> Rolls { get; } = [];
    internal List<Range> Bevels { get; } = [];
    private readonly LensPlane plane;
    private readonly Dictionary<Vector3, float> crease = [];

    internal HeadsetShell(MaskOptics optics, ScreenGuide guide, MaskContours plan, NoseCover patch)
    {
        plane = optics.Plane;
        var skin = plan.Profile;
        var loft = optics.Loft!;
        var mask = loft.Mask;
        // These inward surfaces share the housing mesh for geometry checks.
        // The viewer draws them separately with their own wireframes.
        var p = mask.Points;
        foreach (var (a, b, c, d) in mask.Quads)
        {
            Body.Triangle(p[a], p[c], p[b]);
            Body.Triangle(p[c], p[a], p[d]);
        }
        patch = patch.ForDisplay(mask, plane, guide.Distance);
        p = patch.Points;
        foreach (var (a, b, c) in patch.Faces) Body.Triangle(p[c], p[b], p[a]);
        p = loft.Points;
        foreach (var (a, b, c) in loft.Faces) Body.Triangle(p[c], p[b], p[a]);

        // Share positions in the solid, split shading at the machined edges.
        var breaks = new List<int> { Body.Faces.Count };
        var rims = loft.Grids.SelectMany(g => g.Rim).Select(plane.Project).ToArray();
        // Match the side panels to the cheek stations. From here on each
        // column of the nose patch gets a matching station on the display.
        float cut = mask.Perimeter.Values.Max(ids =>
            Math.Abs(plane.Project(mask.Points[ids[MaskBands.CheekRow]]).X));
        var web = new Vector3[2][];
        int half = guide.Outside.Length / 2;
        var foot = guide.Outside[half] + 10 * plane.Up;
        for (int eye = 0; eye < 2; eye++)
        {
            int side = 2 * eye - 1;
            Vector3 At(int i) => guide.Outside[(2 * half + side * i) % (2 * half)];
            float X(int i) => side * plane.Project(At(i)).X;
            var outside = Enumerable.Range(0, half + 1)
                .Where(i => i % 4 == 0)
                .Select(At)
                .TakeWhile(point => plane.Project(point).Y >= 0 || Math.Abs(plane.Project(point).X) >= cut)
                .ToArray();
            var shoulder = Shoulder(outside, rims);
            // A 2 mm bevel at 60 degrees to the box wall (120 inside).
            // Split normals on both creases, keeping the solid welded.
            var cover = new Vector3[shoulder.Length];
            for (int i = 0; i < cover.Length; i++)
            {
                var t = i == 0 ? side * plane.Across :
                    Vector3.Normalize(shoulder[Math.Min(i + 1, shoulder.Length - 1)] - shoulder[i - 1]);
                var axis = Vector3.Normalize(outside[i] - shoulder[i]);
                var outward = side * Vector3.Normalize(Vector3.Cross(axis, t));
                cover[i] = shoulder[i] - MathF.Sqrt(3) * outward - axis;
            }
            var start = Body.Faces.Count;
            var hem = patch.Columns[side].Reverse().Select(col => patch.Points[col[^1]]).ToArray();
            // Match the projected X of the hem, including an off-center tip.
            // Uniform spacing here can fold a steep nose flank over itself.
            var bottom = new Vector3[hem.Length];
            bottom[0] = outside[^1];
            float limit = side * plane.Project(bottom[0]).X;
            float center = plane.Project(hem[^1]).X;
            if (limit - side * center < .1f * (hem.Length - 1))
                throw new InvalidDataException("Nose extends beyond the cheek stations.");
            int index = half / 2;
            for (int j = 1; j < hem.Length; j++)
            {
                // Leave room for the remaining columns even on a steep flank.
                limit = Math.Clamp(side * plane.Project(hem[j]).X,
                    side * center + .1f * (hem.Length - 1 - j), limit - .1f);
                if (limit <= 0 || j == hem.Length - 1)
                {
                    bottom[j] = guide.Outside[half] + plane.Across * (side * limit);
                    continue;
                }
                // Follow the curved corner too on a narrower display.
                while (index < half - 1 && X(index + 1) > limit) index++;
                bottom[j] = Vector3.Lerp(At(index), At(index + 1), (X(index) - limit) / (X(index) - X(index + 1)));
            }
            var border = RolledEdge(mask, side, cover, outside, hem, bottom);
            Rolls.Add(start..Body.Faces.Count);
            breaks.Add(Body.Faces.Count);
            Cover(border, cover, shoulder, outside, side, hem, bottom, breaks);

            // Join the flat screen land to the same hem stations used by
            // the underside. The inner fillets have their own sampling.
            var opening = guide.Openings[eye];
            var inner = Enumerable.Range(0, half / 4 + 1).Select(i => opening[4 * i]).ToArray();
            web[eye] = [inner[^1], ..opening.Skip(guide.WebStart + 1), inner[0]];
            Strip(outside, inner[..outside.Length], side);
            // Fan the steep end of the fillet into the foot of the divider.
            // Arc length alone can reverse a triangle on an uneven hem.
            float AlongFrame(Vector3 v) => Vector3.Dot(v - guide.Outside[half], .6f * plane.Up - side * plane.Across);
            Join([..bottom, foot], inner[(outside.Length - 1)..], side, AlongFrame);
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
            Channel(lip, aperture, optics.Eyes[eye].Center, side, patch, guide.Distance);
            breaks.Add(Body.Faces.Count);
        }
        Strip(web[0], web[1], 1);
        Body.Triangle(guide.Outside[0], web[0][^1], web[1][^1]);
        Body.Triangle(foot, web[1][0], web[0][0]);
        breaks.Add(Body.Faces.Count);
        Body.Verify();
        if (Body.Points.Count - Body.Faces.Count / 2 != -2)
            throw new InvalidDataException("Incomplete headset housing.");
        (Points, Normals) = Shade(breaks);
    }

    // Curl away from the contact patch. The ellipse spans 3 mm
    // through the wall and reaches 3 mm past the fitted edge.
    private Vector3[] RolledEdge(TempleMesh mask, int side, Vector3[] wall,
        Vector3[] outside, Vector3[] hem, Vector3[] bottom)
    {
        var ids = mask.Perimeter[side].Skip(MaskBands.CheekRow).Reverse().ToArray();
        var border = ids.Select(i => mask.Points[i]).ToArray();
        var u = Stations(border);
        var v = Stations(wall);
        int k = 1;
        const int steps = 12;
        var rings = Enumerable.Range(0, steps).Select(_ => new Vector3[ids.Length + hem.Length - 1]).ToArray();
        for (int i = 0; i < ids.Length; i++)
        {
            var n = mask.Normals[ids[i]];
            var tangent = i == 0 ? side * plane.Across :
                border[Math.Min(i + 1, ids.Length - 1)] - border[i - 1];
            var outward = side * Vector3.Normalize(Vector3.Cross(n, tangent));
            // Intersect the cover line through the ellipse center in the
            // normal section. Scaling by the radii makes this a unit circle.
            while (v[k] < u[i]) k++;
            float fraction = (u[i] - v[k - 1]) / (v[k] - v[k - 1]);
            var target = Vector3.Lerp(wall[k - 1], wall[k], fraction);
            var screen = i == ids.Length - 1 ? bottom[0] : Vector3.Lerp(outside[k - 1], outside[k], fraction);
            float detail = i == ids.Length - 1 ? 0 : Detail(screen);
            const float a = 3, b = 1.5f;
            var direction = target - (border[i] + b * n);
            float turn = MathF.Atan2(Math.Max(0, Vector3.Dot(direction, n)) / b,
                Vector3.Dot(direction, outward) / a);
            float sweep = MathF.PI / 2 + turn;
            for (int step = 1; step <= steps; step++)
            {
                var (sin, cos) = MathF.SinCos(sweep * step / steps);
                var rolled = border[i] + (1 - cos) * b * n + a * sin * outward;
                rings[step - 1][i] = Vector3.Lerp(Underside(border[i], screen, .08f * step / steps), rolled, detail);
            }
            if (detail < 1) crease[rings[^1][i]] = detail;
        }
        for (int j = 1; j < hem.Length; j++)
        for (int step = 1; step <= steps; step++)
            rings[step - 1][ids.Length - 1 + j] = Underside(hem[j], bottom[j], .08f * step / steps);
        foreach (var point in rings[^1].Skip(ids.Length)) crease[point] = 0;
        Vector3[] previous = [..border, ..hem.Skip(1)];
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
        return xy.Y >= 0 ? 1 : Smooth((Math.Abs(xy.X) - 37) / 24);
    }

    // Carry the cheek ridge forward alongside the hem. A fixed fraction
    // of the remaining depth brings it closer as the tip reaches the screen.
    // Leave the patch downwards and level off at the display edge.
    private Vector3 Underside(Vector3 hem, Vector3 screen, float t)
    {
        var span = screen - hem;
        var reach = Math.Max(0, Vector3.Dot(span, plane.Normal));
        var drop = Math.Min(3, reach * .24f);
        var end = screen - .32f * reach * plane.Normal;
        return new MaskTrim.Cubic(hem, hem - drop * plane.Up + .1f * span, end, screen).Split(t).Left.D;
    }

    private void Cover(Vector3[] border, Vector3[] cover, Vector3[] shoulder, Vector3[] outside,
        int side, Vector3[] hem, Vector3[] bottom, List<int> breaks)
    {
        int count = border.Length - hem.Length + 1;
        var u = Stations(border[..count]);
        var v = Stations(shoulder);
        int corner = cover.Length - 1;
        var mid = new Vector3[corner + hem.Length];
        var starts = new Vector3[mid.Length];
        var detail = new float[mid.Length];
        Array.Resize(ref cover, mid.Length);
        Array.Resize(ref shoulder, mid.Length);
        outside = [..outside, ..bottom.Skip(1)];
        int k = 1;
        for (int i = 0; i < mid.Length; i++)
        {
            if (i < corner)
            {
                while (u[k] < v[i]) k++;
                starts[i] = Vector3.Lerp(border[k - 1], border[k], (v[i] - u[k - 1]) / (u[k] - u[k - 1]));
                detail[i] = Detail(outside[i]);
            }
            else starts[i] = hem[i - corner];

            // Fade both hard corners into the same section as the roll.
            var start = starts[i];
            float d = detail[i];
            mid[i] = Vector3.Lerp(Underside(start, outside[i], .15f), Vector3.Lerp(start, cover[i], .5f), d);
            cover[i] = Vector3.Lerp(Underside(start, outside[i], .23f), cover[i], d);
            shoulder[i] = Vector3.Lerp(Underside(start, outside[i], .32f), shoulder[i], d);
            if (d < 1) crease[cover[i]] = crease[shoulder[i]] = d;
        }

        Join(border[..count], mid[..(corner + 1)], side);
        Strip(border[(count - 1)..], mid[corner..], side);
        Strip(mid, cover, side);
        breaks.Add(Body.Faces.Count);
        Strip(cover, shoulder, side);
        Bevels.Add(breaks[^1]..Body.Faces.Count);
        breaks.Add(Body.Faces.Count);
        var previous = shoulder;
        foreach (float t in new[] { .52f, .76f })
        {
            var next = new Vector3[mid.Length];
            for (int i = 0; i < next.Length; i++)
            {
                var straight = Vector3.Lerp(shoulder[i], outside[i], (t - .32f) / .68f);
                next[i] = Vector3.Lerp(Underside(starts[i], outside[i], t), straight, detail[i]);
            }
            Strip(previous, next, side);
            previous = next;
        }
        Strip(previous, outside, side);
        breaks.Add(Body.Faces.Count);
    }

    private static float[] Stations(Vector3[] ring)
    {
        var s = new float[ring.Length];
        for (int k = 1; k < ring.Length; k++) s[k] = s[k - 1] + Vector3.Distance(ring[k], ring[k - 1]);
        for (int k = 1; k < ring.Length; k++) s[k] /= s[^1];
        return s;
    }

    private Vector3[] Shoulder(Vector3[] outside, Vector2[] rims)
    {
        float width = outside.Max(p => Math.Abs(plane.Project(p).X));
        float height = plane.Project(outside[0]).Y;
        float x = Math.Max(width + 2, rims.Max(p => Math.Abs(p.X)) + 9);
        float y = Math.Max(height + 2, rims.Max(p => Math.Abs(p.Y)) + 8);
        return outside.Select(p =>
        {
            var v = plane.Project(p);
            float u = v.X / width;
            float setback = 24 * u * u * (.55f + .45f * u * u);
            // Lift the recessed crown away from the top of the fitted
            // mask. Fade the extra room before the temple and underside.
            float crown = Smooth(v.Y / height) * (1 - Smooth(Math.Abs(u)));
            return plane.ToHead(new(v.X * x / width, v.Y * y / height + 3 * crown))
                + plane.Normal * (2 - setback + 4 * crown);
        }).ToArray();
    }

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private void Channel(Vector3[] lip, Vector3[] aperture, Vector3 center, int side, NoseCover patch, int distance)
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
        int first = Enumerable.Range(0, aperture.Length).MinBy(i => Phase(aperture[i]));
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
        var obstacles = NoseObstacles(patch);
        int rows = distance - (int)MaskOptics.Thickness;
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
                for (int row = Math.Max(1, (int)z - 4); row <= Math.Min(rows - 1, (int)z + 5); row++)
                {
                    float dz = z - row;
                    float d2 = dz * dz + transverse * transverse;
                    if (d2 > 25) continue;
                    float limit = r - 3 + .12f * d2;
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


    // Sample the fitted cover including the continuation below the tip.
    // The channel is allowed to narrow, never to move the contact patch.
    private static List<Vector3> NoseObstacles(NoseCover patch)
    {
        var obstacles = new List<Vector3>();
        foreach (var (a, b, c) in patch.Faces)
        {
            var x = patch.Points[a]; var y = patch.Points[b]; var z = patch.Points[c];
            int steps = Math.Max(1, (int)MathF.Ceiling(Math.Max(Vector3.Distance(x, y),
                Math.Max(Vector3.Distance(y, z), Vector3.Distance(x, z)))));
            for (int i = 0; i <= steps; i++)
            for (int j = 0; j <= steps - i; j++)
                obstacles.Add(x + ((y - x) * i + (z - x) * j) / steps);
        }
        return obstacles;
    }

    private float Depth(Vector3 p) => Vector3.Dot(p - plane.Origin, plane.Normal);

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
            ring[0] == ring[^1] ? ring.Select(phase).SkipLast(1).Append(MathF.Tau).ToArray() : ring.Select(phase).ToArray();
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
