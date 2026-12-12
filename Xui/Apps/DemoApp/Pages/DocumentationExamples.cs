using Xui.Apps.DemoApp.Docs;

namespace Xui.Apps.DemoApp.Pages;

// Gallery adapters keep the same factory as standalone documentation launches.
public sealed class DocsFirstAppFirstPageExample : Example
{
    public DocsFirstAppFirstPageExample()
    {
        var demo = DocumentationDemos.Find("first-app/first-page");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsNavigationPagesExample : Example
{
    public DocsNavigationPagesExample()
    {
        var demo = DocumentationDemos.Find("navigation/pages");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsLayoutFlexExample : Example
{
    public DocsLayoutFlexExample()
    {
        var demo = DocumentationDemos.Find("layout/flex");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsLayoutGridExample : Example
{
    public DocsLayoutGridExample()
    {
        var demo = DocumentationDemos.Find("layout/grid");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsLayoutResponsiveExample : Example
{
    public DocsLayoutResponsiveExample()
    {
        var demo = DocumentationDemos.Find("layout/responsive");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsLayoutScrollingExample : Example
{
    public DocsLayoutScrollingExample()
    {
        var demo = DocumentationDemos.Find("layout/scrolling");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsControlsWidgetsExample : Example
{
    public DocsControlsWidgetsExample()
    {
        var demo = DocumentationDemos.Find("controls/widgets");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsControlsListsExample : Example
{
    public DocsControlsListsExample()
    {
        var demo = DocumentationDemos.Find("controls/lists");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsNavigationOverlayExample : Example
{
    public DocsNavigationOverlayExample()
    {
        var demo = DocumentationDemos.Find("navigation/overlay");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class GiftBoxExample : Example, Xui.Apps.DemoApp.Desktop.IDesktopFullPage
{
    public GiftBoxExample()
    {
        var demo = DocumentationDemos.Find("state/gift-box");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsPartsExample : Example
{
    public DocsPartsExample()
    {
        var demo = DocumentationDemos.Find("state/parts");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsStateCounterExample : Example
{
    public DocsStateCounterExample()
    {
        var demo = DocumentationDemos.Find("state/counter");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsInputPointerPadExample : Example
{
    public DocsInputPointerPadExample()
    {
        var demo = DocumentationDemos.Find("input/pointer-pad");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsInputDragPadExample : Example
{
    public DocsInputDragPadExample()
    {
        var demo = DocumentationDemos.Find("input/drag-pad");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsInputZoomPadExample : Example
{
    public DocsInputZoomPadExample()
    {
        var demo = DocumentationDemos.Find("input/zoom-pad");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsTextInputKeyboardPadExample : Example
{
    public DocsTextInputKeyboardPadExample()
    {
        var demo = DocumentationDemos.Find("text-input/keyboard-pad");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsTextInputNameFormExample : Example
{
    public DocsTextInputNameFormExample()
    {
        var demo = DocumentationDemos.Find("text-input/name-form");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsViewsMeterExample : Example
{
    public DocsViewsMeterExample()
    {
        var demo = DocumentationDemos.Find("views/meter");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsViewsActionToggleExample : Example
{
    public DocsViewsActionToggleExample()
    {
        var demo = DocumentationDemos.Find("views/action-toggle");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsViewsClippedCardExample : Example
{
    public DocsViewsClippedCardExample()
    {
        var demo = DocumentationDemos.Find("views/clipped-card");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsCanvasPathsExample : Example
{
    public DocsCanvasPathsExample()
    {
        var demo = DocumentationDemos.Find("canvas/paths");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsCanvasPaintsExample : Example
{
    public DocsCanvasPaintsExample()
    {
        var demo = DocumentationDemos.Find("canvas/paints");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsCanvasTransformsExample : Example
{
    public DocsCanvasTransformsExample()
    {
        var demo = DocumentationDemos.Find("canvas/transforms");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsCanvasTextMetricsExample : Example
{
    public DocsCanvasTextMetricsExample()
    {
        var demo = DocumentationDemos.Find("canvas/text-metrics");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsCanvasDrawingSurfaceExample : Example
{
    public DocsCanvasDrawingSurfaceExample()
    {
        var demo = DocumentationDemos.Find("canvas/drawing-surface");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsAnimationTransitionExample : Example
{
    public DocsAnimationTransitionExample()
    {
        var demo = DocumentationDemos.Find("animation/transition");
        Title = demo.Title;
        Content = demo.Create();
    }
}

public sealed class DocsGpuTriangleExample : Example
{
    public DocsGpuTriangleExample()
    {
        var demo = DocumentationDemos.Find("gpu/triangle");
        Title = demo.Title;
        Content = demo.Create();
    }
}
