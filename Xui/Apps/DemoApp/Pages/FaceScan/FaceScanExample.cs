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
    private TimeSpan lastPreview;
    private TimeSpan lastRead;
    private int generation;
    private readonly Queue<float> recentIpd = new();
    private readonly Label coverage = Text("", 14);
    private bool canAccept;

    public FaceScanExample()
    {
        Title = "Face interface scan";
        var rows = new VerticalStack { Margin = 16 };
        rows.Add(Heading("TRUEDEPTH  /  FACE INTERFACE"));
        rows.Add(status);
        rows.Add(preview);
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
                canAccept = false;
                recentIpd.Clear();
                coverage.Text = "";
                capture = new FaceCapture();
                if (GetService(typeof(IImage)) is IImage image)
                {
                    cameraPreview = new FaceCameraPreview(image);
                    preview.CameraImage = image;
                }
                capture.Start();
                status.Text = "Look ahead, then slowly turn to each side.";
                measurement.Text = "Finding face…";
                ActionButton("Cancel scan", Cancel);
                RequestAnimationFrame();
            }));
    }

    protected override void AnimateCore(TimeSpan previousTime, TimeSpan currentTime)
    {
        base.AnimateCore(previousTime, currentTime);
        if (capture is null) return;
        if (capture.Error is string error)
        {
            Cancel();
            status.Text = error;
            return;
        }
        if (cameraPreview is not null && currentTime - lastPreview >= TimeSpan.FromMilliseconds(66))
        {
            lastPreview = currentTime;
            if (capture.UpdatePreview(cameraPreview, preview.CameraBounds.Size)) preview.InvalidateRender();
        }
        if (currentTime - lastRead >= TimeSpan.FromMilliseconds(125))
        {
            lastRead = currentTime;
            var surface = capture.Read();
            if (surface is not null)
            {
                recentIpd.Enqueue(surface.Ipd);
                if (recentIpd.Count > 8) recentIpd.Dequeue();
                int observed = surface.Observations.Count(p => p.HasValue);
                if (!canAccept && observed > 0 && recentIpd.Count >= 4)
                {
                    canAccept = true;
                    ActionButton("Accept scan", Freeze);
                }
                coverage.Text = observed == 0 ? "Waiting for measured depth…" : $"{observed} measured depth points";
                preview.Surface = surface;
                measurement.Text = $"IPD estimate {recentIpd.Average():F1} mm · range {recentIpd.Max() - recentIpd.Min():F1} mm";
                preview.InvalidateRender();
            }
            else if (preview.Surface is not null)
            {
                preview.Surface = null;
                preview.InvalidateRender();
                measurement.Text = "Finding face…";
                coverage.Text = "";
                recentIpd.Clear();
                canAccept = false;
                ClearActions();
                ActionButton("Cancel scan", Cancel);
            }
        }
        RequestAnimationFrame();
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
        if (preview.Surface is null) return;
        Stop();
        status.Text = "Frozen face surface · camera off";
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
        preview.Surface = null;
        preview.InvalidateRender();
        coverage.Text = "";
        measurement.Text = "";
        status.Text = "Camera off.";
        Ready();
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase == NavigationPhase.WillDisappear) Stop();
    }

    protected override void OnDeactivate()
    {
        Stop();
        base.OnDeactivate();
    }
}
#endif
