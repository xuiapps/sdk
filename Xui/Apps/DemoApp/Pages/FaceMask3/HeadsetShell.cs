using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using static Xui.Apps.DemoApp.Pages.FaceModels.HeadSurface;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Open housing for inspection, in head-local mm. The screen and both lens beds are uncapped.</summary>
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
        p = patch.Points;
        foreach (var (a, b, c) in patch.Faces) Body.Triangle(p[c], p[b], p[a]);
        p = loft.Points;
        foreach (var (a, b, c) in loft.Faces) Body.Triangle(p[c], p[b], p[a]);

        // Share positions in the solid, split shading at the machined edges.
        var breaks = new List<int> { Body.Faces.Count };
        var rims = loft.Grids.SelectMany(g => g.Rim).Select(plane.Project).ToArray();
        // Stop both bottom edges at the cheek stations where the nose
        // patch begins. Keep the screen cut symmetric about the optical axis.
        float cut = mask.Perimeter.Values.Average(ids =>
            Math.Abs(plane.Project(mask.Points[ids[MaskBands.CheekRow]]).X));
        int half = guide.Outside.Length / 2;
        for (int eye = 0; eye < 2; eye++)
        {
            int side = 2 * eye - 1;
            var outside = Enumerable.Range(0, half + 1)
                .Where(i => i % 4 == 0)
                .Select(i => guide.Outside[(2 * half + side * i) % (2 * half)])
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
            var border = RolledEdge(mask, side, cover);
            Rolls.Add(start..Body.Faces.Count);
            breaks.Add(Body.Faces.Count);
            Cover(border, cover, shoulder, outside, side);
            breaks.Add(Body.Faces.Count);
            Strip(cover, shoulder, side);
            Bevels.Add(breaks[^1]..Body.Faces.Count);
            breaks.Add(Body.Faces.Count);
            Strip(shoulder, outside, side);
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
        }
        Body.VerifySurface();
        (Points, Normals) = Shade(breaks);
    }

    // Curl away from the contact patch. The ellipse spans 3 mm
    // through the wall and reaches 3 mm past the fitted edge.
    private Vector3[] RolledEdge(TempleMesh mask, int side, Vector3[] wall)
    {
        var ids = mask.Perimeter[side].Skip(MaskBands.CheekRow).Reverse().ToArray();
        var border = ids.Select(i => mask.Points[i]).ToArray();
        var u = Stations(border);
        var v = Stations(wall);
        int k = 1;
        const int steps = 12;
        var rings = Enumerable.Range(0, steps).Select(_ => new Vector3[ids.Length]).ToArray();
        for (int i = 0; i < ids.Length; i++)
        {
            var n = mask.Normals[ids[i]];
            var tangent = i == 0 ? side * plane.Across :
                border[Math.Min(i + 1, ids.Length - 1)] - border[i - 1];
            var outward = side * Vector3.Normalize(Vector3.Cross(n, tangent));
            // Intersect the cover line through the ellipse center in the
            // normal section. Scaling by the radii makes this a unit circle.
            while (v[k] < u[i]) k++;
            var target = i == ids.Length - 1 ? wall[^1] :
                Vector3.Lerp(wall[k - 1], wall[k], (u[i] - v[k - 1]) / (v[k] - v[k - 1]));
            const float a = 3, b = 1.5f;
            var direction = target - (border[i] + b * n);
            float turn = MathF.Atan2(Math.Max(0, Vector3.Dot(direction, n)) / b,
                Vector3.Dot(direction, outward) / a);
            float sweep = MathF.PI / 2 + turn;
            for (int step = 1; step <= steps; step++)
            {
                var (sin, cos) = MathF.SinCos(sweep * step / steps);
                rings[step - 1][i] = border[i] + (1 - cos) * b * n + a * sin * outward;
            }
        }
        foreach (var point in rings[^1])
            if (Detail(point) < 1) crease[point] = Detail(point);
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

    private void Cover(Vector3[] border, Vector3[] cover, Vector3[] shoulder, Vector3[] outside, int side)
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
            mid[i] = q;
            if (detail >= 1) continue;

            // Replace the sharp step with two samples of a quadratic
            // turn from the underside of the cover to the screen ledge.
            var corner = shoulder[i];
            var a = Vector3.Lerp(corner, q, .3f);
            var b = Vector3.Lerp(corner, outside[i], .165f);
            Vector3 Turn(float t) => Vector3.Lerp(Vector3.Lerp(a, corner, t), Vector3.Lerp(corner, b, t), t);
            cover[i] = Vector3.Lerp(Turn(.25f), cover[i], detail);
            shoulder[i] = Vector3.Lerp(Turn(.75f), corner, detail);
            crease[cover[i]] = crease[shoulder[i]] = detail;
        }

        Join(border, mid, side);
        Strip(mid, cover, side);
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
            return plane.ToHead(new(v.X * x / width, v.Y * y / height)) + plane.Normal * (2 - setback);
        }).ToArray();
    }

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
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
    private void Join(Vector3[] a, Vector3[] b, int side)
    {
        var u = Stations(a);
        var v = Stations(b);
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
