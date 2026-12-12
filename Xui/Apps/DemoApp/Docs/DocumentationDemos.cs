using Xui.Core.UI;

namespace Xui.Apps.DemoApp.Docs;

public sealed record DocumentationDemo(string Id, string Title, string Source, string Region, Func<View> Create)
{
    public const int Width = 400;
    public const int Height = 600;
}

/// <summary>One catalog for the app, documentation snippets, and deterministic SVG previews.</summary>
public static class DocumentationDemos
{
    public static IReadOnlyList<DocumentationDemo> All { get; } =
    [
        new("canvas/fundamentals/example1", "Canvas fundamentals", "Canvas/Fundamentals/Example1.cs", "CanvasFundamentals",
            () => new Canvas.Fundamentals.Example1()),
        new("first-app/first-page", "Build your first page", "FirstApp/FirstPage.cs", "FirstPage",
            () => new global::Xui.Apps.DemoApp.Docs.FirstApp.FirstPage()),
        new("navigation/pages", "Connect pages with NavigationShell", "Navigation/PagesExample.cs", "PagesExample",
            () => new global::Xui.Apps.DemoApp.Docs.Navigation.PagesExample()),
        new("layout/flex", "Stacks and FlexBox", "Layout/FlexExample.cs", "FlexExample",
            () => new global::Xui.Apps.DemoApp.Docs.Layout.FlexExample()),
        new("layout/grid", "Grid layouts", "Layout/GridExample.cs", "GridExample",
            () => new global::Xui.Apps.DemoApp.Docs.Layout.GridExample()),
        new("layout/responsive", "Adapt to available space", "Layout/ResponsiveExample.cs", "ResponsiveExample",
            () => new global::Xui.Apps.DemoApp.Docs.Layout.ResponsiveExample()),
        new("layout/scrolling", "Scrolling content", "Layout/ScrollingExample.cs", "ScrollingExample",
            () => new global::Xui.Apps.DemoApp.Docs.Layout.ScrollingExample()),
        new("controls/widgets", "Core views and ToolKit widgets", "Controls/WidgetExample.cs", "WidgetExample",
            () => new global::Xui.Apps.DemoApp.Docs.Controls.WidgetExample()),
        new("controls/lists", "Lists and repeated content", "Controls/ListExample.cs", "ListExample",
            () => new global::Xui.Apps.DemoApp.Docs.Controls.ListExample()),
        new("navigation/overlay", "Overlays and additional windows", "Navigation/OverlayExample.cs", "OverlayExample",
            () => new global::Xui.Apps.DemoApp.Docs.Navigation.OverlayExample()),
        new("state/gift-box", "Gift box builder", "State/Gifts/GiftScope.cs", "GiftScope",
            () => new global::Xui.ToolKit.UI.Design.DesignSystemView(new State.Gifts.GiftScope())),
        new("state/parts", "Editable parts list", "State/PartsExample.cs", "PartsExample",
            () => new global::Xui.ToolKit.UI.Design.DesignSystemView(new State.PartsExample())),
        new("state/counter", "State counter", "State/CounterView.cs", "CounterView",
            () => new global::Xui.Apps.DemoApp.Docs.State.CounterView()),
        new("input/pointer-pad", "Pointer pad", "Input/PointerPad.cs", "PointerPad",
            () => new global::Xui.Apps.DemoApp.Docs.Input.PointerPad()),
        new("input/drag-pad", "Drag pad", "Input/DragPad.cs", "DragPad",
            () => new global::Xui.Apps.DemoApp.Docs.Input.DragPad()),
        new("input/zoom-pad", "Zoom pad", "Input/ZoomPad.cs", "ZoomPad",
            () => new global::Xui.Apps.DemoApp.Docs.Input.ZoomPad()),
        new("text-input/keyboard-pad", "Keyboard pad", "TextInput/KeyboardPad.cs", "KeyboardPad",
            () => new global::Xui.Apps.DemoApp.Docs.TextInput.KeyboardPad()),
        new("text-input/name-form", "Name form", "TextInput/NameForm.cs", "NameForm",
            () => new global::Xui.Apps.DemoApp.Docs.TextInput.NameForm()),
        new("views/meter", "Custom meter", "Views/MeterView.cs", "MeterView",
            () => new global::Xui.Apps.DemoApp.Docs.Views.MeterView()),
        new("views/action-toggle", "Pointer and keyboard toggle", "Views/ActionToggle.cs", "ActionToggle",
            () => new global::Xui.Apps.DemoApp.Docs.Views.ActionToggle()),
        new("views/clipped-card", "Transformed card", "Views/ClippedCard.cs", "ClippedCard",
            () => new global::Xui.Apps.DemoApp.Docs.Views.ClippedCard()),
        new("canvas/paths", "Shapes and paths", "Canvas/Paths/PathView.cs", "PathView",
            () => new global::Xui.Apps.DemoApp.Docs.Canvas.Paths.PathView()),
        new("canvas/paints", "Gradients and opacity", "Canvas/Paints/PaintView.cs", "PaintView",
            () => new global::Xui.Apps.DemoApp.Docs.Canvas.Paints.PaintView()),
        new("canvas/transforms", "Canvas transforms", "Canvas/Transforms/TransformDial.cs", "TransformDial",
            () => new global::Xui.Apps.DemoApp.Docs.Canvas.Transforms.TransformDial()),
        new("canvas/text-metrics", "Text metrics", "Canvas/Text/TextMeasureView.cs", "TextMeasureView",
            () => new global::Xui.Apps.DemoApp.Docs.Canvas.Text.TextMeasureView()),
        new("canvas/drawing-surface", "Interactive drawing surface", "Canvas/Drawing/DrawingSurface.cs", "DrawingSurface",
            () => new global::Xui.Apps.DemoApp.Docs.Canvas.Drawing.DrawingSurface()),
        new("animation/transition", "Finite animation", "Animation/TransitionView.cs", "TransitionView",
            () => new global::Xui.Apps.DemoApp.Docs.Animation.TransitionView()),
        new("gpu/triangle", "Your first GPU triangle", "Gpu/Triangle.cs", "GpuTriangle",
            () => new global::Xui.Apps.DemoApp.Docs.Gpu.Triangle())
    ];

    public static DocumentationDemo Find(string id) => All.SingleOrDefault(demo => demo.Id == id)
        ?? throw new ArgumentException($"Unknown documentation demo '{id}'. Available: {string.Join(", ", All.Select(demo => demo.Id))}");
}
