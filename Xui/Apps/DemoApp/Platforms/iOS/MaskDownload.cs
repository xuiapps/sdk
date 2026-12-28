#if IOS
using Foundation;
using UIKit;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

internal static class MaskDownload
{
    internal static void Present(bool solid, FaceQuadMesh mesh)
    {
        var host = Microsoft.Maui.ApplicationModel.Platform.GetCurrentUIViewController();
        if (host is null || host is UIDocumentPickerViewController) return;
        var directory = Directory.CreateTempSubdirectory("xui-mask-");
        try
        {
            var path = Path.Combine(directory.FullName, solid ? "mask-shell.stl" : "mask-surface.obj");
            using (var stream = File.Create(path))
            {
                if (solid) MaskShell.WriteStl(stream, mesh); else MaskShell.WriteObj(stream, mesh);
            }
            using var url = NSUrl.FromFilename(path);
            var picker = new UIDocumentPickerViewController([url], true);
            picker.ModalInPresentation = true;
            void Clean() { if (directory.Exists) directory.Delete(true); }
            picker.DidPickDocumentAtUrls += (_, _) => Clean();
            picker.WasCancelled += (_, _) => Clean();
            host.PresentViewController(picker, true, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (directory.Exists) directory.Delete(true);
            var alert = UIAlertController.Create("Couldn’t export mesh", e.Message, UIAlertControllerStyle.Alert);
            alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
            host.PresentViewController(alert, true, null);
        }
    }
}
#endif
