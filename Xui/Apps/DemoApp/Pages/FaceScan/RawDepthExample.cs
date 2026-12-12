#if IOS
using GameController;
using Foundation;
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
    private RawPointCloudView? preview;
    private readonly Border stage = new();
    private readonly Label status = Text("Opening TrueDepth camera…", 15);
    private readonly Label count = Text("0 / 12 captures", 14);
    private readonly FlexBox actions = new() { ColumnGap = 12 };
    private readonly RawCaptureSet captures = new();
    private readonly RawCaptureGuide guide;
    private readonly Border controls = new();
    private readonly Button shutter = new() { Text = "Capture", MinimumHeight = 44 };
    private readonly VerticalStack selection = new();
    private readonly string scanDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RawDepthScans");
    private string ScanPath => Path.Combine(scanDir, "previous.xuiscan");
    private bool capturing, busy;
    private RawDepthShot[] shots = [];
    private int[] order = [];
    private CloudFit[] fits = [];
    private float[] fractions = [];
    private int selected = -1;
    private RawPointCloudView? viewer;
    private CancellationTokenSource? alignment;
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
                preview = new RawPointCloudView(image, [Array.Empty<Vector3>()], default);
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
        deadline = clock + TimeSpan.FromSeconds(2);
        status.Text = "Capturing depth…";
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
        order = Enumerable.Range(0, captures.Shots.Count).OrderBy(i => i == reference ? 0 : 1).ToArray();
        shots = order.Select(i => captures.Shots[i]).ToArray();
        var anchor = shots[0];
        viewer = new RawPointCloudView(image, shots.Select(s => s.Points).ToArray(), anchor.Center);
        stage.MaximumHeight = Math.Clamp((float)Frame.Width * 9 / 16, 110, 260);
        stage.Content = viewer;
        controls.Content = selection;
        fits = new CloudFit[shots.Length];
        fractions = Enumerable.Repeat(1f, shots.Length).ToArray();
        selected = shots.Length == 1 ? 0 : -1;
        RenderSelection();
        ActionButton("Save Scan", () => _ = SaveAsync());
        ActionButton("Next", () => status.Text = "VR headset geometry · planned");
        if (shots.Length > 1)
        {
            status.Text = "Aligning high-weight points…";
            alignment = new CancellationTokenSource();
            _ = FitClouds(shots, alignment.Token);
        }
        else status.Text = "Drag to rotate · pinch to zoom";
    }

    private void RenderSelection()
    {
        if (viewer is null) return;
        selection.Clear();
        var row = new FlexBox { ColumnGap = 8 };
        void Step(int delta)
        {
            int choices = shots.Length + 1;
            selected = (selected + 1 + delta + choices) % choices - 1;
            RenderSelection();
        }
        row.Add(new Button { Text = "‹", MinimumWidth = 48, MinimumHeight = 44, Clicked = () => Step(-1) });
        string title = selected < 0 ? $"All {shots.Length} clouds" : $"Shot {order[selected] + 1} · {shots[selected].Angle.Yaw:+0;-0;0}°";
        var label = Text(title, 16);
        label[FlexBox.Grow] = 1;
        row.Add(label);
        row.Add(new Button { Text = "›", MinimumWidth = 48, MinimumHeight = 44, Clicked = () => Step(1) });
        selection.Add(row);
        viewer.SelectCloud(selected, selected < 0 ? [] : shots[selected].Weights);
        count.Text = selected < 0 ? $"Reference · shot {order[0] + 1} · {total:N0} points" :
            $"Weight 0 · dark gray     1 · white     {shots[selected].Points.Length:N0} points";
        if (selected > 0 && alignmentReady)
        {
            int index = selected;
            selection.Add(new CloudAlignmentSlider(index, "Alignment", fits[index], f =>
            {
                fractions[index] = f;
                viewer.SetAlignment(index, fits[index], f);
            }, fractions[index]));
        }
    }

    private bool alignmentReady;
    private async Task FitClouds(RawDepthShot[] clouds, CancellationToken token)
    {
        try
        {
            var results = await Task.Run(() =>
            {
                var anchor = clouds[0];
                var solver = new PointCloudAlignment(anchor.AlignmentPoints(), anchor.Center, anchor.ToCamera);
                return clouds.Skip(1).Select(s => solver.Align(s.AlignmentPoints(), token)).ToArray();
            }, token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested || viewer is null) return;
                for (int i = 1; i < clouds.Length; i++)
                {
                    fits[i] = results[i - 1];
                    viewer.SetAlignment(i, fits[i], 1);
                }
                alignmentReady = true;
                RenderSelection();
                if (!busy) status.Text = "Drag to rotate · pinch to zoom";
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
            if (request == generation) { busy = false; status.Text = message; }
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
        if (change.Phase == NavigationPhase.WillDisappear) Stop();
        if (change.Phase == NavigationPhase.Disappeared)
        {
            alignment?.Cancel();
            alignment?.Dispose();
            alignment = null;
            captures.Clear();
            if (finished)
            {
                selection.Clear();
                shots = [];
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
