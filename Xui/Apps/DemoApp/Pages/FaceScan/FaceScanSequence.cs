using System.Numerics;
using Xui.Core.Canvas;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Collects one synchronized photo and depth frame per pose, in front/left/right order.</summary>
public sealed class FaceScanSequence
{
    private static readonly int[] Targets = [0, -30, 30];
    private readonly List<IImage> photos = new(3);
    private Guid? anchor;
    private double? holdStart;
    private double lastFrame;
    public IReadOnlyList<IImage> Photos => photos;
    public bool Complete => photos.Count == Targets.Length;
    public float? YawDegrees { get; private set; }
    public FaceSurface? Result { get; private set; }
    public string Prompt => photos.Count switch
    {
        0 => "Look straight at the camera and hold still.",
        1 => "Turn your head 30° to your left and hold.",
        2 => "Turn your head 30° to your right and hold.",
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
        if (toCamera.Z <= 0 || !float.IsFinite(yaw) || !float.IsFinite(pitch))
        {
            LostTracking();
            return;
        }
        YawDegrees = yaw;
        if (time - lastFrame > 0.25 || time <= lastFrame) holdStart = null;
        lastFrame = time;
        if (Math.Abs(yaw - Targets[photos.Count]) > 5 || Math.Abs(pitch) > 12)
        {
            holdStart = null;
            return;
        }
        holdStart ??= time;
        if (time - holdStart.Value < 0.35 || !face.Observations.Any(p => p.HasValue)) return;

        photos.Add(takePhoto());
        // Retain the frontal mesh. Side shots fill holes with measured face-local samples.
        if (Result is null) Result = face with { Observations = (Vector3?[])face.Observations.Clone(), FaceToClip = null };
        else
        {
            for (int i = 0; i < face.Observations.Length; i++)
                Result.Observations[i] ??= face.Observations[i];
        }
        holdStart = null;
    }

    public void LostTracking()
    {
        YawDegrees = null;
        holdStart = null;
    }

    public void Reset()
    {
        foreach (var photo in photos) photo.LoadPixels(1, 1, [0, 0, 0, 0]);
        photos.Clear();
        anchor = null;
        Result = null;
        LostTracking();
    }
}
