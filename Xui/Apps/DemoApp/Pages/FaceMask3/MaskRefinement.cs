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
    internal sealed record FaceFit(TempleMesh Relaxed, TempleMesh Mesh, int Outside);
    private FaceFit? lastFit;
    private TempleMesh? fullySmoothed;

    internal MaskRefinement(TempleMesh mesh, SurfaceProfile face)
    {
        raw = mesh;
        this.face = face;
        int n = mesh.Points.Length;
        boundary = new bool[n];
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

    internal const int MaxRelaxMm = 6;

    internal TempleMesh Relax(float limitMm)
    {
        if (limitMm <= 0) return raw;
        limitMm = Math.Min(MaxRelaxMm, limitMm);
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
                var offset = Limit(candidate - raw.Points[i], limitMm);
                Move(points, i, raw.Points[i] + offset);
            }
        }
        return new(raw, points);
    }

    // The scan is an attraction target. A distant or isolated hit must
    // never replace a good vertex before the shape constraints can act.
    internal const float MaxTravel = 3;
    internal const float MaxStrain = .12f;

    internal FaceFit Fit(TempleMesh relaxed)
    {
        var rest = relaxed.Points;
        var points = rest.ToArray();
        var targets = new Vector3[points.Length];
        for (int i = 0; i < points.Length; i++)
            targets[i] = face.Closest(rest[i], 5) ?? rest[i];

        var forces = new Vector3[points.Length];
        for (int pass = 0; pass < 16; pass++)
        {
            Array.Clear(forces);
            foreach (var (a, b, c, d) in raw.Quads)
            {
                Spring(a, b); Spring(b, c); Spring(c, d); Spring(d, a);
                Spring(a, c); Spring(b, d);
            }
            for (int k = 0; k < points.Length; k++)
            {
                int i = pass % 2 == 0 ? k : points.Length - 1 - k;
                var average = Vector3.Zero;
                foreach (int j in neighbors[i]) average += points[j] - rest[j];
                average /= neighbors[i].Count;
                var offset = points[i] - rest[i];
                var step = .32f * (targets[i] - points[i]) + .2f * (average - offset)
                    + .18f * forces[i] / incident[i].Count - .035f * offset;
                Constrain(points, rest, i, points[i] + Limit(step, .45f));
            }
        }

        // Close only small remaining gaps. Every final move, including a
        // boundary adjustment, is subject to the same size and travel bounds.
        int outside = 0;
        for (int i = 0; i < points.Length; i++)
        {
            if (face.Closest(points[i], .5f) is { } hit)
                Constrain(points, rest, i, hit);
            else outside++;
        }
        return new(relaxed, new(raw, points), outside);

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

    // Limit the whole displacement, not just one iteration. Constrain both
    // diagonals as well as the four sides to keep thin bridge quads from shearing.
    private void Constrain(Vector3[] points, Vector3[] rest, int i, Vector3 target)
    {
        var start = points[i];
        var delta = rest[i] + Limit(target - rest[i], MaxTravel) - start;
        for (int attempt = 0; attempt < 7; attempt++, delta *= .5f)
        {
            points[i] = start + delta;
            bool valid = true;
            foreach (var quad in incident[i])
            {
                var (a, b, c, d) = quad;
                if (Aligned(a, b, c, d) && Alignment(points, quad) > .1f &&
                    Within(a) && Within(b) && Within(c) && Within(d)) continue;
                valid = false;
                break;
            }
            if (valid) return;
        }
        points[i] = start;

        bool Within(int j)
        {
            if (i == j) return true;
            var original = rest[i] - rest[j];
            var edge = points[i] - points[j];
            float length = original.Length();
            return Math.Abs(edge.Length() - length) <= MaxStrain * length &&
                Vector3.Distance(edge, original) <= Math.Min(1.5f, .4f * length);
        }

        bool Aligned(int a, int b, int c, int d) =>
            Vector3.Dot(Vector3.Cross(points[c] - points[a], points[d] - points[b]),
                Vector3.Cross(rest[c] - rest[a], rest[d] - rest[b])) > 0;
    }

    internal TempleMesh Smooth(FaceFit fit, float amount)
    {
        if (amount <= 0) return fit.Mesh;
        if (!ReferenceEquals(lastFit, fit))
        {
            fullySmoothed = SmoothQuads(fit);
            lastFit = fit;
        }
        if (amount >= 1) return fullySmoothed!;
        var points = fit.Mesh.Points.ToArray();
        for (int i = 0; i < points.Length; i++)
        {
            if (boundary[i]) continue;
            var target = Vector3.Lerp(points[i], fullySmoothed!.Points[i], amount);
            Constrain(points, fit.Relaxed.Points, i, target);
        }
        return new(raw, points);
    }

    private TempleMesh SmoothQuads(FaceFit fit)
    {
        var points = fit.Mesh.Points.ToArray();
        var targets = new Vector3[points.Length];
        for (int pass = 0; pass < 5; pass++)
        {
            for (int i = 0; i < points.Length; i++)
            {
                if (boundary[i]) continue;
                var sum = Vector3.Zero;
                foreach (int j in neighbors[i]) sum += points[j];
                var step = Tangent(sum / neighbors[i].Count - points[i], fit.Mesh.Normals[i]);
                targets[i] = points[i] + Limit(.45f * step, .5f);
            }
            for (int i = 0; i < points.Length; i++)
            {
                if (boundary[i]) continue;
                var candidate = targets[i];
                // Do not jump back onto a distant surface after fitting.
                var local = face.Closest(candidate, .35f) ?? candidate;
                Constrain(points, fit.Relaxed.Points, i, local);
            }
        }
        return new(raw, points);
    }

    private static Vector3 Tangent(Vector3 v, Vector3 n) => v - Vector3.Dot(v, n) * n;
    private static Vector3 Limit(Vector3 v, float max) =>
        v.LengthSquared() <= max * max ? v : Vector3.Normalize(v) * max;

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
