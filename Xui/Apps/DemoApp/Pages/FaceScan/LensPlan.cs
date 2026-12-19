using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Shared adjustment in head coordinates, independent of the gaze angle.</summary>
public readonly record struct EyeOffset(float ForwardMm, float UpMm);

/// <summary>Both outlines live in the same 2D coordinate system, in millimeters.</summary>
public readonly record struct LensPlane(Vector3 Origin, Vector3 Across, Vector3 Up, Vector3 Normal)
{
    public Vector2 Project(Vector3 point) =>
        new(Vector3.Dot(point - Origin, Across), Vector3.Dot(point - Origin, Up));
    public Vector3 ToHead(Vector2 point) => Origin + Across * point.X + Up * point.Y;
}

public sealed record LensEye(Vector3 Pupil, Vector3 SightOrigin, Vector2 Center, float InwardSign)
{
    internal readonly float[] Limits = new float[LensPlan.RayCount];
    internal readonly float[] HitWeights = new float[LensPlan.RayCount];
    internal readonly float[] ShapeRadii = new float[LensPlan.RayCount];
    internal readonly float[] Weights = new float[LensPlan.RayCount];
    public float ControlWeight(int index) => Weights[index];
    public bool Blocked { get; internal set; }
    public Vector2 ToPlane(Vector2 control) => Center + new Vector2(InwardSign * control.X, control.Y);
}

/// <summary>Independent sightline limits in a common plane, with positive local X toward the nose.</summary>
public sealed class LensPlan
{
    public const int RayCount = 48;
    public const int MaxDiameterMm = 100, DefaultDiameterMm = 60;
    private const float ClearanceMm = 2;
    private const float FreeGapMm = 5;
    private const float EyeExclusionMm = 2.5f;
    private const byte MinimumWeight = 204; // 80% of the capture confidence range.

    public static Vector3[][] PrepareSightlines(RawDepthShot[] shots, int radius, CancellationToken token = default)
    {
        var points = new Vector3[shots.Length][];
        for (int i = 0; i < shots.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            points[i] = CloudSmoothing.Apply(shots[i], radius, token, MinimumWeight);
        }
        return points;
    }
    public LensPlane Plane { get; }
    public LensEye Left { get; }
    public LensEye Right { get; }
    public bool Symmetric { get; private set; }
    public float RadiusMm { get; private set; } = DefaultDiameterMm / 2f;
    public bool HasOutline(LensEye eye) => RadiusMm > 0 && !eye.Blocked &&
        (!Symmetric || (!Left.Blocked && !Right.Blocked));

    // Fit out to the maximum diameter once per eye position, gaze and distance.
    // Changing diameter or symmetry only updates the preview.
    public void SetPreview(int diameterMm, bool symmetric)
    {
        RadiusMm = Math.Clamp(diameterMm, 0, MaxDiameterMm) * .5f;
        Symmetric = symmetric;
        FitShape(Left, Right);
        FitShape(Right, Left);
    }

