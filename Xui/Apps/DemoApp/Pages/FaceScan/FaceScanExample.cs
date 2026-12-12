#if IOS
using AVFoundation;
using CoreFoundation;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public sealed class FaceScanExample : Example, INavigationAware
{
    private readonly FaceSurfaceView preview = new() { MinimumHeight = 250 };
    private readonly Label status = Text("Before you scan", 16);
    private readonly Label measurement = Text("", 16);
    private readonly VerticalStack stage = new();
    private readonly VerticalStack scanner = new();
    private readonly VerticalStack actions = new();
    private FaceCapture? capture;
    private FaceCameraPreview? cameraPreview;
    private TimeSpan lastRead;
    private int generation;
    private readonly Queue<float> recentIpd = new();
    private readonly Label coverage = Text("", 14);
    private readonly FaceScanSequence sequence = new();
    private readonly FaceScanGuide guide;
    private readonly VerticalStack guideRow = new();

    public FaceScanExample()
    {
        guide = new FaceScanGuide(sequence);
        preview.SectionClosed += () => status.Text = "Drag the face to rotate.";
        Title = "Face interface scan";
        var rows = new VerticalStack { Margin = 16 };
        rows.Add(Heading("TRUEDEPTH  /  FACE INTERFACE"));
        rows.Add(status);
        scanner.Add(preview);
        scanner.Add(guideRow);
        scanner.Add(measurement);
        scanner.Add(coverage);
        scanner.Add(Text("Gray mesh · teal depth samples · blue eyes", 13));
        scanner.Add(Text("Amber marks gaps in the contact band.", 13));
        rows.Add(stage);
        rows.Add(actions);
        Content = new ScrollView { Content = rows, Direction = ScrollDirection.Vertical };
        if (FaceCapture.Supported) Ready();
        else status.Text = "Requires an iPhone with a TrueDepth camera.";
    }

    private void ActionButton(string text, Action action) =>
        actions.Add(new Button { Text = text, Clicked = action, MinimumHeight = 44 });

    private void ClearActions()
    {
        while (actions.Count > 0) actions.Remove(actions[actions.Count - 1]);
    }

    private void Ready()
    {
        ClearActions();
        stage.Clear();
        stage.Add(Text("1. Calibrate distance. Aim for 25 cm.", 15));
        stage.Add(Text("Scanning starts when the distance stays Good.", 14));
        stage.Add(Text("2. Face forward for the center scan.", 15));
        stage.Add(Text("3. Turn 30° to each side, in either order.", 15));
        stage.Add(Text("Hold still for five seconds at each pose.", 14));
        stage.Add(Text("Hold through three blinks to capture each pose.", 14));
        ActionButton("Start face scan", Start);
    }

    private void Start()
    {
        int request = ++generation;
        ClearActions();
        status.Text = "Waiting for camera permission…";
        AVCaptureDevice.RequestAccessForMediaType(AVAuthorizationMediaType.Video, granted =>
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (request != generation) return;
                if (!granted)
                {
                    status.Text = "Allow camera access in Settings to scan.";
                    Ready();
                    return;
                }
                preview.Surface = null;
                preview.SectionHeight = null;
                preview.ResetRotation();
                ResetGuide();
                stage.Clear();
                stage.Add(scanner);
                guideRow.Add(guide);
                recentIpd.Clear();
                coverage.Text = "";
                if (GetService(typeof(IImage)) is not IImage image)
                {
                    Cancel();
                    status.Text = "Camera preview is unavailable.";
                    return;
                }
                cameraPreview = new FaceCameraPreview(image);
                preview.CameraImage = image;
                capture = new FaceCapture();
                capture.Start();
                status.Text = sequence.Prompt;
                measurement.Text = "Finding face…";
                ActionButton("Cancel scan", Cancel);
                RequestAnimationFrame();
            }));
    }

    protected override void AnimateCore(TimeSpan previousTime, TimeSpan currentTime)
    {
        base.AnimateCore(previousTime, currentTime);
        if (capture is null || cameraPreview is null) return;
        if (capture.Error is string error)
        {
            Cancel();
            status.Text = error;
            return;
        }
        if (currentTime - lastRead >= TimeSpan.FromMilliseconds(66) && capture.TryRead(cameraPreview, out var surface))
        {
            lastRead = currentTime;
            preview.InvalidateRender();
            bool calibrated = sequence.Calibrated;
            if (surface is not null)
            {
                sequence.Observe(capture.AnchorId, capture.Timestamp, capture.CameraInFaceMm, surface, TakePhoto);
                preview.LiveRegion = sequence.IsBlinking ? null : sequence.ActiveRegion;
                preview.Surface = sequence.IsBlinking || preview.LiveRegion.HasValue ? surface with { Observations = capture.LiveObservations } : null;
                if (sequence.Calibrated)
                {
                    recentIpd.Enqueue(surface.Ipd);
                    if (recentIpd.Count > 8) recentIpd.Dequeue();
                    measurement.Text = $"IPD estimate {recentIpd.Average():F1} mm · range {recentIpd.Max() - recentIpd.Min():F1} mm";
                    coverage.Text = $"{sequence.Photos.Count} of 3 poses captured";
                }
                else
                {
                    measurement.Text = coverage.Text = "";
                    recentIpd.Clear();
                }
            }
            else
            {
                sequence.LostTracking(capture.Timestamp);
                preview.Surface = null;
                measurement.Text = "Finding face…";
                recentIpd.Clear();
            }
            if (sequence.Complete)
            {
                Freeze();
                return;
            }
            status.Text = sequence.Prompt;
            if (calibrated != sequence.Calibrated) guide.InvalidateMeasure();
            guide.InvalidateRender();
        }
        RequestAnimationFrame();
    }

    private IImage TakePhoto()
    {
        var image = (IImage)GetService(typeof(IImage))!;
        cameraPreview!.CopyPhotoTo(image);
        return image;
    }

    private void ResetGuide()
    {
        guideRow.Clear();
        sequence.Reset();
        guide.InvalidateMeasure();
    }

    private void Stop()
    {
        generation++;
        capture?.Dispose();
        capture = null;
        if (cameraPreview is not null)
        {
            preview.CameraImage = null;
            cameraPreview.Dispose();
            cameraPreview = null;
            preview.InvalidateRender();
        }
    }

    private void Freeze()
    {
        Stop();
        preview.Surface = sequence.Result;
        preview.InvalidateRender();
        guide.InvalidateMeasure();
        guide.InvalidateRender();
        status.Text = $"{sequence.Prompt} Drag the face to rotate.";
        coverage.Text = $"{sequence.Result!.Observations.Count(p => p.HasValue)} measured depth points";
        measurement.Text = $"IPD estimate {sequence.Result.Ipd:F1} mm" +
            (sequence.FrontIpdRangeMm is float range ? $" · range {range:F1} mm" : "");
        ClearActions();
        ActionButton("Move horizontal section", () =>
        {
            preview.SectionHeight = preview.SectionHeight is null or >= 40 ? -40 : preview.SectionHeight + 10;
            status.Text = $"Horizontal section · {preview.SectionHeight} mm. Drag to return to 3D.";
            preview.InvalidateRender();
        });
        ActionButton("New scan", () =>
        {
            Cancel();
            status.Text = "Before you scan";
        });
    }

    private void Cancel()
    {
        Stop();
        ResetGuide();
        preview.Surface = null;
        preview.InvalidateRender();
        coverage.Text = "";
        measurement.Text = "";
        status.Text = "Camera off.";
        Ready();
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase == NavigationPhase.WillDisappear) Cancel();
    }

    protected override void OnDeactivate()
    {
        Cancel();
        base.OnDeactivate();
    }
}
#endif
