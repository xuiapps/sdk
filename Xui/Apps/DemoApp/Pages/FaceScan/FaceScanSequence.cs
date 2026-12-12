using System.Numerics;
using Xui.Core.Canvas;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Calibrates distance, collects stable depth bursts at three poses, and reconstructs the measured surface.</summary>
public sealed class FaceScanSequence
{
    private readonly HashSet<int> capturedAngles = [];
    private int? holdAngle;
    public bool HasShot(int degrees) => capturedAngles.Contains(degrees);
    private readonly List<IImage> photos = new(3);
    private Guid? anchor;
    private int vertexCount;
    private double? holdStart;
    private double lastFrame;
    private double lastDepthTime;
    private readonly PoseDepthSamples samples = new();
    private readonly Dictionary<int, Vector3?[]> poses = [];
    private FaceSurface? front;
    private double? calibrationStart;
    private double? blinkStart;
    private int blinkAngle;
    public const float NearCm = 22, FarCm = 28;
    public bool Calibrated { get; private set; }
    public bool IsBlinking => blinkStart.HasValue;
    public bool BlinkLit => blinkStart is double start && (int)((lastFrame - start) * 2) % 2 == 0;
    public double Progress => holdStart is double start ? Math.Clamp((lastDepthTime - start) / HoldSeconds, 0, 1) : 0;
    public int? Countdown => holdStart.HasValue ? Math.Clamp((int)Math.Ceiling((1 - Progress) * HoldSeconds), 1, 5) : null;
    private const float StabilityToleranceMm = 3;
    private const double HoldSeconds = 5;
    private const double MaxDepthGapSeconds = 0.25;
    public IReadOnlyList<IImage> Photos => photos;
    public bool Complete => Result is not null;
    public float? YawDegrees { get; private set; }
    public float? DistanceCm { get; private set; }

    // After the front shot, a side becomes the closest pose beyond the halfway angle.
    private int? TargetAngle
    {
        get
        {
            if (!Calibrated || IsBlinking || YawDegrees is not float yaw || Complete) return null;
            if (photos.Count == 0) return 0;
            int side = yaw < 0 ? -30 : 30;
            return Math.Abs(yaw) > 15 && !HasShot(side) ? side : null;
        }
    }

    public DominoMask.Region? ActiveRegion => TargetAngle is int target ? RegionFor(target) : null;

    private static DominoMask.Region RegionFor(int angle) => angle switch
    {
        -30 => DominoMask.Region.LeftTurn,
        30 => DominoMask.Region.RightTurn,
        _ => DominoMask.Region.Front
    };

    public float? FrontIpdRangeMm { get; private set; }
    public FaceSurface? Result { get; private set; }
    public string Prompt => !Calibrated ? "Set distance · aim for 25 cm." :
        IsBlinking ? "Captured · wait for OK." :
        Complete ? "OK · three poses captured. Camera off." :
        DistanceCm is < NearCm or > FarCm ? "Return to the green distance range." :
        Countdown.HasValue ? "Hold still while the ring fills." : photos.Count switch
        {
            0 => "Look straight ahead and hold still.",
            1 => "Center OK · turn 30° to either side.",
            _ => HasShot(-30) ? "Left OK · turn 30° to your right." : "Right OK · turn 30° to your left."
        };

