using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>Raw depth address, head-local millimeters and sampled camera color (0xAARRGGBB, zero if unavailable).</summary>
public readonly record struct FaceSample(int Pixel, Vector3 Position, uint Color);

/// <summary>ARKit row-vector transforms in meters. Eyes and samples are in head-local millimeters.</summary>
public sealed record FaceFrame(double Timestamp, double DepthTimestamp, Matrix4x4 CameraToWorld,
    Matrix4x4 HeadToWorld, Vector3 LeftEye, Vector3 RightEye, int Width, int Height, FaceSample[] Samples)
{
    public Vector3 CameraMm
    {
        get
        {
            Matrix4x4.Invert(HeadToWorld, out var inverse);
            return Vector3.Transform(CameraToWorld.Translation, inverse) * 1000;
        }
    }

    // Preserve the original lattice, including holes. Neither the old mask crop nor
    // confidence, temporal fusion or smoothing should constrain future experiments.
    public static FaceSample[] ReadDepth(ReadOnlySpan<float> depth, int width, int height, int stride,
        Vector2 reference, Vector2 focal, Vector2 principal, Vector2 center, ReadOnlySpan<float> correction,
        Matrix4x4 cameraToHead, bool preview = false)
    {
        var scale = reference / new Vector2(width, height);
        float radius = Vector2.Max(center, reference - center).Length();
        // The live overlay keeps one valid return per tile across the sensor.
        // Full captures visit every pixel, including the last row and column.
        int step = preview ? Math.Max(3, (width + 159) / 160) : 1;
        int columns = (width + step - 1) / step, rows = (height + step - 1) / step;
        var result = new FaceSample[checked(columns * rows)];
        int count = 0;
        for (int row = 0; row < height; row += step)
        for (int col = 0; col < width; col += step)
        {
            int x = col, y = row;
            float z = depth[y * stride + x];
            // Thin features can fall between the regular preview samples.
            if (preview && (!(z > 0) || !float.IsFinite(z)))
            {
                for (int i = 1; i < step * step; i++)
                {
                    x = col + i % step;
                    y = row + i / step;
                    if (x >= width || y >= height) continue;
                    z = depth[y * stride + x];
                    if (z > 0 && float.IsFinite(z)) break;
                }
            }
            if (!(z > 0) || !float.IsFinite(z)) continue;
            var p = RawDepthPoints.Deproject(x, y, z, scale, focal, principal, center, radius, correction);
            var position = Vector3.Transform(p, cameraToHead) * 1000;
            if (float.IsFinite(position.LengthSquared())) result[count++] = new(y * width + x, position, 0);
        }
        Array.Resize(ref result, count);
        return result;
    }
}

public sealed record FaceModel(DateTimeOffset Created, FaceFrame[] Frames)
{
    public const int Views = 3, PerView = 5, FrameCount = Views * PerView;
    // The in-memory mask sequence starts with matching open and closed bursts.
    // The v1 library format and its frame order remain unchanged.
    internal const int OpenViews = 4, MaskViews = OpenViews + 1, LidView = 1;
}

