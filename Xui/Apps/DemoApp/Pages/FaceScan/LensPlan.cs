using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Both outlines live in the same 2D coordinate system, in millimeters.</summary>
public readonly record struct LensPlane(Vector3 Origin, Vector3 Across, Vector3 Up, Vector3 Normal)
{
    public Vector2 Project(Vector3 point) =>
        new(Vector3.Dot(point - Origin, Across), Vector3.Dot(point - Origin, Up));
    public Vector3 ToHead(Vector2 point) => Origin + Across * point.X + Up * point.Y;
}

public readonly record struct LensEye(Vector3 Pupil, Vector2 Center, float InwardSign)
{
    public Vector2 ToPlane(Vector2 control) => Center + new Vector2(InwardSign * control.X, control.Y);
}

/// <summary>Both lenses use one profile, reflected about the midpoint between the eyes.</summary>
public sealed class LensPlan
{
    public const int RayCount = 24;
    private const float ClearanceMm = 2;
    public LensPlane Plane { get; }
    public LensEye Left { get; }
    public LensEye Right { get; }
    public Vector2[] Controls { get; } = new Vector2[RayCount];
    public bool HasOutline => Controls[0] != Vector2.Zero;

    public LensPlan(FaceGeometryPlan face, Vector3[][] positions, Matrix4x4[] alignments,
        float downDegrees, float distanceMm)
    {
        float pitch = downDegrees * MathF.PI / 180;
        var (sin, cos) = MathF.SinCos(pitch);
        var gaze = face.Forward * cos - face.Up * sin;
        var up = face.Up * cos + face.Forward * sin;
        var left = face.LeftEye.Center + gaze * EyeLandmark.RadiusMm;
        var right = face.RightEye.Center + gaze * EyeLandmark.RadiusMm;
        // Aligned eye estimates can differ in depth. Set the distance once at
        // the pupil midpoint, then intersect both parallel gaze lines with it.
        Plane = new((left + right) / 2 + gaze * distanceMm, face.Across, up, gaze);
        Left = new(left, Plane.Project(left), 1);
        Right = new(right, Plane.Project(right), -1);
        float halfIpd = (Right.Center.X - Left.Center.X) / 2;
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
            float depth = Vector3.Dot(p - Plane.Origin, gaze);
            if (Math.Abs(depth) > ClearanceMm) continue;
            var point = Plane.Project(p);
            float radiusSquared = ClearanceMm * ClearanceMm - depth * depth;
            ClipRays(point, Left, radiusSquared, directions, limits);
            ClipRays(point, Right, radiusSquared, directions, limits);
        }
        for (int i = 0; i < RayCount; i++) Controls[i] = directions[i] * limits[i];
    }

    private static void ClipRays(Vector2 point, LensEye eye, float radiusSquared,
        ReadOnlySpan<Vector2> directions, Span<float> limits)
    {
        var offset = point - eye.Center;
        offset.X *= eye.InwardSign;
        float outside = offset.LengthSquared() - radiusSquared;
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
