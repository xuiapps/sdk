#if IOS
using System.Numerics;
using ARKit;
using AVFoundation;
using CoreGraphics;
using CoreVideo;
using Foundation;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

internal sealed class FaceCapture : ARSessionDelegate
{
    private readonly ARSession session = new();
    private double lastFrame = -1;
    private double lastDepth = -1;
    private Vector3?[] observations = [];
    private Guid? anchorId;
    internal string? Error { get; private set; }

    internal static bool Supported
    {
        get
        {
            using var camera = AVCaptureDevice.GetDefaultDevice(AVCaptureDeviceType.BuiltInTrueDepthCamera,
                AVMediaTypes.Video, AVCaptureDevicePosition.Front);
            return camera is not null && ARFaceTrackingConfiguration.IsSupported;
        }
    }

    internal void Start()
    {
        session.Delegate = this;
        using var configuration = new ARFaceTrackingConfiguration();
        session.Run(configuration, ARSessionRunOptions.ResetTracking | ARSessionRunOptions.RemoveExistingAnchors);
    }

    public override void DidFail(ARSession session, NSError error) => Error = error.LocalizedDescription;
    public override void WasInterrupted(ARSession session) => Error = "Scan interrupted. Start again when ready.";

    internal bool TryRead(FaceCameraPreview? preview, out FaceSurface? surface)
    {
        surface = null;
        using var frame = session.CurrentFrame;
        if (frame is null || lastFrame == frame.Timestamp) return false;
        lastFrame = frame.Timestamp;
        // Present the image, pose, and geometry from a single frame, even during head motion.
        if (preview is not null && !preview.Update(frame)) return false;
        var face = frame.Anchors.OfType<ARFaceAnchor>().FirstOrDefault(f => f.IsTracked);
        if (face is null) return true;
        using var camera = frame.Camera;
        using var geometry = face.Geometry;
        var mesh = Array.ConvertAll(geometry.GetVertices(), p => new Vector3(p.X, p.Y, p.Z) * 1000);
        var id = new Guid(face.Identifier.AsString());
        if (anchorId != id || observations.Length != mesh.Length)
        {
            anchorId = id;
            observations = new Vector3?[mesh.Length];
        }
        using var depth = frame.CapturedDepthData;
        if (depth is not null && lastDepth != frame.CapturedDepthDataTimestamp &&
            Math.Abs(frame.Timestamp - frame.CapturedDepthDataTimestamp) <= 0.035)
        {
            lastDepth = frame.CapturedDepthDataTimestamp;
            Accumulate(depth, camera, face.Transform, mesh);
        }
        surface = new(mesh, geometry.GetTriangleIndices(), observations,
            Eye(face.LeftEyeTransform), Eye(face.RightEyeTransform))
        {
            FaceToClip = Matrix4x4.CreateScale(0.001f) * Numerics(face.Transform)
                * Numerics(camera.GetViewMatrix(FaceCameraPreview.Orientation))
                * Numerics(camera.GetProjectionMatrix(FaceCameraPreview.Orientation, FaceCameraPreview.Viewport, 0.01f, 10))
        };
        return true;
    }

    private static Vector3 Eye(NMatrix4 transform) =>
        new Vector3(transform.M14, transform.M24, transform.M34) * 1000;

    // Numerics transforms row vectors. Apple's SIMD matrices transform column vectors.
    private static Matrix4x4 Numerics(NMatrix4 m) => new(
        m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42,
        m.M13, m.M23, m.M33, m.M43, m.M14, m.M24, m.M34, m.M44);

    private unsafe void Accumulate(AVDepthData depth, ARCamera camera, NMatrix4 facePose, Vector3[] mesh)
    {
        if (!Matrix4x4.Invert(Numerics(camera.Transform), out var worldToCamera)) return;
        var faceToCamera = Numerics(facePose) * worldToCamera;
        if (!Matrix4x4.Invert(faceToCamera, out var cameraToFace)) return;
        using var metric = depth.ConvertToDepthDataType(CVPixelFormatType.DepthFloat32);
        using var map = metric.DepthDataMap;
        var k = camera.Intrinsics;
        var sx = (float)(map.Width / camera.ImageResolution.Width);
        var sy = (float)(map.Height / camera.ImageResolution.Height);
        if (map.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success) return;
        try
        {
            for (int i = 0; i < mesh.Length; i++)
            {
                var point = Vector3.Transform(mesh[i] / 1000, faceToCamera);
                float forward = -point.Z;
                if (forward <= 0) continue;
                int x = (int)MathF.Round(sx * (k.M11 * point.X / forward + k.M13));
                int y = (int)MathF.Round(sy * (k.M23 - k.M22 * point.Y / forward));
                if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) continue;
                float z = ((float*)((byte*)map.BaseAddress + y * map.BytesPerRow))[x];
                // Reject invalid pixels and rays hitting distant surfaces at the face silhouette.
                if (!float.IsFinite(z) || z <= 0 || Math.Abs(z - forward) > 0.012f) continue;
                var measured = new Vector3((x / sx - k.M13) * z / k.M11,
                    (k.M23 - y / sy) * z / k.M22, -z);
                observations[i] = Vector3.Transform(measured, cameraToFace) * 1000;
            }
        }
        finally { map.Unlock(CVPixelBufferLock.ReadOnly); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            session.Pause();
            session.Delegate = null;
            session.Dispose();
        }
        base.Dispose(disposing);
    }
}
#endif
