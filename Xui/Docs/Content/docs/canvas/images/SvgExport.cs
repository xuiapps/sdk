namespace Xui.Docs.Examples;

#region SvgExport
using System.IO;
using Xui.Core.Fonts;
using Xui.Core.UI;
using Xui.Runtime.Software;

public static class SvgExport
{
    public static void Save(View view, string path)
    {
        var document = new SVGDocument
        {
            Content = view,
            Size = (400, 600),
            FontUris = Inter.URIs
        };
        File.WriteAllText(path, document.ToSVG());
    }
}
#endregion
