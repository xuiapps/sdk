using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public static class CloudSmoothing
{
    public const int DefaultRadiusPixels = 6, MaxRadiusPixels = 8;
    private const float LayerToleranceMm = 5;

    public static (Vector3[][] Positions, float RmsShiftMm) ApplyAll(RawDepthShot[] shots, int radius,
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

    public static Vector3[] Apply(RawDepthShot shot, int radius, CancellationToken token = default,
        byte minimumWeight = 0)
    {
        var points = shot.Points;
        if (radius == 0 || points.Length == 0) return points;
        if (radius is < 0 or > MaxRadiusPixels) throw new ArgumentOutOfRangeException(nameof(radius));
        if (shot.Grid is not { } grid) return points;

        // A cell is addressed by the original depth pixel even if its measurement is far off the face.
        var depth = new float[grid.Width * grid.Height];
        for (int i = 0; i < points.Length; i++)
        {
            // Exclude weak samples before choosing the local depth layer or fitting the plane.
            if (shot.Weights[i] < minimumWeight) continue;
            float z = Vector3.Dot(points[i] - shot.Camera, grid.Forward);
            ref float cell = ref depth[grid.Pixels[i]];
            if (z > 0 && (cell == 0 || z < cell)) cell = z;
        }

        var kernel = new float[radius * 2 + 1];
        for (int d = -radius; d <= radius; d++)
            kernel[d + radius] = MathF.Exp(-2f * d * d / (radius * radius));
        var result = new Vector3[points.Length];
        Span<float> samples = stackalloc float[(2 * MaxRadiusPixels + 1) * (2 * MaxRadiusPixels + 1)];
        for (int i = 0; i < points.Length; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            if (shot.Weights[i] < minimumWeight) { result[i] = points[i]; continue; }
            var ray = points[i] - shot.Camera;
            float original = Vector3.Dot(ray, grid.Forward);
            int pixel = grid.Pixels[i], cx = pixel % grid.Width, cy = pixel / grid.Width;
            int x0 = Math.Max(0, cx - radius), x1 = Math.Min(grid.Width - 1, cx + radius);
            int y0 = Math.Max(0, cy - radius), y1 = Math.Min(grid.Height - 1, cy + radius);
            float guide = original;
            int supporting = 0;
            for (int y = Math.Max(y0, cy - 1); y <= Math.Min(y1, cy + 1); y++)
            for (int x = Math.Max(x0, cx - 1); x <= Math.Min(x1, cx + 1); x++)
            {
                float z = depth[y * grid.Width + x];
                if ((x != cx || y != cy) && z > 0 && Math.Abs(z - original) <= 3) supporting++;
            }
            // Keep a locally corroborated edge. Otherwise let the observed window choose the layer.
            if (supporting < 2)
            {
                int count = 0;
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float z = depth[y * grid.Width + x];
                    if (z > 0) samples[count++] = z;
                }
                if (count < 3 || !(original > 0)) { result[i] = points[i]; continue; }
                samples[..count].Sort();
                guide = samples[count / 2];
            }

            // Gaussian local linear regression avoids tilting a sloped face patch near a hole.
            // Inverse axial depth is affine in rectified pixel coordinates on a physical plane.
            float w = 0, sx = 0, sy = 0, sz = 0, xx = 0, xy = 0, yy = 0, xz = 0, yz = 0;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float z = depth[y * grid.Width + x];
                if (z <= 0 || Math.Abs(z - guide) > LayerToleranceMm) continue;
                int dx = x - cx, dy = y - cy;
                float weight = kernel[dx + radius] * kernel[dy + radius];
                float v = (guide - z) / z; // guide / z - 1, centered for numerical precision.
                w += weight;
                sx += weight * dx; sy += weight * dy; sz += weight * v;
                xx += weight * dx * dx; xy += weight * dx * dy; yy += weight * dy * dy;
                xz += weight * dx * v; yz += weight * dy * v;
            }
            if (w == 0) { result[i] = points[i]; continue; }
            float intercept = sz / w;
            float a = xx - sx * sx / w, b = xy - sx * sy / w, c = yy - sy * sy / w;
            float det = a * c - b * b;
            if (det > 1e-5f * (a + c) * (a + c))
            {
                float d = xz - sx * intercept, e = yz - sy * intercept;
                intercept -= (sx * (c * d - b * e) + sy * (a * e - b * d)) / (det * w);
            }
            float filtered = Math.Clamp(guide / (1 + intercept), guide - LayerToleranceMm, guide + LayerToleranceMm);
            result[i] = points[i] + ray * ((filtered - original) / original);
        }
        return result;
    }
}
