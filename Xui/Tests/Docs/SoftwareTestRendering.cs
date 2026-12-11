using Xui.Runtime.Software;

namespace Xui.Tests.Docs;

internal static class SoftwareTestRendering
{
    internal static string RenderFigure(this SVGDocument document, string name)
    {
        if (Environment.GetEnvironmentVariable("XUI_PNG_SNAPSHOTS") is { Length: > 0 } root)
        {
            var folder = Path.Combine(root, "Docs");
            Directory.CreateDirectory(folder);
            using var png = File.Create(Path.Combine(folder, Path.ChangeExtension(name, ".png")));
            document.WritePng(png);
        }
        return document.ToSVG();
    }
}
