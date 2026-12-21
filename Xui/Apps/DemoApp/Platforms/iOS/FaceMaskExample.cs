#if IOS
using AVFoundation;
using CoreFoundation;
using Xui.Apps.DemoApp.Pages.FaceModels;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.Core.UI;
using Xui.Core.UI.Layout;
using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.ToolKit.UI.Widgets;
using static Xui.Apps.DemoApp.Pages.Layout.LayoutPreviewStyle;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

public sealed class FaceMaskExample : Example, INavigationAware
{
    private readonly Border body = new();
    private RawDepthCapture? capture;
    private MaskGuide? guide;
    private CancellationTokenSource? processing;
    private (int View, int Progress, bool Armed) lastState;
    private int generation;

    public FaceMaskExample()
    {
        Title = "Face Mask 3";
        Content = body;
    }

    private void Start()
    {
        Stop();
        if (!RawDepthCapture.Supported) { body.Content = Text("Requires a front TrueDepth camera."); return; }
        if (GetService(typeof(IImage)) is not IImage image) { body.Content = Text("Camera preview unavailable."); return; }
        int request = generation;
        var sequence = MaskGuide.NewSequence();
        guide = new MaskGuide(image, sequence, pose => capture?.Arm(pose));
        body.Content = guide;
        AVCaptureDevice.RequestAccessForMediaType(AVAuthorizationMediaType.Video, granted =>
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (generation != request) return;
                if (!granted) { Retry("Allow camera access in Settings."); return; }
                capture = new RawDepthCapture { Sequence = sequence };
                capture.Start();
                RequestAnimationFrame();
            }));
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        base.AnimateCore(previous, current);
        if (capture?.Sequence is not { } sequence || guide is null) return;
        if (capture.Error is { } error) { Retry(error); return; }
        if (sequence.Complete)
        {
            Stop();
            body.Content = Text("Combining three scans…", 17);
            processing = new();
            _ = Review(sequence.Model, processing.Token);
            return;
        }
        var side = guide.PreviewBounds.Width;
        if (capture.UpdateModel(new(side, side)))
            guide.Show(capture.ModelPreview, capture.PreviewProjection, capture.Background);
        var state = (sequence.View, sequence.Progress, sequence.Armed);
        if (state != lastState) guide.InvalidateRender();
        lastState = state;
        RequestAnimationFrame();
    }

    private async Task Review(FaceModel model, CancellationToken token)
    {
        try
        {
            var plan = await Task.Run(() => MaskContours.Build(model, token), token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested || GetService(typeof(IImage)) is not IImage image) return;
                var viewer = new MaskReview(image, plan);
                viewer[FlexBox.Grow] = 1;
                viewer[FlexBox.Basis] = 0;
                var rows = new FlexBox { FlexDirection = FlexBox.Direction.Column, RowGap = 12, Margin = 12 };
                rows.Add(viewer);
                rows.Add(Text("Purple = eye openings · Thick gray = oval", 14));
                rows.Add(Text("Drag to rotate · pinch to 2× for handle labels", 14));
                if (!plan.Complete) rows.Add(Text("Some landmarks lack depth coverage.", 14, color: Muted));
                rows.Add(Again());
                body.Content = rows;
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (!token.IsCancellationRequested)
                    Retry(e is InvalidDataException ? e.Message : "Couldn’t reconstruct the scan.");
            });
        }
    }

    private Button Again() => new() { Text = "Scan again", MinimumHeight = 46, Clicked = Start };

    private void Retry(string reason)
    {
        Stop();
        var rows = new VerticalStack { Margin = 16 };
        rows.Add(Text(reason, 15));
        rows.Add(Again());
        body.Content = rows;
    }

    private void Stop()
    {
        generation++;
        capture?.Dispose();
        capture = null;
        guide = null;
        processing?.Cancel();
        processing?.Dispose();
        processing = null;
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase == NavigationPhase.Appeared) Start();
        if (change.Phase == NavigationPhase.WillDisappear) { Stop(); body.Content = null; }
    }

    protected override void OnDeactivate()
    {
        Stop();
        base.OnDeactivate();
    }
}
#endif
