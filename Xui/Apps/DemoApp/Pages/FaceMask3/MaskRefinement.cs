using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Refine vertex positions in head-local millimeters, retaining the indexed quads.</summary>
internal sealed class MaskRefinement
{
    private readonly TempleMesh raw;
    private readonly SurfaceProfile face;
    private readonly bool[] boundary;
    private readonly List<int>[] neighbors;
    private readonly List<TempleMesh.Quad>[] incident;
    private readonly bool[] unsupported;
    private TempleMesh? fullyRelaxed, lastFit, fullySmoothed;

    internal MaskRefinement(TempleMesh mesh, SurfaceProfile face)
    {
        raw = mesh;
        this.face = face;
        int n = mesh.Points.Length;
        boundary = new bool[n];
        unsupported = new bool[n];
        neighbors = new List<int>[n];
        incident = new List<TempleMesh.Quad>[n];
        for (int i = 0; i < n; i++)
        {
            neighbors[i] = new(4);
            incident[i] = new(4);
        }
        foreach (var q in mesh.Quads)
        {
            var (a, b, c, d) = q;
            Add(a, b, q); Add(b, c, q); Add(c, d, q); Add(d, a, q);
        }
        // On a boundary the fan of incident faces has one fewer face than edges.
        for (int i = 0; i < n; i++) boundary[i] = neighbors[i].Count != incident[i].Count;

        void Add(int a, int b, TempleMesh.Quad quad)
        {
            incident[a].Add(quad);
            if (!neighbors[a].Contains(b)) neighbors[a].Add(b);
            if (!neighbors[b].Contains(a)) neighbors[b].Add(a);
        }
    }

    internal TempleMesh Relax(float amount)
    {
        if (amount <= 0) return raw;
        fullyRelaxed ??= SquareQuads();
        return Blend(raw, fullyRelaxed, amount, false);
    }

    private TempleMesh SquareQuads()
    {
        var points = raw.Points.ToArray();
        var targets = new Vector3[points.Length];
        for (int pass = 0; pass < 16; pass++)
        {
            Array.Clear(targets);
            foreach (var (a, b, c, d) in raw.Quads)
            {
                // In a square the half diagonals are equal and a quarter turn
                // apart. Rotate them into agreement and average at the centroid.
                var center = (points[a] + points[b] + points[c] + points[d]) * .25f;
                var u = (points[a] - points[c]) * .5f;
                var v = (points[b] - points[d]) * .5f;
                var normal = Vector3.Normalize(Vector3.Cross(u, v));
                var x = (u + Vector3.Cross(v, normal)) * .5f;
                var y = Vector3.Cross(normal, x);
                targets[a] += center + x;
                targets[b] += center + y;
                targets[c] += center - x;
                targets[d] += center - y;
            }
            for (int i = 0; i < points.Length; i++)
            {
                if (boundary[i]) continue;
                var delta = targets[i] / incident[i].Count - points[i];
                var candidate = points[i] + .7f * Tangent(delta, raw.Normals[i]);
                var offset = Limit(candidate - raw.Points[i], 3);
                Move(points, i, raw.Points[i] + offset);
            }
        }
        return new(raw, points);
    }

    internal TempleMesh Fit(TempleMesh relaxed, out int missing)
    {
        var rest = relaxed.Points;
        var points = new Vector3[rest.Length];
        missing = 0;
        // Project the whole mesh, including all three outlines. The scan's
        // radial chart reaches around the temples and preserves the nose depth.
        for (int i = 0; i < rest.Length; i++)
        {
            // A ray may just miss the edge of a measured patch. Try nearby
            // rays up to 2 mm away, without interpolating across missing data.
            var hit = face.Snap(rest[i]) ?? Nearby(i, rest[i]).Select(p => (Vector3?)p).FirstOrDefault();
            unsupported[i] = hit is null;
            points[i] = hit ?? rest[i];
            if (unsupported[i]) missing++;
        }
        Untangle(points);

        // Edge and diagonal springs resist stretch and shear. After each
        // small tangential correction intersect the actual scan again.
        var forces = new Vector3[points.Length];
        for (int pass = 0; pass < 12; pass++)
        {
            Array.Clear(forces);
            foreach (var (a, b, c, d) in raw.Quads)
            {
                Spring(a, b); Spring(b, c); Spring(c, d); Spring(d, a);
                Spring(a, c); Spring(b, d);
            }
            for (int i = 0; i < points.Length; i++)
            {
                if (boundary[i] || unsupported[i]) continue;
                var step = .2f * forces[i] / incident[i].Count;
                Slide(points, i, step);
            }
        }
        return new(raw, points);

        void Spring(int a, int b)
        {
            var edge = points[b] - points[a];
            float length = edge.Length();
            if (length < 1e-5f) return;
            var force = edge * (1 - Vector3.Distance(rest[a], rest[b]) / length);
            forces[a] += force;
            forces[b] -= force;
        }
    }

