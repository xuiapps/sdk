using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public static class CloudSmoothing
{
    public const float DefaultRadiusMm = 2, MaxRadiusMm = 8;

    private sealed class Cell
    {
        public Vector3 Mean;
        public int Count;
        public Vector3 Normal, Anchor;
    }

    private struct PlaneFit
    {
        private float weight, xx, xy, yy, xz, yz;
        private Vector3 sum;

        public void Add(Vector3 p, float w)
        {
            weight += w;
            sum += w * p;
            xx += w * p.X * p.X;
            xy += w * p.X * p.Y;
            yy += w * p.Y * p.Y;
            xz += w * p.X * p.Z;
            yz += w * p.Y * p.Z;
        }

        public bool Solve(out Vector3 center, out Vector3 normal)
        {
            center = sum / weight;
            float a = xx - sum.X * center.X, b = xy - sum.X * center.Y, c = yy - sum.Y * center.Y;
            float d = xz - sum.X * center.Z, e = yz - sum.Y * center.Z;
            float det = a * c - b * b;
            normal = default;
            if (det <= 1e-5f * (a + c) * (a + c) || det <= 0) return false;
            normal = Vector3.Normalize(new((b * e - c * d) / det, (b * d - a * e) / det, 1));
            return true;
        }
    }

    public static (Vector3[][] Positions, float RmsShiftMm) ApplyAll(RawDepthShot[] shots, float radius,
        CancellationToken token = default)
    {
        var clouds = new Vector3[shots.Length][];
        double squared = 0;
        long count = 0;
        for (int i = 0; i < shots.Length; i++)
        {
            var original = shots[i].Points;
            var moved = clouds[i] = Apply(shots[i], radius, token);
            count += original.Length;
            for (int j = 0; j < original.Length; j++)
                squared += Vector3.DistanceSquared(original[j], moved[j]);
        }
        return (clouds, (float)Math.Sqrt(squared / Math.Max(count, 1)));
    }

    public static Vector3[] Apply(RawDepthShot shot, float radius, CancellationToken token = default)
    {
        var points = shot.Points;
        if (radius == 0 || points.Length == 0) return points;
        if (!(radius > 0 && radius <= MaxRadiusMm)) throw new ArgumentOutOfRangeException(nameof(radius));

        // Measure the neighborhood across the visible face. A depth spike still has neighbors.
        var z = shot.ToCamera;
        var x = Vector3.Normalize(Vector3.Cross(Math.Abs(z.Y) < .99f ? Vector3.UnitY : Vector3.UnitX, z));
        var y = Vector3.Cross(z, x);
        const int binsPerRadius = 4;
        float scale = binsPerRadius / radius;
        var cells = new Dictionary<(int, int), Cell>();
        var owners = new Cell[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            if ((i & 511) == 0) token.ThrowIfCancellationRequested();
            var p = points[i] - shot.Center;
            Vector3 local = new(Vector3.Dot(p, x), Vector3.Dot(p, y), Vector3.Dot(p, z));
            var key = ((int)MathF.Floor(local.X * scale), (int)MathF.Floor(local.Y * scale));
            if (!cells.TryGetValue(key, out var cell)) cells.Add(key, cell = new());
            cell.Mean += local;
            cell.Count++;
            owners[i] = cell;
        }
        foreach (var cell in cells.Values) cell.Mean /= cell.Count;

        // Fit one local plane per small cell. Density-weighted centroids bound the cost
        // at large radii on full-resolution captures. Reweight residuals once to limit spikes.
        var neighbors = new List<(Vector3 Offset, float Weight)>(81);
        foreach (var ((cx, cy), cell) in cells)
        {
            token.ThrowIfCancellationRequested();
            neighbors.Clear();
            float minDepth = 0, maxDepth = 0;
            PlaneFit fit = default;
            for (int dy = -binsPerRadius; dy <= binsPerRadius; dy++)
            for (int dx = -binsPerRadius; dx <= binsPerRadius; dx++)
            {
                if (!cells.TryGetValue((cx + dx, cy + dy), out var neighbor)) continue;
                var offset = neighbor.Mean - cell.Mean;
                float r2 = (offset.X * offset.X + offset.Y * offset.Y) / (radius * radius);
                if (r2 > 1) continue;
                float weight = neighbor.Count * MathF.Exp(-2 * r2);
                neighbors.Add((offset, weight));
                fit.Add(offset, weight);
                minDepth = Math.Min(minDepth, offset.Z);
                maxDepth = Math.Max(maxDepth, offset.Z);
            }
            // Across an occlusion, keep the cell's own layer when several cells support it.
            // A lone spike has no such layer and is projected back toward surrounding samples.
            if (maxDepth - minDepth > 5)
            {
                neighbors.Sort((a, b) => a.Offset.Z.CompareTo(b.Offset.Z));
                int first = 0, last = neighbors.Count;
                for (int j = 1; j < neighbors.Count; j++)
                {
                    if (neighbors[j].Offset.Z - neighbors[j - 1].Offset.Z <= 5) continue;
                    if (neighbors[j].Offset.Z <= 0) first = j;
                    else { last = j; break; }
                }
                if (last - first >= 3 && last - first < neighbors.Count)
                {
                    neighbors.RemoveRange(last, neighbors.Count - last);
                    neighbors.RemoveRange(0, first);
                    fit = default;
                    foreach (var (offset, weight) in neighbors) fit.Add(offset, weight);
                }
            }
            if (!fit.Solve(out var center, out var normal)) continue;
            PlaneFit robust = default;
            foreach (var (offset, weight) in neighbors)
            {
                float residual = Math.Abs(Vector3.Dot(offset - center, normal));
                robust.Add(offset, weight / Math.Max(1, residual)); // Huber transition at 1 mm.
            }
            if (!robust.Solve(out center, out normal)) continue;
            center += cell.Mean;
            cell.Anchor = shot.Center + x * center.X + y * center.Y + z * center.Z;
            cell.Normal = x * normal.X + y * normal.Y + z * normal.Z;
        }

        var result = new Vector3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            if ((i & 511) == 0) token.ThrowIfCancellationRequested();
            var cell = owners[i];
            result[i] = points[i] + cell.Normal * Vector3.Dot(cell.Anchor - points[i], cell.Normal);
        }
        return result;
    }
}
