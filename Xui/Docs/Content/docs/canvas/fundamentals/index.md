# Canvas fundamentals

Draw directly in C# with Xui's Canvas API. A view receives an `IContext` when it renders; the runtime turns those drawing commands into native or browser output.

This article draws text, a filled rectangle with an outline, and a circle. The preview below is an SVG generated from the same compiled view that runs in DemoApp. Start the demo, then click or touch its surface to change the rectangle's color.

## A drawing view

Derive from `View` and override `RenderCore(IContext context)`. Xui calls this method during rendering, after layout has assigned the view's `Frame`. Do not keep the context in a field: it belongs to the current render operation.

`Frame` gives the view's position and size in its parent's coordinate space. This example translates to `Frame.X` and `Frame.Y` so its drawing starts at `(0, 0)`. It then uses `Frame.Width` and `Frame.Height` to position the shapes relative to the available space.

Coordinates are logical units, not physical display pixels. Use `NFloat` (or its `nfloat` alias) for geometry; let the runtime handle display scaling.

## Try it

The example runs in a 400 by 600 viewport, which fits a small app page. At narrower widths the preview fits the article and the live view lays itself out in the available space. The code scrolls independently beside the preview on wide screens.

[Example 1](../../../../../Apps/DemoApp/Docs/Canvas/Fundamentals/Example1.cs#CanvasFundamentals)

## Drawing state

`Save()` preserves drawing state, including paint, transforms, line width, and text settings. `Restore()` returns to that state. Pair them so your drawing does not affect the views rendered after it; `try`/`finally` keeps the pairing intact if drawing fails.

`SetFill` chooses the paint used by `FillRect`, `FillText`, and `Fill`. `SetStroke` chooses the paint for outlines, while `LineWidth` controls their thickness. `Color` accepts a packed `0xRRGGBBAA` value: the final `FF` means fully opaque.

The rectangle is filled first and outlined second. Later drawing appears over earlier drawing.

## Paths and text

`FillRect` and `StrokeRect` draw immediately. A circle uses a path instead: call `BeginPath`, add a full-turn `Arc`, and then `Fill` it. Begin a fresh path for each independent shape; saving and restoring drawing state is not a substitute for clearing the current path.

For text, set a font, horizontal alignment, and baseline before calling `FillText`. This example uses the bundled Inter font. A centered alignment and middle baseline place each label around the supplied point. The SVG preview embeds the font so it remains readable independently of the website's styles.

## Redraw when state changes

The last method handles a pointer-down event during the bubbling phase. Mouse and touch both reach this shared view input contract. The handler changes a field and calls `InvalidateRender()` to request drawing with the new color.

This intentionally small example responds immediately to a press. A production button should also handle gesture cancellation, scrolling, keyboard activation, and focus; use a ToolKit button when that is the behavior you need.

There is no animation loop here. When nothing changes, the view does not request another frame.

To test locally, clone and run:

```sh
git clone https://github.com/xuiapps/sdk.git
cd sdk
dotnet run --project Xui/Apps/DemoApp/DemoApp.Desktop.csproj -- --demo canvas/fundamentals/example1
```

Continue with the planned [Canvas and 2D drawing articles](../../reference/index.md#canvas-and-2d-drawing), or explore the [Canvas API reference](../../../api/xui-core/xui-core-canvas/index.md).
