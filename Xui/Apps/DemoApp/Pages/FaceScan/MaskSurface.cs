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

    public MaskVertex Fit(Vector3 guide, bool nose)
    {
        float radius = nose ? 4 : 7;
        const float reach = 25;
        var neighbors = new List<(Vector3 Delta, Vector3 Normal, float Weight)>();
        float closest = float.PositiveInfinity, nearestXY = float.PositiveInfinity;
        Vector3 reference = default, referenceNormal = default;
        for (int x = Bin(guide.X - radius); x <= Bin(guide.X + radius); x++)
        for (int y = Bin(guide.Y - radius); y <= Bin(guide.Y + radius); y++)
        for (int z = Bin(guide.Z - reach); z <= Bin(guide.Z + reach); z++)
        {
            if (!cells.TryGetValue((x, y, z), out var s) || s.Normal.LengthSquared() < 1e-8f) continue;
            var d = s.Position / s.Weight - guide;
            float xy = d.X * d.X + d.Y * d.Y;
            if (xy >= radius * radius || Math.Abs(d.Z) > reach) continue;
            float kernel = 1 - xy / (radius * radius);
            var n = Vector3.Normalize(s.Normal);
            neighbors.Add((d, n, kernel * kernel * s.Weight / s.Count));
            float score = xy + .12f * d.Z * d.Z;
            if (score >= closest) continue;
            closest = score;
            reference = d;
            referenceNormal = n;
        }

        // Fit dz = a*dx + b*dy + c. Restrict the fit to one local surface sheet.
        float w = 0, xx = 0, xySum = 0, yy = 0, xz = 0, yz = 0;
        var sum = Vector3.Zero;
        foreach (var (d, n, weight) in neighbors)
        {
            if (Vector3.Dot(n, referenceNormal) < .55f ||
                Math.Abs(Vector3.Dot(d - reference, referenceNormal)) > (nose ? 3 : 5)) continue;
            w += weight;
            sum += weight * d;
            xx += weight * d.X * d.X;
            xySum += weight * d.X * d.Y;
            yy += weight * d.Y * d.Y;
            xz += weight * d.X * d.Z;
            yz += weight * d.Y * d.Z;
            nearestXY = Math.Min(nearestXY, d.X * d.X + d.Y * d.Y);
        }
        if (w < .6f || nearestXY > radius * radius / 4) return new(guide, false);
        var mean = sum / w;
        xx = xx / w - mean.X * mean.X;
        xySum = xySum / w - mean.X * mean.Y;
        yy = yy / w - mean.Y * mean.Y;
        xz = xz / w - mean.X * mean.Z;
        yz = yz / w - mean.Y * mean.Z;
        float determinant = xx * yy - xySum * xySum;
        if (determinant < .15f) return new(guide, false);
        float a = (yy * xz - xySum * yz) / determinant;
        float b = (xx * yz - xySum * xz) / determinant;
        float shift = mean.Z - a * mean.X - b * mean.Y;
        return Math.Abs(shift) <= reach ? new(guide with { Z = guide.Z + shift }, true) : new(guide, false);
    }
}
