using Xui.Apps.DemoApp.Docs;

namespace Xui.Apps.DemoApp;

public sealed record DocumentationDemoLaunch(DocumentationDemo? Demo)
{
    public static DocumentationDemoLaunch Parse(string[] args)
    {
        var index = Array.IndexOf(args, "--demo");
        if (index < 0) return new(Demo: null);
        if (index + 1 == args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("Usage: --demo canvas/fundamentals/example1");
        return new(DocumentationDemos.Find(args[index + 1]));
    }
}
