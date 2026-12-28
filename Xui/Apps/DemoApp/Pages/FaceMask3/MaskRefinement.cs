using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Refine vertex positions in head-local millimeters, retaining the indexed quads.</summary>
internal sealed class MaskRefinement
{
    internal NoseCover.Solver? Nose { get; init; }
    private readonly TempleMesh raw;
    private readonly SurfaceProfile face;
    private readonly Slide?[] slides;
    private readonly bool[] pinned;
    private readonly List<int>[] neighbors;
    private readonly List<TempleMesh.Quad>[] incident;
    internal sealed record FaceFit(TempleMesh Relaxed, TempleMesh Mesh, int Outside);
    private FaceFit? lastFit;
    private TempleMesh? fullySmoothed;

    internal MaskRefinement(TempleMesh mesh, SurfaceProfile face, MaskTrim trim)
    {
        raw = mesh;
        this.face = face;
        int n = mesh.Points.Length;
        slides = new Slide?[n];
        pinned = new bool[n];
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
        var boundary = Enumerable.Range(0, n).Where(IsBoundary).ToArray();
        foreach (var curve in trim.Eyes.Prepend(trim.Outer))
        {
            var loop = new Outline(curve);
            var anchors = new List<(int Index, float Arc)>();
            foreach (int i in boundary)
                if (loop.Locate(mesh.Points[i]) is { } arc)
                    anchors.Add((i, arc));
            anchors.Sort((a, b) => a.Arc.CompareTo(b.Arc));
            for (int k = 0; k < anchors.Count; k++)
            {
                var (i, start) = anchors[k];
                var before = anchors[k == 0 ? ^1 : k - 1];
                var after = anchors[(k + 1) % anchors.Count];
                float left = start - before.Arc + (k == 0 ? loop.Length : 0);
                float right = after.Arc - start + (k == anchors.Count - 1 ? loop.Length : 0);
                slides[i] = new(loop, start, before.Index, after.Index, left, right);
            }
        }
        if (boundary.Any(i => slides[i] is null))
            throw new InvalidDataException("A mask boundary vertex is missing its outline.");

        // The end stations stay on the rims. Redistribute the four interior
        // stations along the original straight segment in the eye plane.
        foreach (var row in mesh.TempleRows)
        {
            pinned[row[0]] = pinned[row[^1]] = true;
            var line = new Outline([mesh.Points[row[0]], mesh.Points[row[^1]]]);
            float gap = line.Length / (row.Length - 1);
            for (int k = 1; k < row.Length - 1; k++)
                slides[row[k]] = new(line, k * gap, row[k - 1], row[k + 1], gap, gap);
        }

        void Add(int a, int b, TempleMesh.Quad quad)
        {
            incident[a].Add(quad);
            if (!neighbors[a].Contains(b)) neighbors[a].Add(b);
            if (!neighbors[b].Contains(a)) neighbors[b].Add(a);
        }
    }

    // On a boundary the fan of incident faces has one fewer face than edges.
    private bool IsBoundary(int i) => neighbors[i].Count != incident[i].Count;

    // Parameterize the original sampled contour once. Re-projecting to the
    // closest segment each pass could jump across a narrow nose pad.
    private sealed class Outline
    {
        private readonly Vector3[] points;
        private readonly float[] arcs;
        private readonly float[] measure;
        internal float Length => arcs[^1];

        internal Outline(Vector3?[] curve)
        {
            points = Array.ConvertAll(curve, p => p!.Value);
            arcs = new float[points.Length];
            for (int k = 1; k < points.Length; k++)
                arcs[k] = arcs[k - 1] + Vector3.Distance(points[k - 1], points[k]);
            measure = BuildMeasure();
        }

        // A millimeter of tight bend counts for up to seven straight millimeters.
        // Sample by distance so the Bezier tessellation cannot bias the spacing.
        private float[] BuildMeasure()
        {
            if (points.Length == 2) return [];
            const float radius = 2, curvatureScale = 10; // mm
            var map = new float[(int)MathF.Ceiling(Length * 4) + 1];
            float step = Length / (map.Length - 1);
            for (int k = 1; k < map.Length; k++)
            {
                float s = (k - .5f) * step;
                var point = At(s);
                var a = point - At(s - radius);
                var b = At(s + radius) - point;
                float curvature = a.LengthSquared() < 1e-8f || b.LengthSquared() < 1e-8f
                    ? 0 : Vector3.Distance(Vector3.Normalize(a), Vector3.Normalize(b)) / radius;
                float bend = curvatureScale * curvature;
                float density = 1 + Math.Min(6, .5f * bend + bend * bend);
                map[k] = map[k - 1] + step * density;
            }
            return map;
        }

