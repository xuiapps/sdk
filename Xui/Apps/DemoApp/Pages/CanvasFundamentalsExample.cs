using Xui.Apps.DemoApp.Docs;

namespace Xui.Apps.DemoApp.Pages;

public sealed class CanvasFundamentalsExample : Example
{
    public CanvasFundamentalsExample()
    {
        var demo = DocumentationDemos.Find("canvas/fundamentals/example1");
        Title = demo.Title;
        Content = demo.Create();
    }
}
