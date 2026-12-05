#if BROWSER
using System.Runtime.InteropServices.JavaScript;

namespace Xui.Apps.DemoApp;

// Browser launch options live in the app composition, not in the shared UI.
internal static class BrowserDemoOptions
{
    private static readonly Dictionary<string, string> options = Read();
    internal static string? Demo => options.GetValueOrDefault("demo");
    internal static bool Desktop => options.GetValueOrDefault("device") == "desktop";
    internal static bool Embedded => options.GetValueOrDefault("embed") == "1";
    internal static bool ShowMobileEmulator => options.GetValueOrDefault("emulator") == "1";

    private static Dictionary<string, string> Read()
    {
        using var location = JSHost.GlobalThis.GetPropertyAsJSObject("location")!;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in (location.GetPropertyAsString("search") ?? "").TrimStart('?').Split('&'))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2) result[Uri.UnescapeDataString(pair[0])] = Uri.UnescapeDataString(pair[1]);
        }
        return result;
    }
}
#endif
