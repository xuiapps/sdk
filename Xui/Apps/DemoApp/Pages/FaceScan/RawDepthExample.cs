#if IOS
using AVFoundation;
using CoreFoundation;
using GameController;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class RawDepthExample : Example, INavigationAware
{
    private readonly Border body = new(), viewport = new(), controls = new();
    private readonly Label status = Text("Opening TrueDepth camera…", 15);
    private readonly FlexBox actions = new() { ColumnGap = 8 };
    private readonly FlexBox panel = new() { FlexDirection = FlexBox.Direction.Column, RowGap = 8 };
    private readonly RawCaptureSet captures = new();
    private readonly RawCaptureGuide guide;
    private readonly FaceSurfaceView live = new();
    private readonly ScanSettings settings = new();
    private readonly ScanStages tabs;
    private ScanStage stage, available;
    private RawDepthCapture? capture;
    private FaceCameraPreview? camera;
    private int generation;
    private bool spaceDown, opening, fitting;
    private int? requestedTarget;
    private TimeSpan clock, deadline;
    private RawPointCloudView? viewer;
    private GeometryPlannerExample? planner;
    private SmoothingSlider? smoothingSlider;
    private CancellationTokenSource? alignment, smoothing;
    private ScanStage? pending;
    private bool active;

    public RawDepthExample()
    {
        Title = "Raw depth point cloud";
        guide = new(captures);
        tabs = new(Open);
        viewport[FlexBox.Grow] = 1; viewport[FlexBox.Basis] = 0;
        panel.Add(viewport); panel.Add(controls); panel.Add(status); panel.Add(actions);
        body[FlexBox.Grow] = 1; body[FlexBox.Basis] = 0;
        var rows = new FlexBox { FlexDirection = FlexBox.Direction.Column, Margin = 8, RowGap = 6 };
        rows.Add(body); rows.Add(tabs); Content = rows;
    }

    private void Unlock(ScanStage step)
    {
        if (step > available) available = step;
        tabs.Update(stage, available);
    }

    private void Open(ScanStage next)
    {
        if (!active || next > available || requestedTarget.HasValue) return;
        pending = null;
        if (next == ScanStage.Capture)
        {
            stage = next; tabs.Update(stage, available);
            body.Content = panel; viewport.Content = live;
            viewport.MinimumHeight = 0; viewport.MaximumHeight = System.Runtime.InteropServices.NFloat.PositiveInfinity;
            controls.Content = guide;
            CaptureActions();
            if (capture is null && !opening) Start();
            return;
        }
        if (!captures.Full) return;
        if (stage == ScanStage.Capture) StopCamera();
        if (viewer is null) Review();
        if (viewer is null) return;
        if (next == ScanStage.Clouds || fitting || smoothingSlider?.Updating == true)
        {
            stage = ScanStage.Clouds; tabs.Update(stage, available);
            body.Content = panel; viewport.Content = viewer;
            viewport.MaximumHeight = Math.Clamp((float)Frame.Width * 9 / 16, 110, 260);
            controls.Content = selection;
            actions.Clear(); ActionButton("Next", () =>
            {
                pending = ScanStage.Controls; InputsReady();
            });
            status.Text = fitting ? "Aligning point clouds…" : "Drag to rotate · pinch to zoom";
            if (next != ScanStage.Clouds) pending = next;
            return;
        }
        stage = next; tabs.Update(stage, available);
        if (planner is null)
        {
            if (GetService(typeof(IImage)) is not IImage image) return;
            planner = new(viewer.CopyForPlanner(image), settings) { Navigate = Open, Ready = Unlock, Export = MaskDownload.Present };
            body.Content = planner;
            planner.Open(next);
            _ = planner.ComputeAsync(captures.ReferenceIndex, callback => DispatchQueue.MainQueue.DispatchAsync(callback));
        }
        else { body.Content = planner; planner.Open(next); }
    }

    private void ActionButton(string title, Action run)
    {
        var b = new Button { Text = title, MinimumHeight = 44, Clicked = run };
        b[FlexBox.Grow] = 1; actions.Add(b);
    }

    private void CaptureActions()
    {
        actions.Clear(); ActionButton("Capture", RequestShot);
        if (captures.Full) ActionButton("Next", () => Open(ScanStage.Clouds));
    }

    private void Start()
    {
        if (!FaceCapture.Supported) { status.Text = "Requires a front TrueDepth camera."; return; }
        opening = true;
        int request = ++generation;
        AVCaptureDevice.RequestAccessForMediaType(AVAuthorizationMediaType.Video, granted =>
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (request != generation || !active) return;
                opening = false;
                if (!granted) { status.Text = "Allow camera access in Settings, then reopen."; return; }
                if (GetService(typeof(IImage)) is not IImage image) { status.Text = "Camera preview unavailable."; return; }
                live.CameraImage = image;
                camera = new FaceCameraPreview(image);
                capture = new RawDepthCapture(); capture.Start(); RequestAnimationFrame();
            }));
    }

    private void RequestShot()
    {
        if (requestedTarget.HasValue || capture is not { Probing: false, Angle: { } angle } ||
            RawCaptureSet.Target(angle) is not { } target) return;
        requestedTarget = target; deadline = clock + TimeSpan.FromSeconds(3);
        capture.Burst.Reset();
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        base.AnimateCore(previous, current);
        clock = current;
        if (capture is null || camera is null) return;
        if (capture.Error is { } error) { StopCamera(); status.Text = error; return; }
        bool pressed = GCKeyboard.CoalescedKeyboard?.KeyboardInput?.GetButton(GCKeyCode.Spacebar)?.IsPressed == true;
        if (pressed && !spaceDown) RequestShot();
        spaceDown = pressed;
        if (capture.Update(camera, requestedTarget.HasValue, out var shot)) live.InvalidateRender();
        if (guide.Current != capture.Angle) { guide.Current = capture.Angle; guide.InvalidateRender(); }
        int? target = capture.Angle is { } angle ? RawCaptureSet.Target(angle) : null;
        if (requestedTarget.HasValue)
        {
            if (target != requestedTarget || current >= deadline)
            { requestedTarget = null; capture.Burst.Reset(); }
            else if (shot is not null && RawCaptureSet.Target(shot.Angle) == requestedTarget && captures.Add(shot))
            {
                requestedTarget = null; ResetReview();
                if (captures.Full) Unlock(ScanStage.Clouds);
                CaptureActions(); guide.InvalidateRender();
            }
        }
        status.Text = capture.Probing ? "Checking TrueDepth resolution…" :
            requestedTarget.HasValue ? "Hold still · capturing…" :
            target.HasValue && captures.HasTarget(target.Value) ? (captures.Full ? "3 of 3 · Next, or Capture to retake this pose" : "Pose captured · turn to an unticked dot") :
            target.HasValue ? "On target · tap Capture" : "Rotate your head to match a dot";
        RequestAnimationFrame();
    }

    private ScanSelection? selection;
    private void Review()
    {
        if (GetService(typeof(IImage)) is not IImage image) { status.Text = "Point viewer unavailable."; return; }
        var shots = captures.Shots.ToArray();
        int reference = captures.ReferenceIndex;
        viewer = new RawPointCloudView(image, shots, shots[reference].Center);
        selection = new ScanSelection(shots, i => viewer?.SelectCloud(i));
        smoothingSlider = new(radius => Smooth(shots, radius), settings.CloudRadius);
        selection.Add(smoothingSlider);
        fitting = true;
        alignment = new();
        _ = FitAsync(shots, reference, alignment.Token);
        Smooth(shots, settings.CloudRadius);
    }

    private void InputsReady()
    {
        if (fitting || smoothingSlider?.Updating == true) return;
        Unlock(ScanStage.Controls);
        if (pending is { } next) Open(next);
        else if (stage == ScanStage.Clouds) status.Text = "Drag to rotate · pinch to zoom";
    }

    private async Task FitAsync(RawDepthShot[] shots, int reference, CancellationToken token)
    {
        try
        {
            var results = await Task.Run(() => PointCloudAlignment.AlignCaptures(shots, reference, token), token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested || viewer is null) return;
                for (int i = 0; i < shots.Length; i++) if (i != reference) viewer.SetAlignment(i, results[i]);
                fitting = false; InputsReady();
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Smooth(RawDepthShot[] shots, int radius)
    {
        Cancel(ref smoothing);
        planner?.Close(); planner = null;
        settings.CloudRadius = radius;
        if (smoothingSlider is null) return;
        smoothingSlider.Updating = radius != 0;
        if (radius == 0)
        {
            smoothingSlider.RmsShiftMm = 0; smoothingSlider.InvalidateRender();
            viewer?.ShowSmoothed(null); InputsReady(); return;
        }
        smoothingSlider.InvalidateRender(); smoothing = new();
        _ = SmoothAsync(shots, radius, smoothing.Token);
    }

    private async Task SmoothAsync(RawDepthShot[] shots, int radius, CancellationToken token)
    {
        try
        {
            await Task.Delay(80, token).ConfigureAwait(false);
            var (positions, shift) = await Task.Run(() => CloudSmoothing.ApplyAll(shots, radius, token), token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested || smoothingSlider is null) return;
                viewer?.ShowSmoothed(positions);
                smoothingSlider.RmsShiftMm = shift; smoothingSlider.Updating = false;
                smoothingSlider.InvalidateRender(); InputsReady();
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void StopCamera()
    {
        generation++; requestedTarget = null; opening = spaceDown = false;
        capture?.Dispose(); capture = null;
        live.CameraImage = null;
        camera?.Dispose(); camera = null;
        guide.Current = null;
    }

    private static void Cancel(ref CancellationTokenSource? source)
    { source?.Cancel(); source?.Dispose(); source = null; }

    private void ResetReview()
    {
        Cancel(ref alignment); Cancel(ref smoothing);
        planner?.Close(); planner = null; viewer = null; selection = null; smoothingSlider = null;
        fitting = false; pending = null;
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase == NavigationPhase.Appeared) { active = true; Open(stage); }
        if (change.Phase == NavigationPhase.WillDisappear) { active = false; pending = null; StopCamera(); }
        if (change.Phase == NavigationPhase.Disappeared && change.Direction == NavigationDirection.Backward &&
            change.Role == NavigationRole.Outgoing) { ResetReview(); captures.Clear(); }
    }

    protected override void OnDeactivate() { StopCamera(); base.OnDeactivate(); }
}
#endif
