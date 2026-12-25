using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using static Xui.Apps.DemoApp.Pages.FaceMask3.MaskContours;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Clearance sections on the scan and on the face-facing lens plane.</summary>
internal sealed class LensClearance
{
    internal const int Step = 3, Levels = 4;
    private const int X = (int)MaskLenses.HalfWidth, Y = (int)MaskLenses.HalfHeight;
    private const int Width = 2 * X + 1;
    private readonly float[] distances = new float[Width * (2 * Y + 1)];
    private readonly LensPlane plane;

    // Sample the shortest distance to the measured triangles on a 1 mm
    // grid. Only triangles within range of the plane can affect a contour.
    // Two extra millimeters cover interpolation at the last level.
    internal LensClearance(HeadSurface mesh, LensPlane plane, CancellationToken token)
    {
        this.plane = plane;
        const float reach = Step * Levels + 2;
        Array.Fill(distances, reach * reach);
        Vector3 Local(int index)
        {
            var point = mesh.Nodes[index].Point;
            return new(plane.Project(point), Vector3.Dot(point - plane.Origin, plane.Normal));
        }

        foreach (var face in mesh.Faces)
        {
            token.ThrowIfCancellationRequested();
            var a = Local(face.A);
            var b = Local(face.B);
            var c = Local(face.C);
            var min = Vector3.Min(a, Vector3.Min(b, c));
            var max = Vector3.Max(a, Vector3.Max(b, c));
            float z = Math.Clamp(0, min.Z, max.Z);
            if (Math.Abs(z) >= reach) continue;
            float margin = MathF.Sqrt(reach * reach - z * z);
            int left = Math.Max(-X, (int)MathF.Ceiling(min.X - margin));
            int right = Math.Min(X, (int)MathF.Floor(max.X + margin));
            int bottom = Math.Max(-Y, (int)MathF.Ceiling(min.Y - margin));
            int top = Math.Min(Y, (int)MathF.Floor(max.Y + margin));
            for (int y = bottom; y <= top; y++)
            for (int x = left; x <= right; x++)
            {
                ref float best = ref distances[(y + Y) * Width + x + X];
                var p = new Vector3(x, y, 0);
                if (Vector3.DistanceSquared(p, Vector3.Clamp(p, min, max)) >= best) continue;
                var closest = SurfaceProfile.ClosestOnTriangle(p, a, b, c);
                best = Math.Min(best, Vector3.DistanceSquared(p, closest));
            }
        }
        for (int i = 0; i < distances.Length; i++) distances[i] = MathF.Sqrt(distances[i]);
    }

    private float Distance(Vector3 p)
    {
        var uv = plane.Project(p);
        float x = Math.Clamp(uv.X + X, 0, 2 * X);
        float y = Math.Clamp(uv.Y + Y, 0, 2 * Y);
        int i = Math.Min((int)x, 2 * X - 1), j = Math.Min((int)y, 2 * Y - 1);
        int k = j * Width + i;
        float a = float.Lerp(distances[k], distances[k + 1], x - i);
        float b = float.Lerp(distances[k + Width], distances[k + Width + 1], x - i);
        return float.Lerp(a, b, y - j);
    }

