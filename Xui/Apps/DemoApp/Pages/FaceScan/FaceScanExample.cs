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
    private readonly Label status = Text("Look straight ahead with a relaxed expression.", 15);
    private readonly Label measurement = Text("", 16);
    private readonly VerticalStack actions = new();
    private FaceCapture? capture;
    private FaceCameraPreview? cameraPreview;
    private TimeSpan lastRead;
    private int generation;
    private string frontMeasurement = "";
    private readonly Queue<float> recentIpd = new();
    private readonly Label coverage = Text("", 14);
    private readonly FaceScanSequence sequence = new();
    private readonly FaceScanGuide guide;
    private readonly VerticalStack guideRow = new();

    public FaceScanExample()
    {
        guide = new FaceScanGuide(sequence);
        Title = "Face interface scan";
        var rows = new VerticalStack { Margin = 16 };
        rows.Add(Heading("TRUEDEPTH  /  FACE INTERFACE"));
        rows.Add(status);
        rows.Add(preview);
        rows.Add(guideRow);
        rows.Add(measurement);
        rows.Add(coverage);
        rows.Add(Text("Gray mesh · teal depth samples · blue eyes", 13));
        rows.Add(Text("Amber marks gaps in the contact band.", 13));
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
                preview.YawDegrees = 0;
                preview.InvalidateRender();
                ResetGuide();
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
            if (surface is not null)
            {
                var shotsBefore = sequence.Photos.Count;
                sequence.Observe(capture.AnchorId, capture.Timestamp, capture.CameraInFaceMm, surface, TakePhoto);
                status.Text = sequence.Prompt;
                preview.Surface = surface with { Observations = capture.LiveObservations };
                recentIpd.Enqueue(surface.Ipd);
                if (recentIpd.Count > 8) recentIpd.Dequeue();
                measurement.Text = $"IPD estimate {recentIpd.Average():F1} mm · range {recentIpd.Max() - recentIpd.Min():F1} mm";
                if (shotsBefore == 0 && sequence.Photos.Count == 1) frontMeasurement = measurement.Text;
                if (sequence.Complete)
                {
                    Freeze();
                    return;
                }
                coverage.Text = $"{sequence.Photos.Count} of 3 shots captured";
            }
            else
            {
                sequence.LostTracking();
                preview.Surface = null;
                measurement.Text = "Finding face…";
                recentIpd.Clear();
            }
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
        status.Text = sequence.Prompt;
        coverage.Text = $"{sequence.Result!.Observations.Count(p => p.HasValue)} measured depth points";
        measurement.Text = frontMeasurement;
        ClearActions();
        ActionButton("Rotate 30°", () =>
        {
            preview.SectionHeight = null;
            preview.YawDegrees = (preview.YawDegrees + 30) % 360;
            status.Text = $"Frozen face surface · {preview.YawDegrees}°";
            preview.InvalidateRender();
        });
        ActionButton("Move horizontal section", () =>
        {
            preview.SectionHeight = preview.SectionHeight is null or >= 40 ? -40 : preview.SectionHeight + 10;
            status.Text = $"Horizontal section · {preview.SectionHeight} mm";
            preview.InvalidateRender();
        });
        ActionButton("New scan", Start);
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
        Stop();
        ResetGuide();
        base.OnDeactivate();
    }
}
#endif
