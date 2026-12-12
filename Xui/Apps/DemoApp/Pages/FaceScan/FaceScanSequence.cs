using System.Numerics;
using Xui.Core.Canvas;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Collects one synchronized photo and depth frame per pose, with the frontal pose first.</summary>
public sealed class FaceScanSequence
{
    private readonly HashSet<int> capturedAngles = [];
    private int? holdAngle;
    public bool HasShot(int degrees) => capturedAngles.Contains(degrees);
    private readonly List<IImage> photos = new(3);
    private Guid? anchor;
    private double? holdStart;
    private double lastFrame;
    private double lastDepthTime;
    private Vector3?[] baseline = [];
    private const float StabilityToleranceMm = 3;
    private const double HoldSeconds = 0.35;
    private const double MaxDepthGapSeconds = 0.25;
    public IReadOnlyList<IImage> Photos => photos;
    public bool Complete => photos.Count == 3;
    public float? YawDegrees { get; private set; }
    public float? DistanceCm { get; private set; }

    // After the front shot, a side becomes the closest pose beyond the halfway angle.
    private int? TargetAngle
    {
        get
        {
            if (YawDegrees is not float yaw || Complete) return null;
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

    public FaceSurface? Result { get; private set; }
    public string Prompt => photos.Count switch
    {
        0 => "Look straight at the camera and hold still.",
        1 => "Turn 30° to either side and hold.",
        2 => HasShot(-30) ? "Turn 30° to your right and hold." : "Turn 30° to your left and hold.",
        _ => "Three shots captured · camera off."
    };

    public void Observe(Guid faceId, double time, Vector3 cameraInFaceMm, FaceSurface face, Func<IImage> takePhoto)
    {
        if (Complete) return;
        if (anchor != faceId || Result is { } prior && prior.Mesh.Length != face.Mesh.Length)
        {
            Reset();
            anchor = faceId;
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
            LostTracking();
            return;
        }
        YawDegrees = yaw;
        DistanceCm = distanceCm;
        if (time - lastFrame > 0.25 || time <= lastFrame) holdStart = null;
        lastFrame = time;
        var target = TargetAngle;
        if (target != holdAngle) holdStart = null;
        holdAngle = target;
        if (target is not int angle || Math.Abs(yaw - angle) > 5 || Math.Abs(pitch) > 12)
        {
            holdStart = null;
            return;
        }
        var region = RegionFor(angle);
        if (!HasStableDepth(face, region, time)) return;

        photos.Add(takePhoto());
        capturedAngles.Add(angle);
        // Keep the frontal mesh. Prefer each temple’s own shot and fill holes elsewhere.
        if (Result is null) Result = face with { Observations = (Vector3?[])face.Observations.Clone(), FaceToClip = null };
        else
        {
            for (int i = 0; i < face.Observations.Length; i++)
            {
                if (face.Observations[i] is { } sample && (face.Regions[i] == region || Result.Observations[i] is null))
                    Result.Observations[i] = sample;
            }
        }
        holdStart = null;
    }

    private bool HasStableDepth(FaceSurface face, DominoMask.Region region, double time)
    {
        if (time - lastDepthTime > MaxDepthGapSeconds || baseline.Length != face.Observations.Length)
            holdStart = null;
        // ARKit can deliver a new color frame between depth frames. Only fresh depth can fire the shutter.
        if (face.Regions.Length != face.Observations.Length || !face.Observations.Any(p => p.HasValue))
            return false;
        lastDepthTime = time;
        int marked = 0, measured = 0, paired = 0, stable = 0;
        for (int i = 0; i < face.Regions.Length; i++)
        {
            if (face.Regions[i] != region) continue;
            marked++;
            if (face.Observations[i] is not { } sample) continue;
            measured++;
            if (!holdStart.HasValue || baseline[i] is not { } reference) continue;
            paired++;
            if (Vector3.DistanceSquared(sample, reference) <= StabilityToleranceMm * StabilityToleranceMm)
                stable++;
        }

        // At least 40% of the marked area must be observed. Compared with the start of
        // the hold, at least 40% must stay stable and at least 75% of paired samples must agree.
        if (marked == 0 || measured * 5 < marked * 2)
        {
            holdStart = null;
            return false;
        }
        if (!holdStart.HasValue || stable * 5 < marked * 2 || stable * 4 < paired * 3)
        {
            if (baseline.Length != face.Observations.Length) baseline = new Vector3?[face.Observations.Length];
            face.Observations.CopyTo(baseline, 0);
            holdStart = time;
            return false;
        }
        return time - holdStart.Value >= HoldSeconds;
    }

    public void LostTracking()
    {
        YawDegrees = null;
        DistanceCm = null;
        holdStart = null;
    }

    public void Reset()
    {
        foreach (var photo in photos) photo.LoadPixels(1, 1, [0, 0, 0, 0]);
        photos.Clear();
        capturedAngles.Clear();
        holdAngle = null;
        anchor = null;
        baseline = [];
        Result = null;
        LostTracking();
    }
}