    // Subdivide the actual lens fan. March each small triangle separately
    // so closed loops and multiple crossings on one spoke are preserved.
    internal Segment[][] Trace(Vector3 center, Vector3[] outline, CancellationToken token)
    {
        const int slices = 48;
        var lines = new List<Segment>[Levels];
        for (int i = 0; i < Levels; i++) lines[i] = [];
        Span<float> previous = stackalloc float[slices + 1];
        Span<float> current = stackalloc float[slices + 1];
        for (int i = 0; i <= outline.Length && outline.Length > 0; i++)
        {
            token.ThrowIfCancellationRequested();
            var edge = outline[i % outline.Length];
            var prior = outline[(i + outline.Length - 1) % outline.Length];
            var a = center;
            var b = center;
            current[0] = Distance(center);
            for (int j = 1; j <= slices; j++)
            {
                float t = (float)j / slices;
                var c = Vector3.Lerp(center, prior, t);
                var d = Vector3.Lerp(center, edge, t);
                current[j] = Distance(d);
                if (i > 0)
                {
                    if (j > 1) Cut(a, previous[j - 1], b, current[j - 1], c, previous[j]);
                    Cut(b, current[j - 1], c, previous[j], d, current[j]);
                }
                a = c;
                b = d;
            }
            var swap = previous;
            previous = current;
            current = swap;
        }
        return Array.ConvertAll(lines, Join);

        void Cut(Vector3 a, float da, Vector3 b, float db, Vector3 c, float dc)
        {
            // Order by distance. The long edge always has one crossing.
            if (da > db) { (a, b) = (b, a); (da, db) = (db, da); }
            if (db > dc) { (b, c) = (c, b); (db, dc) = (dc, db); }
            if (da > db) { (a, b) = (b, a); (da, db) = (db, da); }
            for (int level = (int)(da / Step); level < Levels; level++)
            {
                float target = (level + 1) * Step;
                if (target > dc) break;
                var p = Vector3.Lerp(a, c, (target - da) / (dc - da));
                var q = target <= db
                    ? Vector3.Lerp(a, b, (target - da) / (db - da))
                    : Vector3.Lerp(b, c, (target - db) / (dc - db));
                if (Vector3.DistanceSquared(p, q) > 1e-10f) lines[level].Add(new(p, q));
            }
        }
    }

    // Reverse the measurement for the outlines view. Under either lens the
    // distance is perpendicular to its plane. Beyond the rim (especially
    // between the lenses) include the sideways distance to the nearest edge.
    internal static Segment[][] OnFace(HeadSurface mesh, LensPlane plane, Vector3[][] rims, CancellationToken token)
    {
        const int last = 20;
        var lines = Enumerable.Range(0, last + 1).Select(_ => new List<Segment>()).ToArray();
        var polygons = rims.Where(r => r.Length >= 3).Select(r => r.Select(plane.Project).ToArray()).ToArray();
        if (polygons.Length == 0) return lines.Select(l => l.ToArray()).ToArray();

        float GapSquared(Vector2 p)
        {
            float best = float.PositiveInfinity;
            foreach (var polygon in polygons)
            {
                bool inside = false;
                var a = polygon[^1];
                foreach (var b in polygon)
                {
                    var ab = b - a;
                    if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < a.X + (p.Y - a.Y) * ab.X / ab.Y)
                        inside = !inside;
                    float t = Math.Clamp(Vector2.Dot(p - a, ab) / Math.Max(1e-12f, ab.LengthSquared()), 0, 1);
                    best = Math.Min(best, Vector2.DistanceSquared(p, a + t * ab));
                    a = b;
                }
                if (inside) return 0;
            }
            return best;
        }

        var gap = new float[mesh.Nodes.Length];
        Array.Fill(gap, -1);
        float Distance(int i, Vector3 p, float z)
        {
            if (gap[i] < 0)
                gap[i] = MathF.Sqrt(z * z + GapSquared(plane.Project(p)));
            return gap[i];
        }

        foreach (var (i, j, k) in mesh.Faces)
        {
            token.ThrowIfCancellationRequested();
            var a = mesh.Nodes[i].Point;
            var b = mesh.Nodes[j].Point;
            var c = mesh.Nodes[k].Point;
            float za = Vector3.Dot(a - plane.Origin, plane.Normal);
            float zb = Vector3.Dot(b - plane.Origin, plane.Normal);
            float zc = Vector3.Dot(c - plane.Origin, plane.Normal);
            if (Math.Min(za, Math.Min(zb, zc)) > last || Math.Max(za, Math.Max(zb, zc)) < -last) continue;
            // Unsigned distance has no sign change at zero. Intersect the
            // actual lens plane separately, keeping only the part under glass.
            Cut(a, za, b, zb, c, zc, 0, 0);
            Cut(a, Distance(i, a, za), b, Distance(j, b, zb), c, Distance(k, c, zc), 1, last);
        }
        return lines.Select(Join).ToArray();

