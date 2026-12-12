#if IOS
using System.Diagnostics;
using System.Numerics;
using ARKit;
using AVFoundation;
using CoreVideo;
using Foundation;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

internal sealed class RawDepthCapture : ARSessionDelegate
{
    // ARVideoFormat reports RGB dimensions. Rank the actual depth buffers each
    // front TrueDepth configuration delivers instead of assuming they match RGB.
    private readonly ARVideoFormat[] formats = ARFaceTrackingConfiguration.GetSupportedVideoFormats()
        .Where(f => f.CaptureDeviceType == AVCaptureDeviceType.BuiltInTrueDepthCamera)
        .OrderByDescending(f => f.FramesPerSecond).ToArray();
    private ARSession? session;
    private readonly Stopwatch probeClock = new();
    private int index, bestIndex = -1;
    private long bestArea;
    private double lastFrame = -1;
    private double lastDepth = -1;
    private double lastPreview = -1;
    internal bool Probing { get; private set; } = true;
    internal string? Error { get; private set; }
    internal (int Width, int Height) Resolution { get; private set; }
    internal FaceSurface? Markers { get; private set; }

    internal void Start()
    {
        if (formats.Length == 0) Error = "Front TrueDepth capture is unavailable.";
        else RunFormat(0);
    }

    private void RunFormat(int i)
    {
        CloseSession();
        index = i;
        lastDepth = lastFrame = lastPreview = -1;
        Markers = null;
        Resolution = default;
        session = new ARSession { Delegate = this };
        using var config = new ARFaceTrackingConfiguration { VideoFormat = formats[i] };
        session.Run(config, ARSessionRunOptions.ResetTracking | ARSessionRunOptions.RemoveExistingAnchors);
        probeClock.Restart();
    }

    private void NextFormat()
    {
        if (index + 1 < formats.Length)
        {
            RunFormat(index + 1);
            return;
        }
        Probing = false;
        if (bestIndex < 0) Error = "No depth frames received. Reopen to try again.";
        else if (index != bestIndex) RunFormat(bestIndex);
    }

    internal bool Update(FaceCameraPreview preview, bool requested, out Vector3[]? shot)
    {
        shot = null;
        if (Probing && probeClock.Elapsed.TotalSeconds >= 4) { NextFormat(); return false; }
        using var frame = session?.CurrentFrame;
        if (frame is null || lastFrame == frame.Timestamp) return false;
        lastFrame = frame.Timestamp;
        using var camera = frame.Camera;
        var anchors = frame.Anchors;
        try
        {
            var face = anchors.OfType<ARFaceAnchor>().FirstOrDefault(f => f.IsTracked);
            var headPose = face is null ? default : FaceCapture.Numerics(face.Transform);
            bool refresh = frame.Timestamp - lastPreview >= 1.0 / 24;
            if (refresh)
            {
                lastPreview = frame.Timestamp;
                preview.Update(frame);
                Markers = face is null ? null : new FaceSurface([], [], [],
                    FaceCapture.Eye(face.LeftEyeTransform), FaceCapture.Eye(face.RightEyeTransform))
                    { FaceToClip = FaceCapture.FaceToClip(camera, headPose) };
            }
            using var depth = frame.CapturedDepthData;
            if (depth is null || lastDepth == frame.CapturedDepthDataTimestamp || Math.Abs(frame.Timestamp - frame.CapturedDepthDataTimestamp) > 0.035) return refresh;
            lastDepth = frame.CapturedDepthDataTimestamp;
            using var map = depth.DepthDataMap;
            Resolution = ((int)map.Width, (int)map.Height);
            if (Probing)
            {
                long area = (long)Resolution.Width * Resolution.Height;
                if (area > bestArea) (bestArea, bestIndex) = (area, index);
                NextFormat();
                return true;
            }
            if (requested && face is not null && Matrix4x4.Invert(headPose, out var worldToHead))
            {
                var center = (FaceCapture.Eye(face.LeftEyeTransform) + FaceCapture.Eye(face.RightEyeTransform)) / 2;
                shot = ReadPoints(depth, camera, FaceCapture.Numerics(camera.Transform) * worldToHead, center);
                if (shot is not null) CaptureCenter = center;
            }
            return refresh || shot is not null;
        }
        finally { foreach (var anchor in anchors) anchor.Dispose(); }
    }

    internal Vector3 CaptureCenter { get; private set; }

    private static unsafe Vector3[]? ReadPoints(AVDepthData depth, ARCamera camera, Matrix4x4 cameraToHead, Vector3 center)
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
            return RawDepthPoints.Read(values, (int)map.Width, (int)map.Height, stride,
                new((float)size.Width, (float)size.Height), new(k.M11, k.M22), new(k.M13, k.M23),
                new((float)lens.X, (float)lens.Y), correction, cameraToHead, center);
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
            foreach (var format in formats) format.Dispose();
        }
        base.Dispose(disposing);
    }
}
#endif
