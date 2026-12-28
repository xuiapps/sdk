using System.Numerics;
using System.Buffers;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Depth image address for each retained point, plus its camera depth axis in head coordinates.</summary>
public sealed record DepthPixelGrid(int Width, int Height, int[] Pixels, Vector3 Forward, bool Estimated = false);

/// <summary>One unaligned snapshot with capture-time geometry in head coordinates (millimeters).</summary>
public sealed class RawDepthShot(Vector3[] points, Vector3[] normals, Vector3 leftEye, Vector3 rightEye,
    Vector3 camera, CaptureAngle angle, byte[]? support = null, DepthPixelGrid? grid = null)
{
    public DepthPixelGrid? Grid { get; } = grid;
    public Vector3[] Points { get; } = points;
    public uint[]? Colors { get; internal set; }
    public Vector3[] Normals { get; } = normals;
    public Vector3 LeftEye { get; } = leftEye;
    public Vector3 RightEye { get; } = rightEye;
    public Vector3 Camera { get; } = camera;
    public Vector3 Center => (LeftEye + RightEye) / 2;
    public Vector3 ToCamera => Vector3.Normalize(Camera - Center);
    public CaptureAngle Angle { get; } = angle;
    public byte[] NeighborhoodSupport { get; } = support ?? Enumerable.Repeat(byte.MaxValue, points.Length).ToArray();
    public byte[] Weights { get; } = RawDepthPoints.Weights(points, normals, leftEye, rightEye, camera, support, angle);
}

/// <summary>Deprojects registered TrueDepth pixels into the tracked head's millimeter coordinates.</summary>
public static class RawDepthPoints
{
    internal const float HorizontalRadiusMm = 110;
    private const float UpperRadiusMm = HorizontalRadiusMm * .8f, LowerRadiusMm = HorizontalRadiusMm * .6f;

    internal static float EllipticalRadiusSquared(Vector3 fromEyes)
    {
        fromEyes.Y *= HorizontalRadiusMm / (fromEyes.Y > 0 ? UpperRadiusMm : LowerRadiusMm);
        return fromEyes.LengthSquared();
    }

    public static byte[] Weights(Vector3[] points, Vector3[] normals, Vector3 leftEye, Vector3 rightEye,
        Vector3 camera, byte[]? support = null, CaptureAngle angle = default)
    {
        static float Smooth(float x)
        {
            x = Math.Clamp(x, 0, 1);
            return x * x * (3 - 2 * x);
        }
        var weights = new byte[points.Length];
        var midpoint = (leftEye + rightEye) / 2;
        var side = RawCaptureSet.Target(angle) ?? 0;
        var towardCameraSide = (rightEye - leftEye) * Math.Sign(side);
        // A computed midpoint can differ by a few floating-point units under rotation.
        float midlineTolerance = .0001f * towardCameraSide.Length();
        for (int i = 0; i < points.Length; i++)
        {
            // Keep the far half for registration and fallback, with zero confidence.
            if (side != 0 && Vector3.Dot(points[i] - midpoint, towardCameraSide) < -midlineTolerance) continue;
            float eyeDistance = MathF.Sqrt(Math.Min(Vector3.DistanceSquared(points[i], leftEye),
                Vector3.DistanceSquared(points[i], rightEye)));
            var toCamera = Vector3.Normalize(camera - points[i]);
            float cosine = Vector3.Dot(normals[i], toCamera);
            if (!float.IsFinite(cosine) || cosine <= 0) continue;
            float elevation = MathF.Asin(Math.Clamp(cosine, 0, 1)) * (180 / MathF.PI);
            float weight = Smooth((eyeDistance - 18) / 2) * Smooth((elevation - 20) / 20);
            weights[i] = (byte)MathF.Round((support?[i] ?? 255) * weight);
        }
        return weights;
    }

