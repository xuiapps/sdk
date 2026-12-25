using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Local weighted plane fits in the eye frame, queried along its forward axis.</summary>
internal sealed class MaskSurface
{
    private const float Cell = 2;
    private struct Sample
    {
        public Vector3 Position, Normal, CloudPosition;
        public float Weight;
        public int Count, CloudCount;
    }

    private readonly Dictionary<(int X, int Y, int Z), Sample> cells = new();
    private static int Bin(float value) => (int)MathF.Floor(value / Cell);

    public void Add(Vector3 position, Vector3 normal, float weight)
    {
        var key = (Bin(position.X), Bin(position.Y), Bin(position.Z));
        cells.TryGetValue(key, out var s);
        s.CloudPosition += position;
        s.CloudCount++;
        if (weight > .05f)
        {
            s.Position += position * weight;
            s.Normal += normal * weight;
            s.Weight += weight;
            s.Count++;
        }
        cells[key] = s;
    }

    public IEnumerable<(Vector3 Point, float Weight)> Observations(bool lowConfidence)
    {
        foreach (var s in cells.Values)
        {
            if (lowConfidence && s.Count == 0) yield return (s.CloudPosition / s.CloudCount, 1);
            if (!lowConfidence && s.Count > 0) yield return (s.Position / s.Weight, s.Weight / s.Count);
        }
    }

    // At the temple, skin can turn directly back so several depths have the same X.
    // Order nearby observations around the head in the XZ plane to retain that turn.
    public Vector3[][] TempleSection(float halfEyeSpan, CancellationToken token)
    {
        const float band = 8, binDegrees = 2, maxJoinMm = 7;
        var pivot = new Vector3(0, 0, -halfEyeSpan);
        var bins = new Dictionary<int, List<Vector3>>();
        foreach (var cell in cells.Values)
        {
            var p = cell.CloudPosition / cell.CloudCount;
            if (Math.Abs(p.Y) > band || Math.Abs(p.X) < halfEyeSpan - Cell) continue;
            p.Y = 0;
            float degrees = MathF.Atan2(p.X, p.Z - pivot.Z) * (180 / MathF.PI);
            int bin = (int)MathF.Round(degrees / binDegrees);
            if (!bins.TryGetValue(bin, out var samples)) bins.Add(bin, samples = []);
            samples.Add(p);
        }

        var runs = new List<Vector3[]>();
        var run = new List<Vector3>();
        int previous = 0;
        foreach (var (index, samples) in bins.OrderBy(b => b.Key))
        {
            token.ThrowIfCancellationRequested();
            if (samples.Count < 2) continue;
            samples.Sort((a, b) => Vector3.DistanceSquared(a, pivot).CompareTo(Vector3.DistanceSquared(b, pivot)));
            var p = (samples[(samples.Count - 1) / 2] + samples[samples.Count / 2]) / 2;
            if (run.Count > 0 && (index - previous > 2 || Vector3.DistanceSquared(run[^1], p) > maxJoinMm * maxJoinMm))
            {
                runs.Add(run.ToArray());
                run.Clear();
            }
            run.Add(p);
            previous = index;
        }
        if (run.Count > 0) runs.Add(run.ToArray());
        return runs.ToArray();
    }

    public Vector3? AverageNearRay(Vector3 origin, Vector3 direction, float reach = float.PositiveInfinity)
    {
        return AverageNearby(p =>
        {
            var delta = p - origin;
            float along = Vector3.Dot(delta, direction);
            if (along <= 0 || along > reach) return (float.PositiveInfinity, along);
            return ((delta - along * direction).LengthSquared(), along);
        });
    }

