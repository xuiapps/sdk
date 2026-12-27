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
    private MaskReveal? reveal;
    private MaskStages? stages;
    private TimeSpan lastRender;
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
        if (reveal is not null || stages is not null)
        {
            // Tracking is optional after the shutter. A lost session should
            // never discard the complete set of captured frames.
            if (capture?.Error is not null)
            {
                capture.Dispose();
                capture = null;
            }
            if ((current - lastRender).TotalSeconds >= 1.0 / 30)
            {
                float seconds = (float)(current - lastRender).TotalSeconds;
                var pose = capture?.MirrorPose();
                reveal?.Advance(Math.Min(.1f, seconds), pose);
                stages?.Advance(seconds, pose);
                lastRender = current;
            }
            RequestAnimationFrame();
            return;
        }
        if (capture?.Sequence is not { } sequence || guide is null) return;
        if (capture.Error is { } error) { Retry(error); return; }
        if (sequence.Complete)
        {
            if (GetService(typeof(IImage)) is not IImage image) { Retry("Preview unavailable."); return; }
            var model = sequence.Model;
            guide = null;
            capture.TrackOnly();
            lastRender = current;
            processing = new();
            MaskFitting? completed = null;
            reveal = new MaskReveal(image, () =>
            {
                if (completed is null || reveal is null) return;
                // Stop releases the session and mirror clock while the
                // mounted inspection view drives its own inertial frames.
                stages = new MaskStages(image, completed, Start, reveal.Projection, Stop);
                reveal = null;
                body.Content = stages;
            });
            body.Content = reveal;
            _ = Review(model, processing.Token, plan => completed = plan);
            RequestAnimationFrame();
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

    private async Task Review(FaceModel model, CancellationToken token, Action<MaskFitting> done)
    {
        try
        {
            void Progress(float fraction, HeadSurface? surface)
            {
                token.ThrowIfCancellationRequested();
                DispatchQueue.MainQueue.DispatchAsync(() =>
                {
                    if (!token.IsCancellationRequested) reveal?.Update(fraction, surface);
                });
            }
            var scan = await Task.Run(() =>
            {
                var surface = RegisteredFrame.FuseBursts(model, token, Progress);
                return MaskFitting.Prepare(surface, token, fraction => Progress(fraction, null));
            }, token).ConfigureAwait(false);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (token.IsCancellationRequested) return;
                done(scan);
                reveal?.Update(1, scan.Plan.Surface);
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
        reveal = null;
        stages = null;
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
