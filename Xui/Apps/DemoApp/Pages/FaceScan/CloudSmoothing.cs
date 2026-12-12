using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public static class CloudSmoothing
{
    public const float DefaultRadiusMm = 2, MaxRadiusMm = 8;

    // The squared spatial and depth terms below sum to at most 5.125.
    private static readonly float[] Kernel = Enumerable.Range(0, 1313).Select(i => MathF.Exp(-i / 256f)).ToArray();

    public static Vector3[] Apply(RawDepthShot shot, float radius, CancellationToken token = default)
    {
        var points = shot.Points;
        if (radius == 0 || points.Length == 0) return points;
        if (!(radius > 0 && radius <= MaxRadiusMm)) throw new ArgumentOutOfRangeException(nameof(radius));
        var cells = new Dictionary<(int, int, int), List<int>>();
        for (int i = 0; i < points.Length; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            var bin = points[i] / radius;
            var key = ((int)MathF.Floor(bin.X), (int)MathF.Floor(bin.Y), (int)MathF.Floor(bin.Z));
            if (!cells.TryGetValue(key, out var indices)) cells.Add(key, indices = []);
            indices.Add(i);
        }

        // Truncated spatial Gaussian (sigma = radius / 2), with a depth range kernel.
        // Shift along the viewing direction so the filter does not contract the outline.
        var axis = shot.ToCamera;
        var result = new Vector3[points.Length];
        var neighbors = new List<int>();
        float radiusSquared = radius * radius;
        float spatialScale = 512 / radiusSquared;
        foreach (var ((x, y, z), indices) in cells)
        {
            token.ThrowIfCancellationRequested();
            neighbors.Clear();
            for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (cells.TryGetValue((x + dx, y + dy, z + dz), out var adjacent)) neighbors.AddRange(adjacent);
            foreach (int i in indices)
            {
                if ((i & 63) == 0) token.ThrowIfCancellationRequested();
                float shift = 0, sum = 0;
                foreach (int j in neighbors)
                {
                    var delta = points[j] - points[i];
                    float distance = delta.LengthSquared();
                    if (distance > radiusSquared) continue;
                    float depth = Vector3.Dot(delta, axis);
                    if (Math.Abs(depth) > 5) continue;
                    float weight = Kernel[(int)MathF.Round(spatialScale * distance + 32 * depth * depth)];
                    shift += depth * weight;
                    sum += weight;
                }
                result[i] = points[i] + axis * (shift / sum);
            }
        }
        return result;
    }
}
