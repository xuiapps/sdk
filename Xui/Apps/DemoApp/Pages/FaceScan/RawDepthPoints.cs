using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Deprojects registered TrueDepth pixels into the tracked head's millimeter coordinates.</summary>
public static class RawDepthPoints
{
    private const float HorizontalRadiusMm = 100;
    private const float UpperRadiusMm = 80, LowerRadiusMm = 60, EyeRadiusMm = 18;

    public static Vector3[] Read(ReadOnlySpan<float> depth, int width, int height, int stride,
        Vector2 referenceSize, Vector2 focal, Vector2 principal, Vector2 distortionCenter,
        ReadOnlySpan<float> inverseDistortion, Matrix4x4 cameraToHead, Vector3 leftEyeMm, Vector3 rightEyeMm)
    {
        var eyeMidpointMm = (leftEyeMm + rightEyeMm) / 2;
        var points = new List<Vector3>();
        var pixelScale = referenceSize / new Vector2(width, height);
        float maxRadius = Vector2.Max(distortionCenter, referenceSize - distortionCenter).Length();
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float z = depth[y * stride + x];
                if (!float.IsFinite(z) || z <= 0) continue;
                var pixel = new Vector2(x, y) * pixelScale;
                // Map each distorted source pixel to a rectilinear ray before unprojection.
                if (inverseDistortion.Length > 0 && maxRadius > 0)
                {
                    var offset = pixel - distortionCenter;
                    float index = Math.Min(1, offset.Length() / maxRadius) * (inverseDistortion.Length - 1);
                    int lower = (int)index, upper = Math.Min(lower + 1, inverseDistortion.Length - 1);
                    pixel += offset * float.Lerp(inverseDistortion[lower], inverseDistortion[upper], index - lower);
                }
                var ray = (pixel - principal) / focal;
                var head = Vector3.Transform(new Vector3(ray.X * z, -ray.Y * z, -z), cameraToHead) * 1000;
                var fromEyes = head - eyeMidpointMm;
                fromEyes.Y *= HorizontalRadiusMm / (fromEyes.Y > 0 ? UpperRadiusMm : LowerRadiusMm);
                if (fromEyes.LengthSquared() <= HorizontalRadiusMm * HorizontalRadiusMm &&
                    Vector3.DistanceSquared(head, leftEyeMm) > EyeRadiusMm * EyeRadiusMm &&
                    Vector3.DistanceSquared(head, rightEyeMm) > EyeRadiusMm * EyeRadiusMm)
                    points.Add(head);
            }
        }
        return points.ToArray();
    }
}
