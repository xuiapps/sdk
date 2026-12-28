#if IOS
using AVFoundation;
using CoreFoundation;
using Foundation;
using UIKit;
using Xui.Apps.DemoApp.Pages.FaceScan;
using Xui.Core.Canvas;
using Xui.ToolKit.UI.Mobile.Navigation;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

public sealed class FaceModelExample : Example, INavigationAware
{
    private readonly FaceLibrary library;
    private RawDepthCapture? capture;
    private FaceGuide? guide;
    private (int View, int Progress, bool Armed) lastState;
    private int generation;

    public FaceModelExample()
    {
        Title = "Face model capture";
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FaceModels");
        library = new(directory, Start, Export, callback => DispatchQueue.MainQueue.DispatchAsync(callback));
        Content = library;
        try
        {
            Directory.CreateDirectory(directory);
            using var error = NSFileManager.SetSkipBackupAttribute(directory, true);
            if (error is not null) throw new IOException(error.LocalizedDescription);
            library.Home();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            library.Content = Layout.LayoutPreviewStyle.Text("Private model storage unavailable.", 15);
        }
    }

    private static void Export(string path)
    {
        var host = Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController();
        void Cleanup()
        {
            if (Path.GetExtension(path) != ".stl") return;
            try { File.Delete(path); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        if (host is null || host is UIDocumentPickerViewController) { Cleanup(); return; }
        using var url = NSUrl.FromFilename(path);
        var picker = new UIDocumentPickerViewController([url], true) { ModalInPresentation = true };
        picker.DidPickDocumentAtUrls += (_, _) => Cleanup();
        picker.WasCancelled += (_, _) => Cleanup();
        host.PresentViewController(picker, true, null);
    }

    private void Start()
    {
        if (!RawDepthCapture.Supported) { library.Home("Requires a front TrueDepth camera."); return; }
        if (GetService(typeof(IImage)) is not IImage image) { library.Home("Camera preview unavailable."); return; }
        int request = ++generation;
        var sequence = new FaceSequence();
        guide = new FaceGuide(image, sequence, pose => capture?.Arm(pose));
        library.Content = guide;
        AVCaptureDevice.RequestAccessForMediaType(AVAuthorizationMediaType.Video, granted =>
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                if (generation != request) return;
                if (!granted) { Stop(); library.Home("Allow camera access in Settings."); return; }
                capture = new RawDepthCapture { Sequence = sequence };
                capture.Start();
                RequestAnimationFrame();
            }));
    }

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        base.AnimateCore(previous, current);
        if (capture?.Sequence is not { } sequence || guide is null) return;
        if (capture.Error is { } error) { Stop(); library.Home(error); return; }
        if (sequence.Complete)
        {
            Stop();
            library.Review(sequence.Model);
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

    private void Stop()
    {
        generation++;
        capture?.Dispose();
        capture = null;
        guide = null;
    }

    public void OnNavigationStateChanged(in NavigationStateChange change)
    {
        if (change.Phase != NavigationPhase.WillDisappear) return;
        if (guide is not null) { Stop(); library.Home("Capture interrupted. Start again."); }
        if (change.Direction == NavigationDirection.Backward && change.Role == NavigationRole.Outgoing)
            library.Content = null;
    }

    protected override void OnDeactivate()
    {
        if (guide is not null) { Stop(); library.Home("Capture interrupted. Start again."); }
        base.OnDeactivate();
    }
}
#endif