public readonly record struct FacePose(float Yaw, float Elevation, float DistanceMm, Vector2 Offset)
{
    public const float IdealMm = 200;

    // The preview and the eye-to-eye measurement use opposite lateral axes.
    // Keep the raw targets and v1 frame order stable. Positive phone yaw is right.
    public float PhoneYaw => -Yaw;
    public static string ViewName(int view) => Target(view).PhoneYaw switch
    {
        > 0 => "Right",
        < 0 => "Left",
        _ => "Front"
    };

    public static FacePose Measure(Vector3 camera, Vector3 left, Vector3 right, Matrix4x4 projection)
    {
        var center = (left + right) / 2;
        var direction = camera - center;
        float lateral = Vector3.Dot(direction, Vector3.Normalize(right - left));
        var angle = CaptureAngle.FromCameraDirection(lateral, direction.Y, direction.Z);
        var clip = Vector4.Transform(new Vector4(center, 1), projection);
        var offset = clip.W > 0 ? new Vector2(clip.X, -clip.Y) / (2 * clip.W) : Vector2.One;
        return new(angle.Yaw, -angle.Pitch, direction.Length(), offset);
    }

    public static FacePose Target(int view) => view switch
    {
        0 => new(0, 10, IdealMm, default),
        1 => new(-30, -12.5f, IdealMm, default),
        2 => new(30, -12.5f, IdealMm, default),
        _ => throw new ArgumentOutOfRangeException(nameof(view))
    };

    // Keep a precise target for the tap, then allow hand movement during the burst.
    public bool Matches(int view, bool capturing = false)
    {
        var goal = Target(view);
        return Math.Abs(Yaw - goal.Yaw) <= YawTolerance(capturing) &&
            Math.Abs(Elevation - goal.Elevation) <= ElevationTolerance(view, capturing) &&
            Math.Abs(DistanceMm - IdealMm) <= DistanceTolerance(capturing) &&
            Math.Abs(Offset.X) <= FramingTolerance(capturing) && Math.Abs(Offset.Y) <= FramingTolerance(capturing);
    }

    public string Guidance(int view, bool capturing = false)
    {
        var target = Target(view);
        if (DistanceMm < IdealMm - DistanceTolerance(capturing)) return "Move the phone farther away";
        if (DistanceMm > IdealMm + DistanceTolerance(capturing)) return "Move the phone closer";
        if (Math.Abs(PhoneYaw - target.PhoneYaw) > YawTolerance(capturing))
            return PhoneYaw > target.PhoneYaw ? "Move the phone left" : "Move the phone right";
        if (Math.Abs(Elevation - target.Elevation) > ElevationTolerance(view, capturing)) return Elevation > target.Elevation ? "Lower the phone" : "Raise the phone";
        if (!Matches(view, capturing)) return "Center your eyes in the preview";
        return capturing ? "Hold still" : "Ready · tap to capture";
    }

    private static float DistanceTolerance(bool capturing) => capturing ? 40 : 25;
    internal static float FramingTolerance(bool capturing) => capturing ? .20f : .13f;
    internal static float YawTolerance(bool capturing) => capturing ? 9 : 5;
    internal static float ElevationTolerance(int view, bool capturing) =>
        (view == 0 ? 4 : 2.5f) + (capturing ? 3.5f : 0);
}

/// <summary>One tap collects the next five usable depth frames, regardless of gaps in delivery.</summary>
public sealed class FaceSequence
{
    private readonly List<FaceFrame> frames = new(FaceModel.FrameCount);
    private readonly DateTimeOffset created = DateTimeOffset.UtcNow;
    public int View => frames.Count / FaceModel.PerView;
    public int Progress => frames.Count % FaceModel.PerView;
    public bool Armed { get; private set; }
    internal int ViewCount { get; init; } = FaceModel.Views;
    public bool Complete => frames.Count == ViewCount * FaceModel.PerView;
    public FaceModel Model => Complete ? new(created, frames.ToArray()) : throw new InvalidOperationException();

    internal Func<FacePose, int, bool, bool>? PoseGate { get; init; }
    internal bool CheckEyes => ViewCount == FaceModel.MaskViews && View <= FaceModel.LidView;
    internal bool CapturingLids => ViewCount == FaceModel.MaskViews && View == FaceModel.LidView;
    private double? closedSince;
    // Ignore blinks and the initial closing motion. Use sensor time so a missing
    // depth frame never counts as a shot or forces the user to start over.
    internal bool EyesReady(double time, float leftBlink, float rightBlink)
    {
        if (!CheckEyes) return true;
        if (View == 0) return leftBlink < .5f && rightBlink < .5f;
        if (leftBlink < .5f || rightBlink < .5f)
        {
            closedSince = null;
            return false;
        }
        closedSince ??= time;
        return time - closedSince.Value >= .25;
    }

    internal bool RequireColor => ViewCount != FaceModel.MaskViews || View == 0;
    internal bool Matches(FacePose pose) => !Complete &&
        (PoseGate?.Invoke(pose, View, Armed) ?? pose.Matches(View, Armed));

    public bool Start(FacePose pose)
    {
        if (Armed || !Matches(pose)) return false;
        return Armed = true;
    }

    public void Add(FacePose pose, FaceFrame frame)
    {
        if (!Armed || !Matches(pose) || frame.Samples.Length == 0) return;
        if (!double.IsFinite(frame.Timestamp) || !double.IsFinite(frame.DepthTimestamp) ||
            frame.DepthTimestamp <= (frames.Count == 0 ? 0 : frames[^1].DepthTimestamp)) return;
        frames.Add(frame);
        if (Progress == 0) Armed = false;
    }
}
