using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Fuse three observations on the first frame's rectified depth pixel grid.</summary>
public sealed class RawDepthBurst
{
    public const int FrameCount = 3;
    private readonly float[][] planes = [[], [], []];
    private Matrix4x4 referencePose, headToReference;
    private Vector2 focal, principal;
    private Vector3 leftEye, rightEye;
    private CaptureAngle angle;
    private int width, height;
    private double lastTime;
    public int Count { get; private set; }

    public void Reset() => Count = 0;

    public RawDepthShot? Add(ReadOnlySpan<float> depth, int w, int h, int stride, Vector2 referenceSize,
        Vector2 sourceFocal, Vector2 sourcePrincipal, Vector2 lensCenter, ReadOnlySpan<float> distortion,
        Matrix4x4 cameraToHead, Vector3 left, Vector3 right, CaptureAngle currentAngle, double timestamp)
    {
        if (Count > 0 && timestamp == lastTime) return null;
        if (Count > 0 && (w != width || h != height || timestamp < lastTime || timestamp - lastTime > .35 ||
            Vector3.DistanceSquared(cameraToHead.Translation, referencePose.Translation) > .008f * .008f ||
            Math.Abs(Quaternion.Dot(Quaternion.CreateFromRotationMatrix(cameraToHead),
                Quaternion.CreateFromRotationMatrix(referencePose))) < MathF.Cos(MathF.PI / 180)))
            Reset();

        var scale = referenceSize / new Vector2(w, h);
        if (Count == 0)
        {
            if (!Matrix4x4.Invert(cameraToHead, out headToReference)) return null;
            referencePose = cameraToHead;
            (width, height) = (w, h);
            focal = sourceFocal / scale;
            principal = sourcePrincipal / scale;
            (leftEye, rightEye, angle) = (left, right, currentAngle);
        }
        lastTime = timestamp;
        int length = checked(w * h);
        if (planes[Count].Length != length) planes[Count] = new float[length];
        else Array.Clear(planes[Count]);
        var plane = planes[Count];
        var toReference = cameraToHead * headToReference;
        float maxRadius = Vector2.Max(lensCenter, referenceSize - lensCenter).Length();
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float z = depth[y * stride + x];
            if (!float.IsFinite(z) || z <= 0) continue;
            var p = RawDepthPoints.Deproject(x, y, z, scale, sourceFocal, sourcePrincipal, lensCenter, maxRadius, distortion);
            p = Vector3.Transform(p, toReference);
            float distance = -p.Z;
            if (distance <= 0) continue;
            int u = (int)MathF.Round(principal.X + focal.X * p.X / distance);
            int v = (int)MathF.Round(principal.Y - focal.Y * p.Y / distance);
            if ((uint)u >= w || (uint)v >= h) continue;
            ref float nearest = ref plane[v * w + u];
            if (nearest == 0 || distance < nearest) nearest = distance;
        }

        if (++Count < FrameCount) return null;
        Reset();
        for (int i = 0; i < length; i++)
            plane[i] = Consensus(planes[0][i], planes[1][i], plane[i]);
        return RawDepthPoints.Read(plane, w, h, w, new(w, h), focal, principal, default, [],
            referencePose, leftEye, rightEye, angle);
    }

    private static float Consensus(float a, float b, float c)
    {
        // Zero marks a missing measurement. Require support from at least two different frames.
        const float tolerance = .003f;
        if (a > b) (a, b) = (b, a);
        if (b > c) (b, c) = (c, b);
        if (a > b) (a, b) = (b, a);
        if (b == 0) return 0;
        if (a > 0 && c - a <= tolerance) return (a + b + c) / 3;
        float lower = a > 0 ? b - a : float.PositiveInfinity;
        float upper = c - b;
        if (Math.Min(lower, upper) > tolerance) return 0;
        return lower < upper ? (a + b) / 2 : (b + c) / 2;
    }
}
