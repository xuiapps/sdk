using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Head-space plane with local millimeters measured toward the nose and upward.</summary>
public readonly record struct LensPlane(Vector3 Pupil, Vector3 Center, Vector3 Inward, Vector3 Up)
{
    public Vector3 ToHead(Vector2 point) => Center + Inward * point.X + Up * point.Y;
}

/// <summary>Both lenses use one profile, reflected about the midpoint between the eyes.</summary>
public sealed class LensPlan
{
    public const int RayCount = 12;
    private const float ClearanceMm = 2;
    public LensPlane Left { get; }
    public LensPlane Right { get; }
    public Vector2[] Controls { get; } = new Vector2[RayCount];
    public bool HasOutline => Controls[0] != Vector2.Zero;

    public LensPlan(FaceGeometryPlan face, Vector3[][] positions, Matrix4x4[] alignments,
        float downDegrees, float distanceMm)
    {
        float pitch = downDegrees * MathF.PI / 180;
        var (sin, cos) = MathF.SinCos(pitch);
        var gaze = face.Forward * cos - face.Up * sin;
        var up = face.Up * cos + face.Forward * sin;
        LensPlane Plane(EyeLandmark eye, Vector3 inward)
        {
            var pupil = eye.Center + gaze * EyeLandmark.RadiusMm;
            return new(pupil, pupil + gaze * distanceMm, inward, up);
        }
        Left = Plane(face.LeftEye, face.Across);
        Right = Plane(face.RightEye, -face.Across);
        float halfIpd = Vector3.Dot(Right.Center - Left.Center, face.Across) / 2;
        if (!(halfIpd > 0)) return;
        Span<Vector2> directions = stackalloc Vector2[RayCount];
        Span<float> limits = stackalloc float[RayCount];
        for (int i = 0; i < RayCount; i++)
        {
            var (x, y) = MathF.SinCos(i * MathF.Tau / RayCount);
            directions[i] = new(x, y);
            float horizontal = x > 0 ? halfIpd : 30;
            limits[i] = 1 / new Vector2(x / horizontal, y / 25).Length();
        }

        // Use the same smoothed samples and rigid transforms as the viewer,
        // including low-weight samples near the nose and brow.
        for (int i = 0; i < positions.Length; i++)
        foreach (var sample in positions[i])
        {
            var p = face.Origin + Vector3.Transform(sample - face.Origin, alignments[i]);
            ClipRays(p - Left.Center, Left, gaze, directions, limits);
            ClipRays(p - Right.Center, Right, gaze, directions, limits);
        }
        for (int i = 0; i < RayCount; i++) Controls[i] = directions[i] * limits[i];
    }

    private static void ClipRays(Vector3 delta, LensPlane plane, Vector3 gaze,
        ReadOnlySpan<Vector2> directions, Span<float> limits)
    {
        float depth = Vector3.Dot(delta, gaze);
        if (Math.Abs(depth) > ClearanceMm) return;
        var offset = new Vector2(Vector3.Dot(delta, plane.Inward), Vector3.Dot(delta, plane.Up));
        float outside = delta.LengthSquared() - ClearanceMm * ClearanceMm;
        if (outside <= 0)
        {
            limits.Clear();
            return;
        }
        // First positive intersection with a clearance sphere around this sample.
        for (int i = 0; i < directions.Length; i++)
        {
            float along = Vector2.Dot(offset, directions[i]);
            if (along <= 0 || along > limits[i] + ClearanceMm) continue;
            float discriminant = along * along - outside;
            if (discriminant >= 0)
                limits[i] = Math.Min(limits[i], along - MathF.Sqrt(discriminant));
        }
    }

    // Periodic cubic Hermite interpolation. Limit each component's tangent
    // so a tight nose cutout cannot overshoot either adjacent control.
    private Vector2 Tangent(int i)
    {
        var before = Controls[i] - Controls[(i + RayCount - 1) % RayCount];
        var after = Controls[(i + 1) % RayCount] - Controls[i];
        static float Slope(float a, float b) => a * b <= 0 ? 0 : 2 * a * b / (a + b);
        return new(Slope(before.X, after.X), Slope(before.Y, after.Y));
    }

    public Vector2 Outline(int segment, float t)
    {
        int next = (segment + 1) % RayCount;
        float s = 1 - t;
        return Controls[segment] * (s * s * (1 + 2 * t)) + Controls[next] * (t * t * (1 + 2 * s))
            + Tangent(segment) * (t * s * s) - Tangent(next) * (s * t * t);
    }
}