        void Cut(Vector3 a, float da, Vector3 b, float db, Vector3 c, float dc, int first, int end)
        {
            if (da > db) { (a, b) = (b, a); (da, db) = (db, da); }
            if (db > dc) { (b, c) = (c, b); (db, dc) = (dc, db); }
            if (da > db) { (a, b) = (b, a); (da, db) = (db, da); }
            if (dc <= da) return;
            for (int level = Math.Max(first, (int)MathF.Ceiling(da)); level <= end && level <= dc; level++)
            {
                var p = Vector3.Lerp(a, c, (level - da) / (dc - da));
                var q = level < db ? Vector3.Lerp(a, b, (level - da) / (db - da))
                    : db == dc ? b : Vector3.Lerp(b, c, (level - db) / (dc - db));
                if (Vector3.DistanceSquared(p, q) <= 1e-10f) continue;
                if (level > 0) lines[level].Add(new(p, q));
                else Contact(p, q);
            }
        }

        void Contact(Vector3 p, Vector3 q)
        {
            var start = plane.Project(p);
            var delta = plane.Project(q) - start;
            var cuts = new List<float> { 0, 1 };
            static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
            foreach (var polygon in polygons)
            {
                var a = polygon[^1];
                foreach (var b in polygon)
                {
                    float det = Cross(delta, b - a);
                    if (Math.Abs(det) > 1e-9f)
                    {
                        float t = Cross(a - start, b - a) / det;
                        float u = Cross(a - start, delta) / det;
                        if (t > 0 && t < 1 && u >= 0 && u <= 1) cuts.Add(t);
                    }
                    a = b;
                }
            }
            cuts.Sort();
            for (int i = 1; i < cuts.Count; i++)
            {
                float lo = cuts[i - 1], hi = cuts[i];
                if (hi > lo && GapSquared(start + .5f * (lo + hi) * delta) < 1e-9f)
                    lines[0].Add(new(Vector3.Lerp(p, q, lo), Vector3.Lerp(p, q, hi)));
            }
        }
    }

    // Adjacent triangles interpolate their shared edge in the same order.
    // Join by exact endpoint, never by proximity across a gap. Keep each
    // stroke short enough for visibility tests as the head turns.
    private static Segment[] Join(List<Segment> pieces)
    {
        if (pieces.Count == 0) return [];
        var adjacent = new Dictionary<Vector3, List<int>>();
        for (int i = 0; i < pieces.Count; i++)
        {
            Add(pieces[i].A, i);
            Add(pieces[i].B, i);
        }
        var used = new bool[pieces.Count];
        var result = new List<Segment>();
        var path = new List<Vector3>();
        foreach (var (point, edges) in adjacent)
            if (edges.Count == 1) Walk(point, edges[0]);
        for (int i = 0; i < pieces.Count; i++)
            if (!used[i]) Walk(pieces[i].A, i); // closed loops
        return result.ToArray();

        void Add(Vector3 point, int edge)
        {
            if (!adjacent.TryGetValue(point, out var edges)) adjacent[point] = edges = [];
            edges.Add(edge);
        }

        void Walk(Vector3 point, int edge)
        {
            if (used[edge]) return;
            path.Clear();
            path.Add(point);
            while (!used[edge])
            {
                used[edge] = true;
                var segment = pieces[edge];
                point = segment.A == point ? segment.B : segment.A;
                path.Add(point);
                var neighbors = adjacent[point];
                if (neighbors.Count != 2) break;
                edge = neighbors[0] == edge ? neighbors[1] : neighbors[0];
            }
            int start = 0;
            for (int end = 2; end < path.Count; end++)
            {
                var delta = path[end] - path[start];
                float length = delta.LengthSquared();
                bool split = length > 4 || length < 1e-10f;
                for (int k = start + 1; !split && k < end; k++)
                {
                    var v = path[k] - path[start];
                    var foot = delta * Math.Clamp(Vector3.Dot(v, delta) / length, 0, 1);
                    split = Vector3.DistanceSquared(v, foot) > .05f * .05f;
                }
                if (!split) continue;
                result.Add(new(path[start], path[end - 1]));
                start = end - 1;
            }
            result.Add(new(path[start], path[^1]));
        }
    }
}