        // Keep the winding number so spans across the loop seam stay positive.
        private float MeasureAt(float arc)
        {
            float turns = arc / Length;
            float cycle = MathF.Floor(turns);
            float index = (turns - cycle) * (measure.Length - 1);
            int k = Math.Min((int)index, measure.Length - 2);
            return cycle * measure[^1] + float.Lerp(measure[k], measure[k + 1], index - k);
        }

        internal float Balance(float s, float left, float right)
        {
            if (measure.Length == 0) return 0;
            float a = MeasureAt(s - left), b = MeasureAt(s + right);
            // Move toward equal weighted gaps. Limit the pull on straight runs
            // to a third so quad shape can dictate the spacing there.
            float scale = Math.Min(1f / 3, (left + right) / (b - a));
            return ((a + b) * .5f - MeasureAt(s)) * scale;
        }

        internal float? Locate(Vector3 p)
        {
            for (int k = 1; k < points.Length; k++)
            {
                var edge = points[k] - points[k - 1];
                if (edge.LengthSquared() < 1e-10f) continue;
                float t = Math.Clamp(Vector3.Dot(p - points[k - 1], edge) / edge.LengthSquared(), 0, 1);
                if (Vector3.DistanceSquared(p, points[k - 1] + t * edge) < 1e-8f)
                    return float.Lerp(arcs[k - 1], arcs[k], t);
            }
            return null;
        }

        internal Vector3 At(float arc)
        {
            if (points.Length == 2)
                return Vector3.Lerp(points[0], points[1], Math.Clamp(arc / Length, 0, 1));
            arc %= Length;
            if (arc < 0) arc += Length;
            int k = Array.BinarySearch(arcs, arc);
            if (k >= 0) return points[k];
            k = ~k;
            return Vector3.Lerp(points[k - 1], points[k], (arc - arcs[k - 1]) / (arcs[k] - arcs[k - 1]));
        }
    }

    private sealed record Slide(Outline Loop, float Start, int Before, int After, float Left, float Right)
    {
        internal float Offset(float[] offsets, int i, Vector3 step, float limit)
        {
            float s = Start + offsets[i];
            var tangent = Vector3.Normalize(Loop.At(s + .25f) - Loop.At(s - .25f));
            float balance = Loop.Balance(s, Left + offsets[i] - offsets[Before], Right + offsets[After] - offsets[i]);
            float requested = offsets[i] + Vector3.Dot(step, tangent) + .7f * balance;
            // Keep at least a quarter of each initial gap even at the wrap.
            float min = Math.Max(-limit, offsets[Before] - .75f * Left);
            float max = Math.Min(limit, offsets[After] + .75f * Right);
            return Math.Clamp(requested, min, max);
        }
    }

    internal const int MaxRelaxMm = 20;

    internal (float All, float Boundary) MaxShift(TempleMesh mesh)
    {
        float all = 0, boundary = 0;
        for (int i = 0; i < slides.Length; i++)
        {
            float d = Vector3.DistanceSquared(raw.Points[i], mesh.Points[i]);
            all = Math.Max(all, d);
            if (IsBoundary(i)) boundary = Math.Max(boundary, d);
        }
        return (MathF.Sqrt(all), MathF.Sqrt(boundary));
    }

