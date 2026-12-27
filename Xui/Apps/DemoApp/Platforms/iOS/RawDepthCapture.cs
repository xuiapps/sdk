#if IOS
using System.Numerics;
using ARKit;
using AVFoundation;
using CoreVideo;
using CoreGraphics;
using UIKit;
using Foundation;
using Xui.Apps.DemoApp.Pages.FaceModels;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

internal sealed class RawDepthCapture : ARSessionDelegate
{
    private ARSession? session;
    private UIWindowScene? scene;
    private ARFrame? pendingFrame;
    private readonly DepthFrameTiming timing = new();
    internal RawDepthBurst Burst { get; } = new();
    internal string? Error { get; private set; }
    internal CaptureAngle? Angle { get; private set; }
    internal (Vector3 Left, Vector3 Right)? TrackedEyes { get; private set; }
    internal Matrix4x4 PreviewProjection { get; private set; }
    internal RawDepthShot? Preview { get; private set; }
    internal FaceFrame? ModelPreview { get; private set; }
    internal uint[] Background { get; private set; } = [];
    internal FaceSequence? Sequence { get; set; }
    private bool trackingOnly;
    private double nextPose;
    private CGSize previewSize;
    private bool modelPreviewPending;

    internal void Arm(FacePose pose)
    {
        if (Sequence?.Start(pose) != true) return;
        // Never include a buffered pre-tap image in a model.
        pendingFrame?.Dispose();
        pendingFrame = null;
    }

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
        session = new ARSession { DelegateQueue = CoreFoundation.DispatchQueue.MainQueue, Delegate = this };
        using var config = new ARFaceTrackingConfiguration();
        session.Run(config, ARSessionRunOptions.ResetTracking | ARSessionRunOptions.RemoveExistingAnchors);
    }

    internal void TrackOnly()
    {
        trackingOnly = true;
        Sequence = null;
        pendingFrame?.Dispose();
        pendingFrame = null;
        ModelPreview = null;
        Background = [];
        // Keep the session and anchor. Some TrueDepth devices expose only one
        // video format. In either case skip image/depth reads and throttle poses.
        using var config = new ARFaceTrackingConfiguration();
        using var current = config.VideoFormat;
        var formats = ARFaceTrackingConfiguration.GetSupportedVideoFormats();
        try
        {
            var light = formats.Where(f => f.FramesPerSecond <= current.FramesPerSecond &&
                    f.ImageResolution.Width <= current.ImageResolution.Width)
                .OrderBy(f => f.FramesPerSecond * f.ImageResolution.Width * f.ImageResolution.Height)
                .FirstOrDefault();
            if (light is null || light.FramesPerSecond == current.FramesPerSecond &&
                light.ImageResolution == current.ImageResolution) return;
            config.VideoFormat = light;
            session?.Run(config, default);
        }
        finally { foreach (var format in formats) format.Dispose(); }
    }

    internal Matrix4x4? MirrorPose()
    {
        using var frame = pendingFrame;
        pendingFrame = null;
        if (frame is null) return null;
        var anchors = frame.Anchors;
        try
        {
            var face = anchors.OfType<ARFaceAnchor>().FirstOrDefault(f => f.IsTracked);
            if (face is null) return null;
            using var camera = frame.Camera;
            var left = Eye(face.LeftEyeTransform);
            var right = Eye(face.RightEyeTransform);
            var x = Vector3.Normalize(left - right);
            var z = Vector3.Normalize(Vector3.Cross(x, Vector3.UnitY));
            var localToHead = Matrix4x4.CreateWorld((left + right) * .5f, -z, Vector3.Cross(z, x));
            // Match the live shutter view. LiveProjection already resolves camera orientation.
            return localToHead * RawPointCloudView.LiveProjection(Numerics(face.Transform),
                Numerics(camera.Transform), Projection(camera, new(320, 320)));
        }
        finally { foreach (var anchor in anchors) anchor.Dispose(); }
    }

    // ARKit and Update run on the main queue. Hold at most one frame, including
    // its original pose and color image, until the UI takes ownership.
    public override void DidUpdateFrame(ARSession sender, ARFrame frame)
    {
        if (sender.Handle != session?.Handle || trackingOnly && frame.Timestamp < nextPose ||
            (!trackingOnly && pendingFrame is not null && !timing.ShouldReplace(pendingFrame.CapturedDepthDataTimestamp,
                frame.CapturedDepthDataTimestamp)))
        {
            frame.Dispose();
            return;
        }
        if (trackingOnly) nextPose = frame.Timestamp + 1.0 / 15;
        pendingFrame?.Dispose();
        pendingFrame = frame;
        // During the five-frame burst consume every incoming depth frame, even
        // when multiple frames arrive between screen refreshes.
        if (Sequence is { Armed: true }) modelPreviewPending |= Update(false, previewSize, out _);
    }

    internal bool UpdateModel(CGSize viewport)
    {
        // A preview produced by the delegate while waiting for depth or a
        // corrected pose must reach the guide even if the frame was consumed.
        previewSize = viewport;
        bool updated = Update(false, viewport, out _) || modelPreviewPending;
        modelPreviewPending = false;
        return updated;
    }

    private static bool EyesReady(FaceSequence sequence, ARFaceAnchor face, double time)
    {
        if (!sequence.CheckEyes) return true;
        var shapes = face.BlendShapes;
        return sequence.EyesReady(time, shapes.EyeBlinkLeft ?? 0, shapes.EyeBlinkRight ?? 0);
    }

    internal bool Update(bool requested, CGSize viewport, out RawDepthShot? shot)
    {
        shot = null;
        using var frame = pendingFrame;
        pendingFrame = null;
        if (frame is null) return false;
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
                    Angle = CaptureAngle.FromCameraDirection(lateral, direction.Y, direction.Z);
            }
            if (viewport.Width <= 0 || viewport.Height <= 0) return false;
            if (Angle is null) Burst.Reset();
            RawDepthShot? cloud = null;
            FaceFrame? modelPreview = null;
            double depthTime = frame.CapturedDepthDataTimestamp;
            if (Angle is { } angle && timing.TakeDepth(frame.Timestamp, depthTime, requested || Sequence is { Armed: true }))
            {
                using var depth = frame.CapturedDepthData;
                if (depth is not null)
                {
                    if (Sequence is { } sequence)
                    {
                        var cameraTransform = Numerics(camera.Transform);
                        var metadata = new FaceFrame(frame.Timestamp, depthTime, cameraTransform, headPose, left, right, 0, 0, []);
                        if (sequence.Armed)
                        {
                            var projection = RawPointCloudView.LiveProjection(headPose, cameraTransform, Projection(camera, viewport));
                            var pose = FacePose.Measure(cameraToHead.Translation * 1000, left, right, projection);
                            if (sequence.Matches(pose) && EyesReady(sequence, face!, frame.Timestamp))
                            {
                                var model = ReadPoints(depth, camera, cameraToHead, left, right, angle, null, depthTime, metadata).Model;
                                if (model is { Samples.Length: > 0 } &&
                                    (sequence.CapturingLids || ReadColor(frame, camera, null, cameraToHead, samples: model.Samples) || !sequence.RequireColor))
                                {
                                    bool lids = sequence.CapturingLids;
                                    sequence.Add(pose, model);
                                    if (lids && !sequence.Armed)
                                    {
                                        using var feedback = new UINotificationFeedbackGenerator();
                                        feedback.NotificationOccurred(UINotificationFeedbackType.Success);
                                    }
                                    return false;
                                }
                            }
                        }
                        // Use the same uncropped reader during positioning and burst corrections.
                        modelPreview = ReadPoints(depth, camera, cameraToHead, left, right, angle, null, depthTime,
                            metadata, preview: true).Model;
                    }
                    else if (requested)
                    {
                        shot = ReadPoints(depth, camera, cameraToHead, left, right, angle, Burst, depthTime).Shot;
                        if (shot is not null) ReadColor(frame, camera, shot, cameraToHead);
                        return false;
                    }
                    else cloud = ReadPoints(depth, camera, cameraToHead, left, right, angle, null, depthTime).Shot;
                }
            }
            if (cloud is { Points.Length: 0 }) cloud = null;
            if (!timing.ShowPreview(frame.Timestamp, cloud is not null || modelPreview is { Samples.Length: > 0 })) return false;
            var cameraPose = Numerics(camera.Transform);
            var worldToClip = Projection(camera, viewport);
            var cameraMmToClip = RawPointCloudView.LiveProjection(cameraPose, cameraPose, worldToClip);
            ReadColor(frame, camera, null, cameraMmToClip, viewport);
            PreviewProjection = RawPointCloudView.LiveProjection(headPose, cameraPose, worldToClip);
            TrackedEyes = Angle.HasValue ? (left, right) : null;
            Preview = cloud;
            ModelPreview = modelPreview;
            return true;
        }
        finally { foreach (var anchor in anchors) anchor.Dispose(); }
    }

    private Matrix4x4 Projection(ARCamera camera, CGSize viewport)
    {
        scene ??= Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController()?.View?.Window?.WindowScene;
        var orientation = (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)
            ? scene?.EffectiveGeometry.InterfaceOrientation : scene?.InterfaceOrientation) ?? UIInterfaceOrientation.Portrait;
        if (orientation == UIInterfaceOrientation.Unknown) orientation = UIInterfaceOrientation.Portrait;
        return WorldToClip(camera, orientation, viewport);
    }

    private unsafe bool ReadColor(ARFrame frame, ARCamera camera, RawDepthShot? shot,
        Matrix4x4 transform, CGSize viewport = default, FaceSample[]? samples = null)
    {
        using var buffer = frame.CapturedImage;
        if (buffer is null || buffer.PlaneCount != 2 ||
            buffer.PixelFormatType != CVPixelFormatType.CV420YpCbCr8BiPlanarFullRange ||
            buffer.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success)
        {
            if (shot is null && samples is null) Background = [];
            return false;
        }
        try
        {
            int yStride = checked((int)buffer.GetBytesPerRowOfPlane(0));
            int uvStride = checked((int)buffer.GetBytesPerRowOfPlane(1));
            var y = new ReadOnlySpan<byte>((void*)buffer.GetBaseAddress(0), checked(yStride * (int)buffer.GetHeightOfPlane(0)));
            var uv = new ReadOnlySpan<byte>((void*)buffer.GetBaseAddress(1), checked(uvStride * (int)buffer.GetHeightOfPlane(1)));
            var k = camera.Intrinsics;
            var color = new CameraColorFrame(y, yStride, uv, uvStride, (int)buffer.Width, (int)buffer.Height,
                new(k.M11, k.M22), new(k.M13, k.M23));
            if (samples is not null)
            {
                if (!Matrix4x4.Invert(transform, out var inverse)) return false;
                for (int i = 0; i < samples.Length; i++)
                {
                    var point = Vector3.Transform(samples[i].Position * .001f, inverse);
                    samples[i] = samples[i] with { Color = color.Sample(point) };
                }
                return true;
            }
            if (shot is not null)
            {
                color.Colorize(shot, transform);
                return true;
            }
            int w = (int)Math.Ceiling(viewport.Width), h = (int)Math.Ceiling(viewport.Height);
            if (Background.Length != w * h) Background = new uint[checked(w * h)];
            color.DrawPreview(Background, w, h, transform);
            return true;
        }
        finally { buffer.Unlock(CVPixelBufferLock.ReadOnly); }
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

    private static unsafe (RawDepthShot? Shot, FaceFrame? Model) ReadPoints(AVDepthData depth, ARCamera camera,
        Matrix4x4 cameraToHead, Vector3 left, Vector3 right, CaptureAngle angle, RawDepthBurst? burst,
        double timestamp, FaceFrame? metadata = null, bool preview = false)
    {
        using var metric = depth.ConvertToDepthDataType(CVPixelFormatType.DepthFloat32);
        using var map = metric.DepthDataMap;
        using var calibration = metric.CameraCalibrationData;
        using var table = calibration?.InverseLensDistortionLookupTable;
        var k = calibration?.IntrinsicMatrix ?? camera.Intrinsics;
        var size = calibration?.IntrinsicMatrixReferenceDimensions ?? camera.ImageResolution;
        var lens = calibration?.LensDistortionCenter ?? default;
        if (map.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success) return default;
        try
        {
            int stride = checked((int)map.BytesPerRow / sizeof(float));
            var values = new ReadOnlySpan<float>((void*)map.BaseAddress, checked(stride * (int)map.Height));
            var correction = table is null ? default : new ReadOnlySpan<float>((void*)table.Bytes, (int)table.Length / sizeof(float));
            int width = (int)map.Width, height = (int)map.Height;
            Vector2 reference = new((float)size.Width, (float)size.Height), focal = new(k.M11, k.M22);
            Vector2 principal = new(k.M13, k.M23), center = new((float)lens.X, (float)lens.Y);
            if (metadata is not null)
            {
                var samples = FaceFrame.ReadDepth(values, width, height, stride, reference, focal, principal,
                    center, correction, cameraToHead, preview);
                return (null, metadata with { Width = width, Height = height, Samples = samples });
            }
            if (burst is not null)
                return (burst.Add(values, width, height, stride, reference, focal, principal, center, correction,
                    cameraToHead, left, right, angle, timestamp), null);
            return (RawDepthPoints.Read(values, width, height, stride, reference, focal, principal, center, correction,
                cameraToHead, left, right, angle, step: Math.Max(3, (width + 159) / 160)), null);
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
        pendingFrame?.Dispose();
        pendingFrame = null;
        Array.Clear(Background);
        Background = [];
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