    public static RawDepthShot Read(ReadOnlySpan<float> depth, int width, int height, int stride,
        Vector2 referenceSize, Vector2 focal, Vector2 principal, Vector2 distortionCenter,
        ReadOnlySpan<float> inverseDistortion, Matrix4x4 cameraToHead, Vector3 leftEyeMm, Vector3 rightEyeMm, CaptureAngle angle = default, int step = 1)
    {
        var eyeMidpointMm = (leftEyeMm + rightEyeMm) / 2;
        int columns = (width + step - 1) / step, rows = (height + step - 1) / step;
        var grid = ArrayPool<Vector3>.Shared.Rent(columns * rows);
        try
        {
            var indices = new List<int>();
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var pixelScale = referenceSize / new Vector2(width, height);
            float maxRadius = Vector2.Max(distortionCenter, referenceSize - distortionCenter).Length();
            for (int y = 0; y < height; y += step)
            {
                for (int x = 0; x < width; x += step)
                {
                    float z = depth[y * stride + x];
                    int indexInGrid = y / step * columns + x / step;
                    grid[indexInGrid] = default;
                    if (!float.IsFinite(z) || z <= 0) continue;
                    grid[indexInGrid] = Deproject(x, y, z, pixelScale, focal, principal,
                        distortionCenter, maxRadius, inverseDistortion);
                }
            }
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    int i = y * columns + x;
                    var p = grid[i];
                    if (p.Z == 0) continue;
                    var head = Vector3.Transform(p, cameraToHead) * 1000;
                    var fromEyes = head - eyeMidpointMm;
                    if (EllipticalRadiusSquared(fromEyes) > HorizontalRadiusMm * HorizontalRadiusMm) continue;
                    indices.Add(i);
                    // Estimate the normal in the organized depth frame. Never bridge a depth step.
                    int span = step == 1 ? 2 : 1;
                    var dx = Tangent(p, grid[y * columns + Math.Max(0, x - span)], grid[y * columns + Math.Min(columns - 1, x + span)]);
                    var dy = Tangent(p, grid[Math.Max(0, y - span) * columns + x], grid[Math.Min(rows - 1, y + span) * columns + x]);
                    var n = Vector3.Cross(dy, dx);
                    if (n.LengthSquared() > 1e-20f)
                    {
                        if (Vector3.Dot(n, -p) < 0) n = -n;
                        n = Vector3.Normalize(Vector3.TransformNormal(n, cameraToHead));
                    }
                    else n = default;
                    points.Add(head);
                    normals.Add(n);
                }
            }
            // Use only samples retained by the capture crop. Zero is an unobserved cell.
            var depths = new float[columns * rows];
            foreach (int i in indices) depths[i] = -grid[i].Z * 1000;
            var support = new byte[indices.Count];
            for (int j = 0; j < indices.Count; j++)
            {
                int i = indices[j];
                support[j] = NeighborhoodWeight(depths, columns, rows, i % columns, i / columns);
            }
            return new(points.ToArray(), normals.ToArray(), leftEyeMm, rightEyeMm, cameraToHead.Translation * 1000, angle, support,
                new(columns, rows, indices.ToArray(), Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, cameraToHead))));
        }
        finally { ArrayPool<Vector3>.Shared.Return(grid, clearArray: true); }
    }

    internal static byte NeighborhoodWeight(float[] depths, int width, int height, int cx, int cy)
    {
        float center = depths[cy * width + cx];
        int missing = 0;
        for (int y = cy - 3; y <= cy + 3; y++)
        for (int x = cx - 3; x <= cx + 3; x++)
        {
            float depth = (uint)x < width && (uint)y < height ? depths[y * width + x] : 0;
            if ((depth == 0 || Math.Abs(depth - center) > 5) && ++missing == 8) return 0;
        }
        return (byte)MathF.Round(255 * (1 - missing / 8f));
    }

    internal static Vector3 Deproject(int x, int y, float z, Vector2 pixelScale, Vector2 focal,
        Vector2 principal, Vector2 distortionCenter, float maxRadius, ReadOnlySpan<float> inverseDistortion)
    {
        var pixel = new Vector2(x, y) * pixelScale;
        if (inverseDistortion.Length > 0 && maxRadius > 0)
        {
            var offset = pixel - distortionCenter;
            float index = Math.Min(1, offset.Length() / maxRadius) * (inverseDistortion.Length - 1);
            int lower = (int)index, upper = Math.Min(lower + 1, inverseDistortion.Length - 1);
            pixel += offset * float.Lerp(inverseDistortion[lower], inverseDistortion[upper], index - lower);
        }
        var ray = (pixel - principal) / focal;
        return new(ray.X * z, -ray.Y * z, -z);
    }

    private static Vector3 Tangent(Vector3 center, Vector3 before, Vector3 after)
    {
        if (before.Z == 0 || Math.Abs(before.Z - center.Z) > .005f) before = center;
        if (after.Z == 0 || Math.Abs(after.Z - center.Z) > .005f) after = center;
        return after - before;
    }
}