    public LensPlan(FaceGeometryPlan face, Vector3[][] positions, Matrix4x4[] alignments,
        float downDegrees, float distanceMm, RawDepthShot[]? shots = null, EyeOffset eyeOffset = default)
    {
        float pitch = downDegrees * MathF.PI / 180;
        var (sin, cos) = MathF.SinCos(pitch);
        var gaze = face.Forward * cos - face.Up * sin;
        var up = face.Up * cos + face.Forward * sin;
        var shift = face.Forward * eyeOffset.ForwardMm + face.Up * eyeOffset.UpMm;
        var left = face.LeftEye.Center + shift;
        var right = face.RightEye.Center + shift;
        // Aligned eye estimates can differ in depth. Set the distance once at
        // the pupil midpoint, then intersect both parallel gaze lines with it.
        Plane = new((left + right) / 2 + gaze * (EyeLandmark.RadiusMm + distanceMm), face.Across, up, gaze);
        LensEye Eye(Vector3 center, float inward) =>
            new(center + gaze * EyeLandmark.RadiusMm, center, Plane.Project(center), inward);
        Left = Eye(left, 1);
        Right = Eye(right, -1);
        float leftDepth = Vector3.Dot(Plane.Origin - Left.SightOrigin, gaze);
        float rightDepth = Vector3.Dot(Plane.Origin - Right.SightOrigin, gaze);
        Left.Blocked = leftDepth <= 0 || Left.Center.X >= 0;
        Right.Blocked = rightDepth <= 0 || Right.Center.X <= 0;
        Span<Vector2> directions = stackalloc Vector2[RayCount];
        for (int i = 0; i < RayCount; i++) directions[i] = Direction(i);
        Array.Fill(Left.Limits, MaxDiameterMm / 2f);
        Array.Fill(Right.Limits, MaxDiameterMm / 2f);

        // Skip all sweeps for points outside the largest possible rim.
        const float reach = MaxDiameterMm / 2f + ClearanceMm;
        // Smoothing preserves the capture's sample order and confidence weights.
        for (int i = 0; i < positions.Length; i++)
        for (int j = 0; j < positions[i].Length; j++)
        {
            if (shots is not null && shots[i].Weights[j] < MinimumWeight) continue;
            var p = face.Origin + Vector3.Transform(positions[i][j] - face.Origin, alignments[i]);
            if (Vector3.DistanceSquared(p, left) < EyeExclusionMm * EyeExclusionMm ||
                Vector3.DistanceSquared(p, right) < EyeExclusionMm * EyeExclusionMm) continue;
            float depth = Vector3.Dot(p - Plane.Origin, Plane.Normal);
            if (depth > ClearanceMm || depth < -Math.Max(leftDepth, rightDepth)) continue;
            var point = Plane.Project(p);
            if (!Left.Blocked && Vector2.DistanceSquared(point, Left.Center) <= reach * reach)
                ClipSightlines(point, Left, leftDepth, depth, directions);
            if (!Right.Blocked && Vector2.DistanceSquared(point, Right.Center) <= reach * reach)
                ClipSightlines(point, Right, rightDepth, depth, directions);
            if (Left.Blocked && Right.Blocked) return;
        }
        SetPreview(DefaultDiameterMm, false);
    }

    // Sweep each sightline continuously from the lens center toward its rim.
    // A sample's 2 mm sphere cuts the sweep plane in a disk. First contact
    // is either a tangent from the eye or the moving endpoint on the lens.
    private static void ClipSightlines(Vector2 point, LensEye eye, float lensDepth, float planeOffset,
        ReadOnlySpan<Vector2> directions)
    {
        float z = lensDepth + planeOffset;
        if (z <= 0) return;
        var limits = eye.Limits;
        var offset = point - eye.Center;
        offset.X *= eye.InwardSign;
        float beyond = Math.Max(0, planeOffset);
        if (offset.LengthSquared() + beyond * beyond <= ClearanceMm * ClearanceMm)
        {
            eye.Blocked = true;
            return;
        }
        for (int i = 0; i < directions.Length; i++)
        {
            var dir = directions[i];
            float side = offset.X * dir.Y - offset.Y * dir.X;
            float r2 = ClearanceMm * ClearanceMm - side * side;
            if (r2 < 0) continue;
            float x = Vector2.Dot(offset, dir);
            if (x <= 0 || x > limits[i] + ClearanceMm) continue;
            float limit, gap;
            if (z < lensDepth)
            {
                // Solve x - slope*z = radius*sqrt(1 + slope²) for the near tangent.
                float slope = (x * x - r2) / (x * z + MathF.Sqrt(r2 * (x * x + z * z - r2)));
                float contactDepth = (z + slope * x) / (1 + slope * slope);
                if (contactDepth <= lensDepth)
                {
                    limit = slope * lensDepth;
                    // Measure along the tilted sightline, from its contact with
                    // the clearance sphere to the point on the lens plane.
                    gap = (lensDepth - contactDepth) * MathF.Sqrt(1 + slope * slope);
                    RecordHit(eye, i, limit, gap);
                    continue;
                }
            }
            float chordSquared = r2 - planeOffset * planeOffset;
            if (chordSquared >= 0)
                RecordHit(eye, i, x - MathF.Sqrt(chordSquared), 0);
        }
    }

