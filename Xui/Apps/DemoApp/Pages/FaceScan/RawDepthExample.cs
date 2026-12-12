#if IOS
using GameController;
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
    private readonly Label count = Text("0 / 12 captures", 14);
    private readonly FlexBox actions = new() { ColumnGap = 12 };
    private readonly RawCaptureSet captures = new();
    private readonly RawCaptureGuide guide;
    private readonly Border controls = new();
    private readonly Button shutter = new() { Text = "Capture", MinimumHeight = 44 };
    private readonly VerticalStack sliders = new();
    private CancellationTokenSource? alignment;
    private bool spaceDown, reviewAfterShot;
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
        guide = new(captures);
        controls.Content = guide;
        rows.Add(controls);
        rows.Add(status);
        rows.Add(count);
        shutter.Clicked = RequestShot;
        shutter[FlexBox.Grow] = 1;
        actions.Add(shutter);
        var next = new Button { Text = "Next", Clicked = Next, MinimumHeight = 44 };
        next[FlexBox.Grow] = 1;
        actions.Add(next);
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
        if (finished || captures.Full || deadline.HasValue || capture is not { Probing: false, Angle: not null }) return;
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
            bool pending = reviewAfterShot;
            Stop();
            status.Text = error;
            if (pending && captures.Shots.Count > 0) Next();
            return;
        }
        bool pressed = GCKeyboard.CoalescedKeyboard?.KeyboardInput?.GetButton(GCKeyCode.Spacebar)?.IsPressed == true;
        if (pressed && !spaceDown) RequestShot();
        spaceDown = pressed;
        if (capture.Update(cameraPreview, deadline.HasValue, out var shot))
        {
            preview.Surface = capture.Markers;
            preview.InvalidateRender();
        }
        if (guide.Current != capture.Angle)
        {
            guide.Current = capture.Angle;
            guide.InvalidateRender();
        }
        if (shot is not null)
        {
            deadline = null;
            if (captures.Add(shot))
            {
                total += shot.Points.Length;
                count.Text = $"{captures.Shots.Count} / {RawCaptureSet.Limit} captures · {total:N0} points";
                guide.InvalidateRender();
                if (captures.Full) actions.Remove(shutter);
            }
            else feedback = "No depth in the capture area. Tap to retry.";
        }
        else if (deadline is TimeSpan limit && current >= limit)
        {
            deadline = null;
            feedback = "Depth frame missed. Tap Capture to retry.";
        }
        if (reviewAfterShot && !deadline.HasValue)
        {
            reviewAfterShot = false;
            Next();
            if (finished) return;
        }
        var (width, height) = capture.Resolution;
        status.Text = capture.Probing ? "Checking available depth resolutions…" :
            captures.Full ? "12 captures · tap Next to review" :
            deadline.HasValue ? "Capturing depth…" : feedback ??
            (capture.Angle is not { } angle ? "Looking for eyes…" : width == 0 ? "Waiting for depth…" :
            $"{width} × {height} · {Math.Abs(angle.Yaw):F0}° {(angle.Yaw < -1 ? "left" : angle.Yaw > 1 ? "right" : "front")}");
        RequestAnimationFrame();
    }

    private void Next()
    {
        if (finished) return;
        if (deadline.HasValue) { reviewAfterShot = true; return; }
        if (captures.Shots.Count == 0)
        {
            feedback = "Take a capture first.";
            return;
        }
        finished = true;
        Stop();
        actions.Clear();
        controls.Content = null;
        if (GetService(typeof(IImage)) is not IImage image) { status.Text = "Point viewer unavailable."; return; }
        int reference = captures.ReferenceIndex;
        // Put the fixed cloud first in the viewer. Keep original shot numbers for the controls.
        var order = Enumerable.Range(0, captures.Shots.Count).OrderBy(i => i == reference ? 0 : 1).ToArray();
        var shots = order.Select(i => captures.Shots[i]).ToArray();
        var anchor = shots[0];
        var viewer = new RawPointCloudView(image, shots.Select(s => s.Points).ToArray(), anchor.Center);
        stage.Content = viewer;
        count.Text = $"Reference · shot {reference + 1} · {total:N0} points";
        if (shots.Length == 1) { FinishReview(); return; }
        status.Text = $"Aligning {shots.Length - 1} to the reference…";
        alignment = new CancellationTokenSource();
        _ = FitClouds(viewer, shots, order, alignment.Token);
    }

    private async Task FitClouds(RawPointCloudView viewer, RawDepthShot[] shots, int[] order, CancellationToken token)
    {
        try
        {
            var fits = await Task.Run(() =>
            {
                var anchor = shots[0];
                var solver = new PointCloudAlignment(anchor.Points, anchor.Center, anchor.ToCamera);
                return shots.Skip(1).Select(s => solver.Align(s.Points, token)).ToArray();
            }, token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested) return;
                for (int i = 1; i < shots.Length; i++)
                {
                    int index = i;
                    var fit = fits[i - 1];
                    viewer.SetAlignment(i, fit, 1);
                    var title = $"#{order[i] + 1} · {shots[i].Angle.Yaw:+0;-0;0}°";
                    sliders.Add(new CloudAlignmentSlider(index, title, fit, f => viewer.SetAlignment(index, fit, f)));
                }
                var height = Math.Min(150, fits.Length * 50);
                controls.Content = new ScrollView { Content = sliders, MinimumHeight = height, MaximumHeight = height };
                FinishReview();
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void FinishReview()
    {
        status.Text = "Drag to rotate · pinch to zoom";
        var next = new Button { Text = "Next", MinimumHeight = 44 };
        next.Clicked = () =>
        {
            status.Text = "VR headset geometry · planned";
            actions.Clear();
        };
        next[FlexBox.Grow] = 1;
        actions.Add(next);
    }

    private void Stop()
    {
        generation++;
        deadline = null;
        reviewAfterShot = false;
        spaceDown = false;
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
