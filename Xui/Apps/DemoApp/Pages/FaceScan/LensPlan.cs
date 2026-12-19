using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Both outlines live in the same 2D coordinate system, in millimeters.</summary>
public readonly record struct LensPlane(Vector3 Origin, Vector3 Across, Vector3 Up, Vector3 Normal)
{
    public Vector2 Project(Vector3 point) =>
        new(Vector3.Dot(point - Origin, Across), Vector3.Dot(point - Origin, Up));
    public Vector3 ToHead(Vector2 point) => Origin + Across * point.X + Up * point.Y;
}

public readonly record struct LensEye(Vector3 Pupil, Vector3 SightOrigin, Vector2 Center, float InwardSign)
{
    public Vector2 ToPlane(Vector2 control) => Center + new Vector2(InwardSign * control.X, control.Y);
}

/// <summary>Both lenses use one profile, reflected about the midpoint between the eyes.</summary>
public sealed class LensPlan
{
    public const int RayCount = 24;
    private const float ClearanceMm = 2;
    private const float BehindPupilMm = 8, EyeExclusionMm = 2.5f;
    private const byte MinimumWeight = 128;
    public LensPlane Plane { get; }
    public LensEye Left { get; }
    public LensEye Right { get; }
    public Vector2[] Controls { get; } = new Vector2[RayCount];
    public bool HasOutline => Controls[0] != Vector2.Zero;

    public LensPlan(FaceGeometryPlan face, Vector3[][] positions, Matrix4x4[] alignments,
        float downDegrees, float distanceMm, RawDepthShot[]? shots = null)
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
        Left = new(left, left - gaze * BehindPupilMm, Plane.Project(left), 1);
        Right = new(right, right - gaze * BehindPupilMm, Plane.Project(right), -1);
        float leftDepth = Vector3.Dot(Plane.Origin - Left.SightOrigin, gaze);
        float rightDepth = Vector3.Dot(Plane.Origin - Right.SightOrigin, gaze);
        float halfIpd = (Right.Center.X - Left.Center.X) / 2;
        if (!(halfIpd > 0 && leftDepth > 0 && rightDepth > 0)) return;
        Span<Vector2> directions = stackalloc Vector2[RayCount];
        Span<float> limits = stackalloc float[RayCount];
        for (int i = 0; i < RayCount; i++)
        {
            var (x, y) = MathF.SinCos(i * MathF.Tau / RayCount);
            directions[i] = new(x, y);
            float horizontal = x > 0 ? halfIpd : 30;
            limits[i] = 1 / new Vector2(x / horizontal, y / 25).Length();
        }

        // Skip all 24 sweeps for points outside the largest possible rim.
        float reach = Math.Max(halfIpd, 30) + ClearanceMm;
        // Smoothing preserves the capture's sample order and confidence weights.
        for (int i = 0; i < positions.Length; i++)
        for (int j = 0; j < positions[i].Length; j++)
        {
            if (shots is not null && shots[i].Weights[j] < MinimumWeight) continue;
            var p = face.Origin + Vector3.Transform(positions[i][j] - face.Origin, alignments[i]);
            if (Vector3.DistanceSquared(p, face.LeftEye.Center) < EyeExclusionMm * EyeExclusionMm ||
                Vector3.DistanceSquared(p, face.RightEye.Center) < EyeExclusionMm * EyeExclusionMm) continue;
            float depth = Vector3.Dot(p - Plane.Origin, Plane.Normal);
            if (depth > ClearanceMm || depth < -Math.Max(leftDepth, rightDepth)) continue;
            var point = Plane.Project(p);
            if (Vector2.DistanceSquared(point, Left.Center) <= reach * reach &&
                !ClipSightlines(point, Left, leftDepth, depth, directions, limits)) return;
            if (Vector2.DistanceSquared(point, Right.Center) <= reach * reach &&
                !ClipSightlines(point, Right, rightDepth, depth, directions, limits)) return;
        }
        for (int i = 0; i < RayCount; i++) Controls[i] = directions[i] * limits[i];
    }

    // Sweep each sightline continuously from the lens center toward its rim.
    // A sample's 2 mm sphere cuts the sweep plane in a disk. First contact
    // is either a tangent from the eye or the moving endpoint on the lens.
    private static bool ClipSightlines(Vector2 point, LensEye eye, float lensDepth, float planeOffset,
        ReadOnlySpan<Vector2> directions, Span<float> limits)
    {
        float z = lensDepth + planeOffset;
        if (z <= 0) return true;
        var offset = point - eye.Center;
        offset.X *= eye.InwardSign;
        float beyond = Math.Max(0, planeOffset);
        if (offset.LengthSquared() + beyond * beyond <= ClearanceMm * ClearanceMm) return false;
        for (int i = 0; i < directions.Length; i++)
        {
            var dir = directions[i];
            float side = offset.X * dir.Y - offset.Y * dir.X;
            float r2 = ClearanceMm * ClearanceMm - side * side;
            if (r2 < 0) continue;
            float x = Vector2.Dot(offset, dir);
            if (x <= 0 || x > limits[i] + ClearanceMm) continue;
            if (z < lensDepth)
            {
                // Solve x - slope*z = radius*sqrt(1 + slope²) for the near tangent.
                float slope = (x * x - r2) / (x * z + MathF.Sqrt(r2 * (x * x + z * z - r2)));
                float contactDepth = (z + slope * x) / (1 + slope * slope);
                if (contactDepth <= lensDepth)
                {
                    limits[i] = Math.Min(limits[i], slope * lensDepth);
                    continue;
                }
            }
            float chordSquared = r2 - planeOffset * planeOffset;
            if (chordSquared >= 0)
                limits[i] = Math.Min(limits[i], x - MathF.Sqrt(chordSquared));
        }
        return true;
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