    public void Observe(Guid faceId, double time, Vector3 cameraInFaceMm, FaceSurface face, Func<IImage> takePhoto)
    {
        if (Complete) return;
        if (anchor != faceId || vertexCount != face.Mesh.Length)
        {
            Reset();
            anchor = faceId;
            vertexCount = face.Mesh.Length;
        }
        // In face coordinates +Z points out of the nose. When the user turns left,
        // the camera moves toward their right eye; this sign is independent of selfie mirroring.
        var toCamera = cameraInFaceMm - (face.LeftEye + face.RightEye) / 2;
        var right = Vector3.Normalize(face.RightEye - face.LeftEye);
        float lateral = Vector3.Dot(toCamera, right);
        float yaw = MathF.Atan2(-lateral, toCamera.Z) * 180 / MathF.PI;
        float pitch = MathF.Atan2(toCamera.Y, MathF.Sqrt(lateral * lateral + toCamera.Z * toCamera.Z)) * 180 / MathF.PI;
        float distanceCm = toCamera.Length() / 10;
        if (!float.IsFinite(distanceCm) || toCamera.Z <= 0 || !float.IsFinite(yaw) || !float.IsFinite(pitch))
        {
            LostTracking(time);
            return;
        }
        if (time - lastFrame > MaxDepthGapSeconds || time <= lastFrame)
        {
            calibrationStart = null;
            AbandonHold();
        }
        lastFrame = time;
        YawDegrees = yaw;
        DistanceCm = distanceCm;
        if (AdvanceBlink(time)) return;
        if (distanceCm is < NearCm or > FarCm)
        {
            calibrationStart = null;
            AbandonHold();
            return;
        }
        if (!Calibrated)
        {
            calibrationStart ??= time;
            Calibrated = time - calibrationStart.Value >= 0.6;
            return;
        }
        var target = TargetAngle;
        if (target != holdAngle || time - lastDepthTime > MaxDepthGapSeconds) AbandonHold();
        holdAngle = target;
        if (target is not int angle || Math.Abs(yaw - angle) > 5 || Math.Abs(pitch) > 12)
        {
            AbandonHold();
            return;
        }
        var region = RegionFor(angle);
        if (!face.Observations.Any(p => p.HasValue)) return;
        lastDepthTime = time;
        if (!Stable(face, region))
        {
            AbandonHold();
            return;
        }
        holdStart ??= time;
        samples.Add(time, face);
        if (time - holdStart.Value < HoldSeconds) return;
        var averaged = samples.Average();
        // Rotating subsets of valid pixels can pass a frame check without yielding a usable patch.
        int marked = 0, measured = 0;
        for (int i = 0; i < averaged.Length; i++)
        {
            if (face.Regions[i] != region) continue;
            marked++;
            if (averaged[i].HasValue) measured++;
        }
        if (measured * 5 >= marked * 2)
        {
            photos.Add(takePhoto());
            poses.Add(angle, averaged);
            if (angle == 0)
            {
                var eyes = samples.AverageEyes();
                front = face with { Observations = averaged, LeftEye = eyes.Left, RightEye = eyes.Right, FaceToClip = null };
                FrontIpdRangeMm = eyes.IpdRange;
            }
            blinkAngle = angle;
            blinkStart = time;
        }
        AbandonHold();
    }

    private bool AdvanceBlink(double time)
    {
        if (blinkStart is not double start) return false;
        if (time - start >= 3)
        {
            capturedAngles.Add(blinkAngle);
            blinkStart = null;
            if (capturedAngles.Count == 3) Result = PoseDepthSamples.Reconstruct(front!, poses);
        }
        return true;
    }

    private bool Stable(FaceSurface face, DominoMask.Region region)
    {
        if (face.Regions.Length != face.Observations.Length) return false;
        var baseline = samples.First;
        int marked = 0, measured = 0, paired = 0, stable = 0;
        for (int i = 0; i < face.Regions.Length; i++)
        {
            if (face.Regions[i] != region) continue;
            marked++;
            if (face.Observations[i] is not { } sample) continue;
            measured++;
            if (baseline is null || baseline[i] is not { } reference) continue;
            paired++;
            if (Vector3.DistanceSquared(sample, reference) <= StabilityToleranceMm * StabilityToleranceMm)
                stable++;
        }

        // At least 40% of the marked area must be observed. Compared with the start of
        // the hold, at least 40% must stay stable and at least 75% of paired samples must agree.
        return marked > 0 && measured * 5 >= marked * 2 &&
            (baseline is null || stable * 5 >= marked * 2 && stable * 4 >= paired * 3);
    }

    private void AbandonHold()
    {
        holdStart = null;
        samples.Clear();
    }

    public void LostTracking(double? time = null)
    {
        YawDegrees = null;
        DistanceCm = null;
        calibrationStart = null;
        AbandonHold();
        if (time is double timestamp)
        {
            lastFrame = timestamp;
            AdvanceBlink(timestamp);
        }
    }

    public void Reset()
    {
        foreach (var photo in photos) photo.LoadPixels(1, 1, [0, 0, 0, 0]);
        photos.Clear();
        capturedAngles.Clear();
        holdAngle = null;
        anchor = null;
        front = null;
        FrontIpdRangeMm = null;
        poses.Clear();
        Calibrated = false;
        blinkStart = null;
        Result = null;
        LostTracking();
    }
}
