#if IOS
using System.Numerics;
using AVFoundation;
using CoreFoundation;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class RawDepthExample : Example, INavigationAware
{
    private readonly FaceSurfaceView preview = new() { ShowHeadOrigin = true };
    private readonly Border stage = new();
    private readonly Label status = Text("Opening TrueDepth camera…", 15);
    private readonly Label count = Text("0 captures", 14);
    private readonly FlexBox actions = new() { ColumnGap = 12 };
    private readonly List<Vector3[]> captures = new(3);
    private static readonly int[] Angles = [0, -30, 30];
    private static readonly string[] Poses = ["front", "left 30°", "right 30°"];
    private readonly Button shutter = new() { Text = "Capture front", MinimumHeight = 44 };
    private readonly VerticalStack sliders = new();
    private CancellationTokenSource? alignment;
    private Vector3 center;
    private RawDepthCapture? capture;
    private FaceCameraPreview? cameraPreview;
    private int generation;
    private long total;
    private bool finished;
    private TimeSpan? deadline;
    private TimeSpan clock;
    private string? feedback;

    public RawDepthExample()
    {
        Title = "Raw depth point cloud";
        stage.Content = preview;
        stage[FlexBox.Grow] = 1;
        stage[FlexBox.Basis] = 0;
        var rows = new FlexBox { FlexDirection = FlexBox.Direction.Column, Margin = 12, RowGap = 8 };
        rows.Add(stage);
        rows.Add(status);
        rows.Add(count);
        rows.Add(sliders);
        shutter.Clicked = RequestShot;
        shutter[FlexBox.Grow] = 1;
        actions.Add(shutter);
        rows.Add(actions);
        Content = rows;
    }

    private void Start()
    {
        if (!FaceCapture.Supported) { status.Text = "Requires a front TrueDepth camera."; return; }
        int request = ++generation;
        AVCaptureDevice.RequestAccessForMediaType(AVAuthorizationMediaType.Video, granted =>
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (request != generation || finished) return;
                if (!granted) { status.Text = "Allow camera access in Settings, then reopen."; return; }
                if (GetService(typeof(IImage)) is not IImage image) { status.Text = "Camera preview unavailable."; return; }
                cameraPreview = new FaceCameraPreview(image);
                preview.CameraImage = image;
                capture = new RawDepthCapture();
                capture.Start();
                feedback = null;
                RequestAnimationFrame();
            }));
    }

    private void RequestShot()
    {
        if (deadline.HasValue || capture is not { Probing: false, Markers: not null }) return;
        feedback = null;
        if (!capture.InPose(Angles[captures.Count])) return;
        deadline = clock + TimeSpan.FromSeconds(2);
        status.Text = "Capturing depth…";
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        base.AnimateCore(previous, current);
        clock = current;
        if (capture is null || cameraPreview is null) return;
        if (capture.Error is string error)
        {
            Stop();
            status.Text = error;
            return;
        }
        if (capture.Update(cameraPreview, deadline.HasValue ? Angles[captures.Count] : null, out var shot))
        {
            preview.Surface = capture.Markers;
            preview.InvalidateRender();
        }
        if (shot is not null)
        {
            deadline = null;
            if (shot.Length > 0)
            {
                if (captures.Count == 0) center = capture.CaptureCenter;
                captures.Add(shot);
                total += shot.Length;
                if (captures.Count < 3) shutter.Text = $"Capture {Poses[captures.Count]}";
                count.Text = $"{captures.Count} capture{(captures.Count == 1 ? "" : "s")} · {total:N0} points";
            }
            else feedback = "No depth in the capture area. Tap to retry.";
        }
        else if (deadline is TimeSpan limit && current >= limit)
        {
            deadline = null;
            feedback = "Depth frame missed. Tap Capture to retry.";
        }
        if (captures.Count == 3) { Review(); return; }
        var (width, height) = capture.Resolution;
        status.Text = capture.Probing ? "Checking available depth resolutions…" :
            deadline.HasValue ? "Capturing depth…" :
            capture.Yaw is not float yaw ? "Looking for eyes…" : width == 0 ? "Waiting for depth…" :
            $"{width} × {height} · {Math.Abs(yaw):F0}° {(yaw < -1 ? "left" : yaw > 1 ? "right" : "front")} · " +
            (feedback ?? (capture.InPose(Angles[captures.Count]) ? "Ready to capture" : $"Face {Poses[captures.Count]}"));
        RequestAnimationFrame();
    }

    private void Review()
    {
        finished = true;
        Stop();
        actions.Clear();
        status.Text = "Aligning both sides to the front…";
        if (GetService(typeof(IImage)) is not IImage image) { status.Text = "Point viewer unavailable."; return; }
        var shots = captures.ToArray();
        var viewer = new RawPointCloudView(image, shots, center);
        stage.Content = viewer;
        alignment = new CancellationTokenSource();
        _ = FitSides(viewer, shots, center, alignment.Token);
    }

    private async Task FitSides(RawPointCloudView viewer, Vector3[][] shots, Vector3 pivot, CancellationToken token)
    {
        try
        {
            var fits = await Task.Run(() =>
            {
                var front = new PointCloudAlignment(shots[0], pivot);
                return (Left: front.Align(shots[1], token), Right: front.Align(shots[2], token));
            }, token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested) return;
                AddSlider(true, fits.Left);
                AddSlider(false, fits.Right);
                status.Text = "Drag to rotate · pinch to zoom";
                var next = new Button { Text = "Next", MinimumHeight = 44 };
                next.Clicked = () =>
                {
                    status.Text = "VR headset geometry · planned";
                    actions.Clear();
                };
                next[FlexBox.Grow] = 1;
                actions.Add(next);
            });
            void AddSlider(bool left, CloudFit fit)
            {
                viewer.SetAlignment(left, fit, 1);
                sliders.Add(new CloudAlignmentSlider(left, fit, fraction => viewer.SetAlignment(left, fit, fraction)));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Stop()
    {
        generation++;
        deadline = null;
        capture?.Dispose();
        capture = null;
        preview.Surface = null;
        preview.CameraImage = null;
        cameraPreview?.Dispose();
        cameraPreview = null;
        preview.InvalidateRender();
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase == NavigationPhase.Appeared && !finished && capture is null) Start();
        if (change.Phase == NavigationPhase.WillDisappear) Stop();
        if (change.Phase == NavigationPhase.Disappeared)
        {
            alignment?.Cancel();
            alignment?.Dispose();
            alignment = null;
            captures.Clear();
            if (finished)
            {
                sliders.Clear();
                actions.Clear();
                stage.Content = null;
            }
        }
    }

    protected override void OnDeactivate()
    {
        Stop();
        base.OnDeactivate();
    }
}
#endif