    internal TempleMesh Smooth(TempleMesh fitted, float amount)
    {
        if (amount <= 0) return fitted;
        if (lastFit != fitted)
        {
            lastFit = fitted;
            fullySmoothed = SmoothQuads(fitted);
        }
        return Blend(fitted, fullySmoothed!, amount, true);
    }

    // Cache the full passes. Dragging a slider only interpolates once
    // from the previous stage, so applying the same value is repeatable.
    private TempleMesh Blend(TempleMesh from, TempleMesh to, float amount, bool project)
    {
        if (amount >= 1) return to;
        var points = from.Points.ToArray();
        for (int i = 0; i < points.Length; i++)
        {
            if (boundary[i] || project && unsupported[i]) continue;
            var candidate = Vector3.Lerp(points[i], to.Points[i], amount);
            if (!project) Move(points, i, candidate);
            else if (face.Snap(candidate) is { } hit) Move(points, i, hit);
        }
        return new(raw, points);
    }

    private TempleMesh SmoothQuads(TempleMesh fitted)
    {
        var points = fitted.Points.ToArray();
        var targets = new Vector3[points.Length];
        for (int pass = 0; pass < 5; pass++)
        {
            for (int i = 0; i < points.Length; i++)
            {
                if (boundary[i]) continue;
                var sum = Vector3.Zero;
                foreach (int j in neighbors[i]) sum += points[j];
                targets[i] = sum / neighbors[i].Count - points[i];
            }
            for (int i = 0; i < points.Length; i++)
                if (!boundary[i] && !unsupported[i]) Slide(points, i, targets[i] * .45f);
        }
        return new(raw, points);
    }

    private void Slide(Vector3[] points, int i, Vector3 step)
    {
        var normal = Vector3.Zero;
        foreach (var (a, b, c, d) in incident[i])
            normal += Vector3.Cross(points[c] - points[a], points[d] - points[b]);
        if (normal.LengthSquared() < 1e-8f) return;
        var shift = Limit(Tangent(step, Vector3.Normalize(normal)), .75f);
        if (face.Snap(points[i] + shift) is { } hit && Vector3.DistanceSquared(hit, points[i]) < 4)
            Move(points, i, hit);
    }

    private static Vector3 Tangent(Vector3 v, Vector3 n) => v - Vector3.Dot(v, n) * n;
    private static Vector3 Limit(Vector3 v, float max) =>
        v.LengthSquared() <= max * max ? v : Vector3.Normalize(v) * max;

    private IEnumerable<Vector3> Nearby(int i, Vector3 origin)
    {
        var across = Vector3.Cross(Vector3.UnitY, raw.Normals[i]);
        across = across.LengthSquared() > 1e-8f ? Vector3.Normalize(across) : Vector3.UnitX;
        for (int ring = 1; ring <= 4; ring++)
        for (int j = 0; j < 8; j++)
        {
            float angle = j * MathF.Tau / 8;
            var delta = MathF.Cos(angle) * across + MathF.Sin(angle) * Vector3.UnitY;
            if (face.Snap(origin + .5f * ring * delta) is { } hit) yield return hit;
        }
    }

    // Projection can fold a thin quad at a steep part of the scan. Look
    // for a nearby measured position that improves the worst adjacent
    // pair of triangle normals, leaving the projected outlines in place.
    private void Untangle(Vector3[] points)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            bool changed = false;
            foreach (var q in raw.Quads)
            {
                if (Alignment(points, q) > .1f) continue;
                foreach (int i in new[] { q.A, q.B, q.C, q.D })
                {
                    if (boundary[i] || unsupported[i]) continue;
                    var origin = points[i];
                    float best = incident[i].Min(f => Alignment(points, f));
                    var target = origin;
                    foreach (var hit in Nearby(i, origin))
                    {
                        float travel = Vector3.DistanceSquared(origin, hit);
                        if (travel > 9) continue;
                        points[i] = hit;
                        float score = incident[i].Min(f => Alignment(points, f)) - .05f * travel;
                        if (score > best) (best, target) = (score, hit);
                    }
                    points[i] = target;
                    changed |= target != origin;
                    if (Alignment(points, q) > .1f) break;
                }
            }
            if (!changed) break;
        }
    }

    private static float Alignment(Vector3[] points, TempleMesh.Quad quad)
    {
        var (a, b, c, d) = quad;
        var u = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
        var v = Vector3.Cross(points[c] - points[a], points[d] - points[a]);
        float product = u.LengthSquared() * v.LengthSquared();
        return product < 1e-8f ? -1 : Vector3.Dot(u, v) / MathF.Sqrt(product);
    }

    private void Move(Vector3[] points, int i, Vector3 candidate)
    {
        var old = points[i];
        points[i] = candidate;
        foreach (var quad in incident[i])
        {
            if (Alignment(points, quad) > .1f) continue;
            points[i] = old;
            break;
        }
    }
}