    private static void RecordHit(LensEye eye, int i, float radius, float gap)
    {
        if (radius > eye.Limits[i]) return;
        float t = Math.Clamp(1 - gap / FreeGapMm, 0, 1);
        float weight = t * t * (3 - 2 * t);
        eye.HitWeights[i] = radius == eye.Limits[i] ? Math.Max(eye.HitWeights[i], weight) : weight;
        eye.Limits[i] = radius;
    }

    private static Vector2 Direction(float index)
    {
        var (x, y) = MathF.SinCos(index * MathF.Tau / RayCount);
        return new(x, y);
    }

    // Interpolate radius, not Cartesian components, to preserve circular arcs.
    // Monotone cubic tangents avoid overshooting adjacent sightline limits.
    private float Radius(float[] radii, int segment, float t)
    {
        float At(int i) => Math.Min(RadiusMm, radii[(i + RayCount) % RayCount]);
        static float Slope(float a, float b) => a * b <= 0 ? 0 : 2 * a * b / (a + b);
        float a = At(segment), b = At(segment + 1);
        float start = Slope(a - At(segment - 1), b - a);
        float end = Slope(b - a, At(segment + 2) - b);
        float s = 1 - t;
        return a * (s * s * (1 + 2 * t)) + b * (t * t * (1 + 2 * s))
            + start * (t * s * s) - end * (s * t * t);
    }

    private float Cap(LensEye eye, Vector2 direction) => direction.X > 0
        ? Math.Min(RadiusMm, Math.Abs(eye.Center.X) / direction.X) : RadiusMm;

    private void FitShape(LensEye eye, LensEye other)
    {
        var radii = eye.ShapeRadii;
        if (!HasOutline(eye))
        {
            Array.Clear(radii);
            Array.Clear(eye.Weights);
            return;
        }
        Span<float> caps = stackalloc float[RayCount];
        for (int i = 0; i < RayCount; i++)
        {
            float limit = eye.Limits[i], weight = eye.HitWeights[i];
            if (Symmetric && other.Limits[i] <= limit)
            {
                weight = other.Limits[i] == limit ? Math.Max(weight, other.HitWeights[i]) : other.HitWeights[i];
                limit = other.Limits[i];
            }
            caps[i] = Cap(eye, Direction(i));
            radii[i] = Math.Min(limit, caps[i]);
            // A smaller diameter or the midline can end a ray before contact.
            eye.Weights[i] = limit <= caps[i] ? weight : 0;
        }

        // Smooth a closed ring in radius space to preserve circular sections.
        // Every control influences its neighbors, including fixed direct hits.
        Span<float> next = stackalloc float[RayCount];
        for (int pass = 0; pass < 4; pass++)
        {
            for (int i = 0; i < RayCount; i++)
            {
                float near = radii[(i + RayCount - 1) % RayCount] + radii[(i + 1) % RayCount];
                float far = radii[(i + RayCount - 2) % RayCount] + radii[(i + 2) % RayCount];
                float average = (far + 4 * near + 6 * radii[i]) / 16;
                next[i] = Math.Min(caps[i], radii[i] + (average - radii[i]) * (1 - eye.Weights[i]));
            }
            next.CopyTo(radii);
        }
    }

    public Vector2 Outline(LensEye eye, int segment, float t = 0, bool smoothed = false)
    {
        if (!HasOutline(eye)) return default;
        var direction = Direction((segment + t) % RayCount);
        float radius = smoothed ? Radius(eye.ShapeRadii, segment, t)
            : Symmetric ? Math.Min(Radius(Left.Limits, segment, t), Radius(Right.Limits, segment, t))
            : Radius(eye.Limits, segment, t);
        // Clip the whole interpolated rim at the shared plane's midline.
        return direction * Math.Min(radius, Cap(eye, direction));
    }
}
