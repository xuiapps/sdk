# Zoom and coordinate conversion

Treat magnification as its own input. A native trackpad pinch can arrive as `ZoomEventRef`, while a touch pinch consists of multiple pointer contacts that your surface must recognize.

This circle accepts native zoom when the host sends it. Tap to cycle the scale, or focus it and use Up/Down, so the same demo remains useful in a browser that does not supply zoom events.

[A bounded zoom value](../../../../../Apps/DemoApp/Docs/Input/ZoomPad.cs#ZoomPad)

## Apply incremental scale

`ScaleFactor` is a multiplier: one means no change; 1.1 makes the current scale ten percent larger. Multiply your current scale and clamp it to a meaningful range. Reject non-finite or non-positive values before they can corrupt geometry.

Set `Handled` after consuming the gesture so an ancestor does not zoom again. `Position` is a window-space anchor only when `HasPosition` is true. The circle deliberately scales around its own center; a document editor should keep the content under the gesture anchor stationary.

For an editor with mapping `screen = origin + world * scale`, compute `world = (anchor - origin) / oldScale`, choose the new scale, then set `origin = anchor - world * newScale`. Use the same mapping for drawing and hit testing.

## Know which space you received

Routed pointer `State.Position` is already mapped through the view's ancestors. Calling `GlobalToLocal` again applies the mapping twice. Conversely, zoom and wheel event position fields remain window-space data; their router uses transformed positions for hit testing without rewriting those fields. Convert their anchor with `GlobalToLocal` when you need the receiving view's space.

`LocalToGlobal` and `GlobalToLocal` honor view transform overrides. They do not automatically subtract every ordinary frame's origin: the default view mapping is identity to preserve Xui's layout coordinate model. If you draw after `context.Translate((Frame.X, Frame.Y))`, subtract that frame origin when deriving coordinates for the drawing.

## Keep a fallback

macOS forwards native magnification. The current browser bridge sends wheel events but does not forward a separate `ZoomEventRef`; do not advertise browser trackpad pinch support just because the method exists. A native mobile touch pair also needs explicit gesture recognition. Provide visible zoom controls or a keyboard path, and verify native gestures on the platform you ship.
