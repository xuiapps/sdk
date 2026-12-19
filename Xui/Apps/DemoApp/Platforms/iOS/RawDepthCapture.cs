#if IOS
using System.Numerics;
using ARKit;
using AVFoundation;
using CoreVideo;
using CoreGraphics;
using UIKit;
using Foundation;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

internal sealed class RawDepthCapture : ARSessionDelegate
{
    private ARSession? session;
    private UIWindowScene? scene;
    private double lastFrame = -1, lastDepth = -1, lastPreview = -1, lastTracked = -1;
    internal RawDepthBurst Burst { get; } = new();
    internal string? Error { get; private set; }
    internal CaptureAngle? Angle { get; private set; }
    internal Matrix4x4 PreviewProjection { get; private set; }
    internal RawDepthShot? Preview { get; private set; }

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
        session = new ARSession { Delegate = this };
        using var config = new ARFaceTrackingConfiguration();
        session.Run(config, ARSessionRunOptions.ResetTracking | ARSessionRunOptions.RemoveExistingAnchors);
    }

    // True means a new preview is available or tracking was lost. Frames
    // without synchronized depth leave the displayed cloud in place.
    internal bool Update(bool requested, CGSize viewport, out RawDepthShot? shot)
    {
        shot = null;
        using var frame = session?.CurrentFrame;
        if (frame is null || lastFrame == frame.Timestamp) return false;
        lastFrame = frame.Timestamp;
        using var camera = frame.Camera;
        var anchors = frame.Anchors;
        try
        {
            var face = anchors.OfType<ARFaceAnchor>().FirstOrDefault(f => f.IsTracked);
            var headPose = face is null ? default : Numerics(face.Transform);
            Matrix4x4 cameraToHead = default;
            Vector3 left = default, right = default, direction = default;
            Angle = null;
            if (face is not null && Matrix4x4.Invert(headPose, out var worldToHead))
            {
                cameraToHead = Numerics(camera.Transform) * worldToHead;
                left = Eye(face.LeftEyeTransform);
                right = Eye(face.RightEyeTransform);
                direction = cameraToHead.Translation * 1000 - (left + right) / 2;
                float lateral = Vector3.Dot(direction, Vector3.Normalize(right - left));
                if (direction.Z > 0 && float.IsFinite(lateral))
                    Angle = new(MathF.Atan2(-lateral, direction.Z) * 180 / MathF.PI,
                        -MathF.Atan2(direction.Y, MathF.Sqrt(lateral * lateral + direction.Z * direction.Z)) * 180 / MathF.PI);
            }
            if (Angle is not { } angle)
            {
                Burst.Reset();
                if (Preview is null || frame.Timestamp - lastTracked < .25) return false;
                Preview = null;
                return true;
            }
            lastTracked = frame.Timestamp;
            if (!requested && frame.Timestamp - lastPreview < 1.0 / 15) return false;
            using var depth = frame.CapturedDepthData;
            if (depth is null || lastDepth == frame.CapturedDepthDataTimestamp ||
                Math.Abs(frame.Timestamp - frame.CapturedDepthDataTimestamp) > .035) return false;
            lastDepth = frame.CapturedDepthDataTimestamp;
            if (requested)
            {
                shot = ReadPoints(depth, camera, cameraToHead, left, right, angle, Burst, lastDepth);
                return false;
            }
            var cloud = ReadPoints(depth, camera, cameraToHead, left, right, angle, null, lastDepth);
            if (cloud is not { Points.Length: > 0 }) return false;
            if (viewport.Width <= 0 || viewport.Height <= 0) return false;
            scene ??= Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController()?.View?.Window?.WindowScene;
            var orientation = (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)
                ? scene?.EffectiveGeometry.InterfaceOrientation : scene?.InterfaceOrientation) ?? UIInterfaceOrientation.Portrait;
            if (orientation == UIInterfaceOrientation.Unknown) orientation = UIInterfaceOrientation.Portrait;
            PreviewProjection = RawPointCloudView.MirroredProjection(headPose, Numerics(camera.Transform),
                WorldToClip(camera, orientation, viewport));
            Preview = cloud;
            lastPreview = frame.Timestamp;
            return true;
        }
        finally { foreach (var anchor in anchors) anchor.Dispose(); }
    }

    private static Matrix4x4 WorldToClip(ARCamera camera, UIInterfaceOrientation orientation, CGSize viewport)
    {
#if IOS27_0_OR_GREATER
        if (OperatingSystem.IsIOSVersionAtLeast(27) || OperatingSystem.IsMacCatalystVersionAtLeast(27))
        {
            // ARKit measures clockwise degrees from landscape right.
            System.Runtime.InteropServices.NFloat degrees = orientation switch
            {
                UIInterfaceOrientation.LandscapeRight => 0,
                UIInterfaceOrientation.LandscapeLeft => 180,
                UIInterfaceOrientation.PortraitUpsideDown => 270,
                _ => 90,
            };
            return Numerics(camera.GetViewMatrix(degrees)) *
                Numerics(camera.GetProjectionMatrix(degrees, viewport, .01f, 10));
        }
#endif
        return Numerics(camera.GetViewMatrix(orientation)) *
            Numerics(camera.GetProjectionMatrix(orientation, viewport, .01f, 10));
    }

    private static Vector3 Eye(NMatrix4 transform) =>
        new Vector3(transform.M14, transform.M24, transform.M34) * 1000;

    // Numerics transforms row vectors. Apple's SIMD matrices transform column vectors.
    private static Matrix4x4 Numerics(NMatrix4 m) => new(
        m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42,
        m.M13, m.M23, m.M33, m.M43, m.M14, m.M24, m.M34, m.M44);

    private static unsafe RawDepthShot? ReadPoints(AVDepthData depth, ARCamera camera, Matrix4x4 cameraToHead, Vector3 left, Vector3 right, CaptureAngle angle, RawDepthBurst? burst, double timestamp)
    {
        using var metric = depth.ConvertToDepthDataType(CVPixelFormatType.DepthFloat32);
        using var map = metric.DepthDataMap;
        using var calibration = metric.CameraCalibrationData;
        using var table = calibration?.InverseLensDistortionLookupTable;
        var k = calibration?.IntrinsicMatrix ?? camera.Intrinsics;
        var size = calibration?.IntrinsicMatrixReferenceDimensions ?? camera.ImageResolution;
        var lens = calibration?.LensDistortionCenter ?? default;
        if (map.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success) return null;
        try
        {
            int stride = checked((int)map.BytesPerRow / sizeof(float));
            var values = new ReadOnlySpan<float>((void*)map.BaseAddress, checked(stride * (int)map.Height));
            var correction = table is null ? default : new ReadOnlySpan<float>((void*)table.Bytes, (int)table.Length / sizeof(float));
            int width = (int)map.Width, height = (int)map.Height;
            Vector2 reference = new((float)size.Width, (float)size.Height), focal = new(k.M11, k.M22);
            Vector2 principal = new(k.M13, k.M23), center = new((float)lens.X, (float)lens.Y);
            if (burst is not null)
                return burst.Add(values, width, height, stride, reference, focal, principal, center, correction,
                    cameraToHead, left, right, angle, timestamp);
            return RawDepthPoints.Read(values, width, height, stride, reference, focal, principal, center, correction,
                cameraToHead, left, right, angle, step: Math.Max(3, (width + 159) / 160));
        }
        finally { map.Unlock(CVPixelBufferLock.ReadOnly); }
    }

    public override void DidFail(ARSession sender, NSError error)
    {
        if (sender.Handle == session?.Handle) Error = error.LocalizedDescription;
    }
    public override void WasInterrupted(ARSession sender)
    {
        if (sender.Handle == session?.Handle) Error = "Camera interrupted. Reopen to capture again.";
    }

    private void CloseSession()
    {
        if (session is null) return;
        session.Delegate = null;
        session.Pause();
        session.Dispose();
        session = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseSession();
        }
        base.Dispose(disposing);
    }
}
#endif
