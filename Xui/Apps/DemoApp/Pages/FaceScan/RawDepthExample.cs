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
    private readonly List<Vector3[]> captures = [];
    private Vector3 center;
    private RawDepthCapture? capture;
    private FaceCameraPreview? cameraPreview;
    private int generation;
    private long total;
    private bool finished, finishAfterShot;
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
        foreach (var button in new Button[] {
            new() { Text = "Capture", Clicked = RequestShot },
            new() { Text = "Done", Variant = ButtonVariant.Outline, Clicked = Done } })
        {
            button.MinimumHeight = 44;
            button[FlexBox.Grow] = 1;
            actions.Add(button);
        }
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
            if (finishAfterShot) Done();
            return;
        }
        if (capture.Update(cameraPreview, deadline.HasValue, out var shot))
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
                count.Text = $"{captures.Count} capture{(captures.Count == 1 ? "" : "s")} · {total:N0} points";
            }
            else feedback = "No points within 10 cm. Reposition and capture again.";
        }
        else if (deadline is TimeSpan limit && current >= limit)
        {
            deadline = null;
            feedback = "Depth frame missed. Tap Capture to retry.";
        }
        if (!deadline.HasValue && finishAfterShot) { Done(); return; }
        var (width, height) = capture.Resolution;
        status.Text = capture.Probing ? "Checking available depth resolutions…" :
            deadline.HasValue ? "Capturing depth…" : feedback ??
            (capture.Markers is null ? "Looking for eyes…" : width == 0 ? "Waiting for depth…" : $"{width} × {height} depth · 10 cm radius");
        RequestAnimationFrame();
    }

    private void Done()
    {
        if (deadline.HasValue) { finishAfterShot = true; return; }
        if (finished) return;
        finished = true;
        Stop();
        actions.Clear();
        status.Text = captures.Count == 0 ? "No depth points captured." : "Drag to rotate · pinch to zoom";
        stage.Content = GetService(typeof(IImage)) is IImage image ? new RawPointCloudView(image, captures, center) : null;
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
        if (change.Phase == NavigationPhase.WillDisappear) { finishAfterShot = false; Stop(); }
        if (change.Phase == NavigationPhase.Disappeared) captures.Clear();
    }

    protected override void OnDeactivate()
    {
        Stop();
        base.OnDeactivate();
    }
}
#endif