    // One vote per occupied 2 mm voxel, independent of capture weight and shot count.
    // Rank chooses the surface branch; error sets the bandwidth and averaging weight.
    public Vector3? AverageNearby(Func<Vector3, (float ErrorSquared, float Rank)> locate)
    {
        const float maxRadius = 12;
        var candidates = new List<(Vector3 Point, float ErrorSquared, float Rank)>();
        foreach (var cell in cells.Values)
        {
            var p = cell.CloudPosition / cell.CloudCount;
            var (error, rank) = locate(p);
            if (error < maxRadius * maxRadius) candidates.Add((p, error, rank));
        }
        candidates.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) :
            a.ErrorSquared.CompareTo(b.ErrorSquared));

        var group = new List<int>();
        var visited = new bool[candidates.Count];
        foreach (float radius in (ReadOnlySpan<float>)[5, 8, maxRadius])
        {
            float radiusSquared = radius * radius;
            float link = radius == 5 ? 4 : radius / 2;
            Array.Clear(visited);
            for (int i = 0; i < candidates.Count; i++)
            {
                if (visited[i] || candidates[i].ErrorSquared >= radiusSquared) continue;
                group.Clear();
                group.Add(i);
                visited[i] = true;
                for (int j = 0; j < group.Count; j++)
                {
                    var p = candidates[group[j]].Point;
                    for (int k = i + 1; k < candidates.Count; k++)
                    {
                        if (visited[k] || candidates[k].ErrorSquared >= radiusSquared ||
                            Vector3.DistanceSquared(p, candidates[k].Point) > link * link) continue;
                        visited[k] = true;
                        group.Add(k);
                    }
                }
                if (group.Count < 3) continue;

                // Preserve the original narrow nose-wall centroid. For wider searches,
                // average a compact patch so long connected sheets cannot pull it away.
                foreach (int seed in group)
                {
                    Vector3 sum = default;
                    float total = 0;
                    int count = 0;
                    foreach (int index in group)
                    {
                        var sample = candidates[index];
                        if (radius > 5 && Vector3.DistanceSquared(candidates[seed].Point, sample.Point) > 49) continue;
                        float kernel = 1 - sample.ErrorSquared / radiusSquared;
                        float weight = kernel * kernel;
                        sum += sample.Point * weight;
                        total += weight;
                        count++;
                    }
                    if (count >= 3) return sum / total;
                }
            }
        }
        return null;
    }

    // Intersect the bidirectional mesh normal with a small patch of oriented cloud samples.
    // Use the nearest depth layer and retain raw observations at grazing angles.
    public Vector3? ProjectNormal(Vector3 origin, Vector3 normal, float reach)
    {
        if (normal.LengthSquared() < .5f) return null;
        const float radius = 4;
        var extent = Vector3.Abs(normal) * reach + new Vector3(radius);
        var lo = origin - extent;
        var hi = origin + extent;
        var hits = new List<(float Depth, float Weight)>();
        float nearest = float.PositiveInfinity, layer = 0;
        for (int x = Bin(lo.X); x <= Bin(hi.X); x++)
        for (int y = Bin(lo.Y); y <= Bin(hi.Y); y++)
        for (int z = Bin(lo.Z); z <= Bin(hi.Z); z++)
        {
            if (!cells.TryGetValue((x, y, z), out var cell)) continue;
            var p = cell.Count > 0 ? cell.Position / cell.Weight : cell.CloudPosition / cell.CloudCount;
            var delta = p - origin;
            float depth = Vector3.Dot(delta, normal);
            float radial = (delta - normal * depth).LengthSquared();
            if (radial >= radius * radius || Math.Abs(depth) > reach) continue;
            if (cell.Normal.LengthSquared() > 1e-8f)
            {
                var n = Vector3.Normalize(cell.Normal);
                float alignment = Vector3.Dot(n, normal);
                if (Math.Abs(alignment) > .4f) depth = Vector3.Dot(delta, n) / alignment;
            }
            if (Math.Abs(depth) > reach) continue;
            float kernel = 1 - radial / (radius * radius);
            float confidence = cell.Count > 0 ? cell.Weight / cell.Count : .1f;
            hits.Add((depth, kernel * kernel * confidence));
            float score = depth * depth + radial;
            if (score < nearest) { nearest = score; layer = depth; }
        }
        float weight = 0, depthSum = 0;
        int count = 0;
        foreach (var hit in hits)
        {
            if (Math.Abs(hit.Depth - layer) > 4) continue;
            weight += hit.Weight;
            depthSum += hit.Weight * hit.Depth;
            count++;
        }
        return count >= 3 && weight > 0 ? origin + normal * (depthSum / weight) : null;
    }
}
