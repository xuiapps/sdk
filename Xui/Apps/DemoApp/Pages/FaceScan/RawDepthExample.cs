#if IOS
using GameController;
using Foundation;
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
    private RawPointCloudView? preview;
    private readonly Border stage = new();
    private readonly Label status = Text("Opening TrueDepth camera…", 15);
    private readonly Label count = Text("0 / 12 captures", 14);
    private readonly FlexBox actions = new() { ColumnGap = 12 };
    private readonly RawCaptureSet captures = new();
    private readonly RawCaptureGuide guide;
    private readonly Border controls = new();
    private readonly Button shutter = new() { Text = "Capture", MinimumHeight = 44 };
    private readonly string scanDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RawDepthScans");
    private string ScanPath => Path.Combine(scanDir, "previous.xuiscan");
    private bool capturing, busy, fitting;
    private Action? pendingPlanner;
    private RawPointCloudView? viewer;
    private CancellationTokenSource? alignment, smoothing;
    private SmoothingSlider? smoothingSlider;
    private bool spaceDown, reviewAfterShot;
    private RawDepthCapture? capture;

    private int generation;
    private long total;
    private bool finished;
    private TimeSpan? deadline;
    private TimeSpan clock;
    private string? feedback;

    public RawDepthExample()
    {
        Title = "Raw depth point cloud";

        stage[FlexBox.Grow] = 1;
        stage[FlexBox.Basis] = 0;
        var rows = new FlexBox { FlexDirection = FlexBox.Direction.Column, Margin = 12, RowGap = 8 };
        rows.Add(stage);
        guide = new(captures);
        controls.Content = guide;
        rows.Add(controls);
        rows.Add(status);
        rows.Add(count);
        rows.Add(actions);
        Content = rows;
    }

    private void ActionButton(string title, Action action)
    {
        var button = new Button { Text = title, MinimumHeight = 44, Clicked = action };
        button[FlexBox.Grow] = 1;
        actions.Add(button);
    }

    private void Open()
    {
        if (capturing) { Start(); return; }
        if (!File.Exists(ScanPath)) { BeginCapture(); return; }
        status.Text = "Open the saved scan or start a new one.";
        controls.Content = null;
        count.Text = "";
        actions.Clear();
        ActionButton("Continue previous scan", () => _ = LoadAsync());
        ActionButton("Scan again", BeginCapture);
    }

    private async Task LoadAsync()
    {
        if (busy) return;
        busy = true;
        int request = generation;
        status.Text = "Loading saved point clouds…";
        try
        {
            var loaded = await Task.Run(() => RawScanFile.Load(ScanPath)).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (request != generation) return;
                busy = false;
                foreach (var shot in loaded) { captures.Add(shot); total += shot.Points.Length; }
                Next();
            });
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException)
        {
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (request != generation) return;
                busy = false;
                status.Text = "Saved scan could not be opened. You can scan again.";
            });
        }
    }

    private void BeginCapture()
    {
        if (busy) return;
        capturing = true;
        controls.Content = guide;
        count.Text = "0 / 12 captures";
        actions.Clear();
        shutter.Clicked = RequestShot;
        shutter[FlexBox.Grow] = 1;
        actions.Add(shutter);
        ActionButton("Next", Next);
        Start();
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
                preview = new RawPointCloudView(image);
                stage.Content = preview;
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
        capture.Burst.Reset();
        deadline = clock + TimeSpan.FromSeconds(3);
        status.Text = "Hold still · capturing 3 depth frames…";
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        base.AnimateCore(previous, current);
        clock = current;
        if (capture is null || preview is null) return;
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
        if (capture.Update(deadline.HasValue, out var shot))
        {
            preview.ShowLive(capture.Preview);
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
            else feedback = "No repeatable depth in this view. Hold still and tap Capture.";
        }
        else if (deadline is TimeSpan limit && current >= limit)
        {
            deadline = null;
            capture.Burst.Reset();
            feedback = "Hold still and tap Capture to retry.";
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
            deadline.HasValue ? $"Hold still · {capture.Burst.Count} / {RawDepthBurst.FrameCount} depth frames" : feedback ??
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
        var shots = captures.Shots.ToArray();
        viewer = new RawPointCloudView(image, shots, shots[reference].Center);
        stage.MaximumHeight = Math.Clamp((float)Frame.Width * 9 / 16, 110, 260);
        stage.Content = viewer;
        void Select(int index)
        {
            viewer.SelectCloud(index);
            count.Text = index < 0 ? $"Reference · Scan {reference + 1} · {total:N0} points" :
                $"Scan {index + 1} · {shots[index].Points.Length:N0} points · dark gray 0 to white 1";
        }
        var selection = new ScanSelection(shots, Select);
        smoothingSlider = new(radius => Smooth(shots, radius)) { Estimated = shots.Any(s => s.Grid?.Estimated == true) };
        selection.Add(smoothingSlider);
        controls.Content = selection;
        Smooth(shots, CloudSmoothing.DefaultRadiusPixels);
        Select(-1);
        ActionButton("Save Scan", () => _ = SaveAsync());
        ActionButton("Next", () =>
        {
            pendingPlanner = () =>
            {
                if (!this.TryFindExampleNavigation(out var navigation) || viewer is null ||
                    GetService(typeof(IImage)) is not IImage target) { status.Text = "Planner view unavailable."; return; }
                var page = new GeometryPlannerExample(viewer.CopyForPlanner(target));
                navigation!.PushExamplePage(page);
                _ = page.ComputeAsync(reference, callback => DispatchQueue.MainQueue.DispatchAsync(callback));
            };
            status.Text = "Preparing geometry planner…";
            OpenPlannerIfReady();
        });
        if (shots.Length > 1)
        {
            fitting = true;
            status.Text = "Aligning point clouds…";
            alignment = new CancellationTokenSource();
            _ = FitClouds(shots, reference, alignment.Token);
        }
        else status.Text = "Drag to rotate · pinch to zoom";
    }

    private void OpenPlannerIfReady()
    {
        if (busy || fitting || smoothingSlider?.Updating == true || pendingPlanner is null) return;
        var open = pendingPlanner;
        pendingPlanner = null;
        status.Text = "Drag to rotate · pinch to zoom";
        open();
    }

    private void Smooth(RawDepthShot[] shots, int radius)
    {
        smoothing?.Cancel();
        smoothing?.Dispose();
        smoothing = null;
        if (smoothingSlider is null) return;
        smoothingSlider.Updating = radius != 0;
        if (radius == 0) smoothingSlider.RmsShiftMm = 0;
        smoothingSlider.InvalidateRender();
        if (radius == 0) { viewer?.ShowSmoothed(null); OpenPlannerIfReady(); return; }
        smoothing = new();
        _ = SmoothAsync(shots, radius, smoothing.Token);
    }

    private async Task SmoothAsync(RawDepthShot[] shots, int radius, CancellationToken token)
    {
        try
        {
            await Task.Delay(80, token).ConfigureAwait(false);
            var (positions, shift) = await Task.Run(() => CloudSmoothing.ApplyAll(shots, radius, token), token)
                .ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested || smoothingSlider is null) return;
                viewer?.ShowSmoothed(positions);
                smoothingSlider.RmsShiftMm = shift;
                smoothingSlider.Updating = false;
                smoothingSlider.InvalidateRender();
                OpenPlannerIfReady();
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task FitClouds(RawDepthShot[] clouds, int reference, CancellationToken token)
    {
        try
        {
            var results = await Task.Run(() => PointCloudAlignment.AlignCaptures(clouds, reference, token), token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested || viewer is null) return;
                for (int i = 0; i < clouds.Length; i++)
                    if (i != reference) viewer.SetAlignment(i, results[i]);
                fitting = false;
                if (!busy) status.Text = "Drag to rotate · pinch to zoom";
                OpenPlannerIfReady();
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task SaveAsync()
    {
        if (busy) return;
        int request = generation;
        busy = true;
        var raw = captures.Shots.ToArray();
        status.Text = "Saving point clouds…";
        string message;
        try
        {
            await Task.Run(() =>
            {
                Directory.CreateDirectory(scanDir);
                using var error = NSFileManager.SetSkipBackupAttribute(scanDir, true);
                if (error is not null) throw new IOException(error.LocalizedDescription);
                RawScanFile.Save(ScanPath, raw);
            }).ConfigureAwait(false);
            message = "Scan saved on this iPhone.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            message = "Could not save this scan. Tap Save Scan to retry.";
        }
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            if (request == generation) { busy = false; status.Text = message; OpenPlannerIfReady(); }
        });
    }

    private void Stop()
    {
        generation++;
        deadline = null;
        reviewAfterShot = false;
        spaceDown = false;
        capture?.Dispose();
        capture = null;
        preview?.ShowLive(null);
        preview = null;
        busy = false;
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase == NavigationPhase.Appeared && !finished && capture is null) Open();
        if (change.Phase == NavigationPhase.WillDisappear) { pendingPlanner = null; Stop(); }
        if (change.Phase == NavigationPhase.Disappeared && change.Direction == NavigationDirection.Backward &&
            change.Role == NavigationRole.Outgoing)
        {
            smoothing?.Cancel();
            smoothing?.Dispose();
            smoothing = null;
            alignment?.Cancel();
            alignment?.Dispose();
            alignment = null;
            captures.Clear();
            if (finished)
            {
                controls.Content = null;
                smoothingSlider = null;
                viewer = null;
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
