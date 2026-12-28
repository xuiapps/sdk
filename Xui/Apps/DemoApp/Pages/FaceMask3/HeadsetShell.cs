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
    internal List<Range> Channels { get; } = [];
    private readonly LensPlane plane;

    internal HeadsetShell(MaskOptics optics, ScreenGuide guide, SurfaceProfile skin)
    {
        plane = optics.Plane;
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
        var web = new Vector3[2][];
        int half = guide.Outside.Length / 2;
        for (int eye = 0; eye < 2; eye++)
        {
            int side = 2 * eye - 1;
            // Sample both sides of the ledge at the same stations. Keep
            // more segments in the small radius at the top of the divider.
            var stations = Enumerable.Range(0, half + 1)
                .Where(i => i % 8 == 0 || (i < 32 && i % 2 == 0) || (i > 208 && i % 4 == 0)).ToArray();
            var outside = stations.Select(i => guide.Outside[(2 * half + side * i) % (2 * half)]).ToArray();
            var opening = guide.Openings[eye];
            var inner = stations.Select(i => opening[i]).ToArray();
            web[eye] = [inner[^1], ..opening.Skip(guide.WebStart + 1).Where((_, i) => i % 4 == 2), inner[0]];

            // Sweep a shoulder around both lenses. The bottom center of
            // the mask can project well beyond the optical plane.
            var shoulder = Shoulder(outside, rims, nose);
            var border = mask.Perimeter[side].AsEnumerable().Reverse().Select(i => mask.Points[i]).ToArray();
            Join(border, shoulder, side);
            Strip(shoulder, outside, side);
            OuterWalls.Add(breaks[^1]..Body.Faces.Count);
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
            Channel(lip, aperture, optics.Eyes[eye].Center, side);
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

    private Vector3[] Shoulder(Vector3[] outside, Vector2[] rims, Vector3 nose)
    {
        float width = outside.Max(p => Math.Abs(plane.Project(p).X));
        float height = plane.Project(outside[0]).Y;
        float x = Math.Max(width, rims.Max(p => Math.Abs(p.X)) + 6);
        float y = Math.Max(height, rims.Max(p => Math.Abs(p.Y)) + 6);
        float peak = Math.Min(-12, plane.Project(nose).Y - 2);
        float depth = Math.Clamp(Vector3.Dot(nose - plane.Origin, plane.Normal) + 5, 3, 26);
        return outside.Select(p =>
        {
            var v = plane.Project(p);
            float relief = v.Y < 0 ? 1 - Smooth(Math.Abs(v.X) / 24) : 0;
            float bottom = v.Y < 0 ? Math.Min(v.Y, -height * relief) : v.Y;
            return plane.ToHead(new(v.X * x / width, float.Lerp(bottom * y / height, peak, relief))) +
                plane.Normal * float.Lerp(2, depth, relief);
        }).ToArray();
    }

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private void Channel(Vector3[] lip, Vector3[] aperture, Vector3 center, int side)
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

        // A single arc along each generator avoids a crease at half depth.
        // Taper its lift around the circumference, leaving the temples straight.
        var lift = new float[end.Length];
        for (int i = 0; i < lift.Length; i++)
        {
            var q = plane.Project((startPoints[i] + end[i]) / 2);
            lift[i] = 2 * Smooth((22 - Math.Abs(q.X)) / 16) * Smooth((-q.Y - 4) / 10);
        }
        Vector3[] previous = [..lip, lip[0]];
        for (int row = 1; row < 4; row++)
        {
            float t = row / 4f;
            var ring = new Vector3[end.Length];
            for (int i = 0; i < end.Length; i++)
                ring[i] = Vector3.Lerp(startPoints[i], end[i], t) + 4 * t * (1 - t) * lift[i] * plane.Up;
            if (row == 1) Join(previous, ring, side, Phase);
            else Strip(previous, ring, side);
            previous = ring;
        }
        Strip(previous, end, side);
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
        float[] Stations(Vector3[] ring)
        {
            if (phase != null) return ring.Select(phase).SkipLast(1).Append(MathF.Tau).ToArray();
            var s = new float[ring.Length];
            for (int k = 1; k < ring.Length; k++) s[k] = s[k - 1] + Vector3.Distance(ring[k], ring[k - 1]);
            for (int k = 1; k < ring.Length; k++) s[k] /= s[^1];
            return s;
        }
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
        return (points.ToArray(), normals.Select(Vector3.Normalize).ToArray());
    }
}
