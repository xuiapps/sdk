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
        Matrix4x4 cameraToHead)
    {
        var scale = reference / new Vector2(width, height);
        float radius = Vector2.Max(center, reference - center).Length();
        var result = new FaceSample[checked(width * height)];
        int count = 0;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float z = depth[y * stride + x];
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
}

public readonly record struct FacePose(float Yaw, float Elevation, float DistanceMm, Vector2 Offset)
{
    public const float IdealMm = 250;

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

    public bool Matches(int view)
    {
        var goal = Target(view);
        return Math.Abs(Yaw - goal.Yaw) <= 5 && Math.Abs(Elevation - goal.Elevation) <= ElevationTolerance(view) &&
            Math.Abs(DistanceMm - IdealMm) <= 25 && Math.Abs(Offset.X) <= .13f && Math.Abs(Offset.Y) <= .13f;
    }

    public string Guidance(int view)
    {
        var target = Target(view);
        if (DistanceMm < IdealMm - 25) return "Move the phone farther away";
        if (DistanceMm > IdealMm + 25) return "Move the phone closer";
        if (Math.Abs(Yaw - target.Yaw) > 5) return Yaw > target.Yaw ? "Move the phone left" : "Move the phone right";
        if (Math.Abs(Elevation - target.Elevation) > ElevationTolerance(view)) return Elevation > target.Elevation ? "Lower the phone" : "Raise the phone";
        return Matches(view) ? "Ready · tap to capture" : "Center your eyes in the preview";
    }

    internal static float ElevationTolerance(int view) => view == 0 ? 4 : 2.5f;
}

/// <summary>One tap arms one uninterrupted set of five distinct depth frames.</summary>
public sealed class FaceSequence
{
    private readonly List<FaceFrame> frames = new(FaceModel.FrameCount);
    private readonly DateTimeOffset created = DateTimeOffset.UtcNow;
    public int View => frames.Count / FaceModel.PerView;
    public int Progress => frames.Count % FaceModel.PerView;
    public bool Armed { get; private set; }
    public bool Complete => frames.Count == FaceModel.FrameCount;
    public FaceModel Model => Complete ? new(created, frames.ToArray()) : throw new InvalidOperationException();

    public bool Start(FacePose pose)
    {
        if (Armed || Complete || !pose.Matches(View)) return false;
        return Armed = true;
    }

    public void CancelBurst()
    {
        frames.RemoveRange(frames.Count - Progress, Progress);
        Armed = false;
    }

    public void Add(FacePose pose, FaceFrame frame)
    {
        if (!Armed) return;
        if (!pose.Matches(View) || frame.Samples.Length == 0) { CancelBurst(); return; }
        if (frames.Count > 0)
        {
            double elapsed = frame.DepthTimestamp - frames[^1].DepthTimestamp;
            if (elapsed <= 0) return;
            if (Progress != 0 && elapsed > .35) { CancelBurst(); return; }
        }
        frames.Add(frame);
        if (Progress == 0) Armed = false;
    }
}
