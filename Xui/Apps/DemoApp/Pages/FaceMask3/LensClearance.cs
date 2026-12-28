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
    internal LensClearance(HeadSurface mesh, LensPlane plane, CancellationToken token, float reach = Step * Levels + 2)
    {
        this.plane = plane;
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

    // Distance to the scan can decrease by at most the distance traveled.
    // Use one known grid sample as a conservative bound. Never interpolate
    // a collision decision across a nose edge or a gap in the scan.
    internal bool ClearsSearch(Vector3 point, float radius)
    {
        var uv = plane.Project(point);
        int x = Math.Clamp((int)MathF.Round(uv.X), -X, X);
        int y = Math.Clamp((int)MathF.Round(uv.Y), -Y, Y);
        float gap = distances[(y + Y) * Width + x + X];
        return gap > radius + .001f + Vector3.Distance(point, plane.ToHead(new(x, y)));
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

    // Sample the clearance field above the inner corner in three adjacent
    // columns. An isolated return cannot set the height of both brows.
    internal float? BrowHeight(Vector3 start)
    {
        const float gap = 2.5f;
        Span<float> stops = stackalloc float[3];
        int n = 0;
        for (int i = -1; i <= 1; i++)
        {
            var p = start + i * plane.Across;
            float prior = Distance(p);
            for (int y = 1; y <= Y; y++)
            {
                float d = Distance(p + y * plane.Up);
                if (prior > gap && d <= gap && y > 4)
                {
                    stops[n++] = y - 1 + (prior - gap) / (prior - d);
                    break;
                }
                prior = d;
            }
        }
        if (n < 2) return null;
        stops[..n].Sort();
        return n == 3 ? stops[1] : (stops[0] + stops[1]) / 2;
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

    // Slice each scan triangle by parallel planes. Keep the signed height
    // through interpolation so a triangle spanning zero yields both sides.
    internal static Segment[][] OnFace(HeadSurface mesh, LensPlane plane, CancellationToken token)
    {
        const int behind = 30, last = 50;
        var lines = Enumerable.Range(0, last + 1).Select(_ => new List<Segment>()).ToArray();
        float Height(Vector3 p) => Vector3.Dot(p - plane.Origin, plane.Normal);
        foreach (var (i, j, k) in mesh.Faces)
        {
            token.ThrowIfCancellationRequested();
            var a = mesh.Nodes[i].Point;
            var b = mesh.Nodes[j].Point;
            var c = mesh.Nodes[k].Point;
            float da = Height(a), db = Height(b), dc = Height(c);
            if (da > db) { (a, b) = (b, a); (da, db) = (db, da); }
            if (db > dc) { (b, c) = (c, b); (db, dc) = (dc, db); }
            if (da > db) { (a, b) = (b, a); (da, db) = (db, da); }
            if (dc <= da) continue;
            for (int level = Math.Max(-behind, (int)MathF.Ceiling(da)); level <= last && level <= dc; level++)
            {
                var p = Vector3.Lerp(a, c, (level - da) / (dc - da));
                var q = level < db ? Vector3.Lerp(a, b, (level - da) / (db - da))
                    : db == dc ? b : Vector3.Lerp(b, c, (level - db) / (dc - db));
                if (Vector3.DistanceSquared(p, q) > 1e-10f)
                    lines[Math.Abs(level)].Add(new(p, q));
            }
        }
        return lines.Select(Join).ToArray();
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
