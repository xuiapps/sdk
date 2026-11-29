using Xui.Apps.TestApp.Examples;
using Xui.Apps.TestApp.Pages.Canvas;
using Xui.Core.UI;
using static Xui.Apps.TestApp.Desktop.DesktopGallery;

namespace Xui.Apps.TestApp.Desktop;

internal sealed class DesktopCanvasAnimationsExample : Example, IDesktopFullPage
{
    public DesktopCanvasAnimationsExample()
    {
        Title = "Canvas Animation";
        var document = new VerticalStack { Margin = (28, 28, 40, 28) };
        document.Add(new Introduction("TIME & MOTION", Title,
            "Bring vector drawings to life with time, transforms and interpolation.",
            "Three live animations, playing side by side."));
        document.Add(new CardGrid(
            Card(0, "BeatingHeart", "Beating heart", "A double pulse scales the heart, followed by a short rest."),
            Card(1, "MorphingShape", "Morphing shape", "Interpolate one outline between a circle, a rounded square and a flower."),
            Card(2, "DownloadComplete", "Download complete", "A progress ring fills as the download arrow becomes a check mark.")));
        Content = new ScrollView { Id = "DesktopAnimationsScroll", Content = document };
    }

    private static SampleCard Card(int index, string key, string title, string description) =>
        new("AnimationCard." + key, title, description, CanvasCardDescriptions.Animation(key).Code,
            new FittedDrawing(CanvasAnimationsExample.CreateDrawing(index)), 240);
}