    internal TempleMesh Relax(float limitMm, Action<TempleMesh>? progress = null, CancellationToken token = default)
    {
        if (limitMm <= 0) return raw;
        limitMm = Math.Min(MaxRelaxMm, limitMm);
        var points = raw.Points.ToArray();
        var offsets = new float[points.Length];
        var weights = new float[points.Length];
        var targets = new Vector3[points.Length];
        // Sliding edges need several passes to redistribute spacing around
        // a closed loop. Always start from the raw mesh when the limit changes.
        for (int pass = 0; pass < 80; pass++)
        {
            token.ThrowIfCancellationRequested();
            Array.Clear(targets);
            Array.Clear(weights);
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

                // E is squared distance to the best square divided by the
                // quad's squared radius sum S. The square accounts for 4|x|²
                // of S. Use the negative gradient of E + 5E², including the
                // derivative of the denominator, then normalize per vertex.
                float size = (points[a] - center).LengthSquared() + (points[b] - center).LengthSquared()
                    + (points[c] - center).LengthSquared() + (points[d] - center).LengthSquared();
                size = Math.Max(size, 1e-6f);
                float energy = Math.Clamp(1 - 4 * x.LengthSquared() / size, 0, 1);
                float weight = (1 + 10 * energy) / size;
                Apply(a, x); Apply(b, y); Apply(c, -x); Apply(d, -y);

                void Apply(int i, Vector3 ideal)
                {
                    targets[i] += weight * (ideal - (1 - energy) * (points[i] - center));
                    weights[i] += weight;
                }
            }
            for (int i = 0; i < points.Length; i++)
            {
                if (pinned[i]) continue; // Zero offsets also stop neighbors sliding past a pin.
                var step = .7f * targets[i] / weights[i];
                if (slides[i] is { } slide)
                {
                    float distance = slide.Offset(offsets, i, step, limitMm);
                    if (Move(points, i, slide.Loop.At(slide.Start + distance))) offsets[i] = distance;
                    continue;
                }
                var candidate = points[i] + Tangent(step, raw.Normals[i]);
                var offset = Limit(candidate - raw.Points[i], limitMm);
                Move(points, i, raw.Points[i] + offset);
            }
            Nose?.Advance(points);
            if (pass is 0 or 2 or 5 or 10 or 20 or 40) progress?.Invoke(new(raw, points.ToArray()));
        }
        return new(raw, points);
    }

    // The scan is an attraction target. A distant or isolated hit must
    // never replace a good vertex before the shape constraints can act.
    internal const float MaxTravel = 3;
    internal const float MaxStrain = .12f;

    internal FaceFit Fit(TempleMesh relaxed, Action<TempleMesh>? progress = null, CancellationToken token = default)
    {
        var rest = relaxed.Points;
        var points = rest.ToArray();
        var targets = new Vector3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            targets[i] = face.Closest(rest[i], 5) ?? rest[i];
        }

        var forces = new Vector3[points.Length];
        for (int pass = 0; pass < 16; pass++)
        {
            token.ThrowIfCancellationRequested();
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
            Nose?.Advance(points, fitting: true);
            if (pass is 0 or 1 or 3 or 7 or 15) progress?.Invoke(new(raw, points.ToArray()));
        }

        // Close only small remaining gaps. Every final move, including a
        // boundary adjustment, is subject to the same size and travel bounds.
        int outside = 0;
        for (int i = 0; i < points.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (face.Closest(points[i], .5f) is { } hit)
                Constrain(points, rest, i, hit);
            else outside++;
        }
        Nose?.Advance(points, fitting: true);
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

    internal TempleMesh Smooth(FaceFit fit, float amount, Action<TempleMesh>? progress = null, CancellationToken token = default)
    {
        if (amount <= 0) return fit.Mesh;
        if (!ReferenceEquals(lastFit, fit))
        {
            fullySmoothed = SmoothQuads(fit, progress, amount, token);
            lastFit = fit;
        }
        return amount >= 1 ? fullySmoothed! : Blend(fit, fullySmoothed!.Points, amount);
    }

    private TempleMesh Blend(FaceFit fit, Vector3[] smoothed, float amount)
    {
        var points = fit.Mesh.Points.ToArray();
        for (int i = 0; i < points.Length; i++)
        {
            if (IsBoundary(i)) continue;
            var target = Vector3.Lerp(points[i], smoothed[i], amount);
            Constrain(points, fit.Relaxed.Points, i, target);
        }
        return new(raw, points);
    }

    private TempleMesh SmoothQuads(FaceFit fit, Action<TempleMesh>? progress, float amount, CancellationToken token)
    {
        var points = fit.Mesh.Points.ToArray();
        var targets = new Vector3[points.Length];
        for (int pass = 0; pass < 5; pass++)
        {
            for (int i = 0; i < points.Length; i++)
            {
                if (IsBoundary(i)) continue;
                var sum = Vector3.Zero;
                foreach (int j in neighbors[i]) sum += points[j];
                var step = Tangent(sum / neighbors[i].Count - points[i], fit.Mesh.Normals[i]);
                targets[i] = points[i] + Limit(.45f * step, .5f);
            }
            for (int i = 0; i < points.Length; i++)
            {
                if (IsBoundary(i)) continue;
                token.ThrowIfCancellationRequested();
                var candidate = targets[i];
                // Do not jump back onto a distant surface after fitting.
                var local = face.Closest(candidate, .35f) ?? candidate;
                Constrain(points, fit.Relaxed.Points, i, local);
            }
            Nose?.Advance(points, fitting: true, smooth: true);
            if (pass < 4)
                progress?.Invoke(amount >= 1 ? new(raw, points.ToArray()) : Blend(fit, points, amount));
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

    private bool Move(Vector3[] points, int i, Vector3 candidate)
    {
        var old = points[i];
        points[i] = candidate;
        foreach (var quad in incident[i])
        {
            var (a, b, c, d) = quad;
            var p = raw.Points;
            if (Alignment(points, quad) > .1f &&
                Vector3.Dot(Vector3.Cross(points[c] - points[a], points[d] - points[b]),
                    Vector3.Cross(p[c] - p[a], p[d] - p[b])) > 0) continue;
            points[i] = old;
            return false;
        }
        return true;
    }
}
