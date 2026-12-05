namespace Xui.Apps.DemoApp.Docs.Canvas.Images;

#region ImageCard
using Xui.Core.Canvas;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;

public sealed class ImageCard(string assetUri) : View
{
    private IImage? image;

    protected override void OnActivate()
    {
        image = this.GetService<IImage>();
        image?.Load(assetUri); // Use a small packaged asset here.
        InvalidateRender();
    }

    protected override void OnDeactivate() => image = null;

    protected override void RenderCore(IContext context)
    {
        context.SetFill(new Color(0xFAF7FFFF));
        context.FillRect(Frame);
        if (image is null || image.Size.Width <= 0 || image.Size.Height <= 0) return;
        NFloat width = NFloat.Max(0, Frame.Width - 48);
        NFloat height = NFloat.Max(0, Frame.Height - 48);
        NFloat scale = NFloat.Min(width / image.Size.Width, height / image.Size.Height);
        var size = new Size(image.Size.Width * scale, image.Size.Height * scale);
        context.DrawImage(image, new Rect(Frame.Center.X - size.Width / 2,
            Frame.Center.Y - size.Height / 2, size.Width, size.Height));
    }
}
#endregion
