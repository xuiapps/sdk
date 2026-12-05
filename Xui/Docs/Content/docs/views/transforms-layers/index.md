# Transforms, clipping, and layers

Move or scale a view while keeping its input aligned with the picture. A Canvas transform alone changes drawing; a `TransformView` also maps routed input and render bounds.

The card below scales to 82 percent and moves right and down. Its rounded clip removes the corners. Tapping the visible card changes its color.

[Transform and clip a card](../../../../../Apps/DemoApp/Docs/Views/ClippedCard.cs#ClippedCard)

## Keep layout and presentation separate

`TransformView` gives its child the normal layout rectangle. Its `Transform` changes how that rectangle appears without asking siblings to move. This is useful for slide transitions, zoomable content, and temporary emphasis.

The expression `Translate * Scale` applies the scale first and the translation second. Matrix multiplication order matters. Keep the matrix invertible: a zero scale has no usable inverse for input mapping.

`TransformPoint` and `InverseTransformPoint` map between the view's spaces. `TransformRect` and `InverseTransformRect` conservatively map rectangle bounds for culling. Use the framework host instead of manually painting a translated child while leaving its hit test at the old location.

## Clip drawing and interaction

The subclass builds a rounded path, calls `Clip`, then renders the child. `TransformView` saves and restores the drawing state around this operation, so the clip does not leak to later siblings.

A drawing clip does not automatically make invisible corners non-interactive. The `HitTest` override checks the same rounded region. The event router already maps a point through the inverse transform before this test, so the calculation uses the untransformed frame.

When a custom visual extends outside its arranged rectangle, update its culling bounds appropriately. Otherwise a renderer may skip visible artwork because its layout box lies outside the viewport.

## Use layers for composition, not extra native windows

Core's `LayerView<TView, TLayer>` stores a struct layer and forwards layout, rendering, and input to it. This supports reusable pieces such as borders and focus decoration inside one view. It is a different concept from a separate platform window.

`TransformView.UseCompositionGroup` can retain a child's drawing while changing its presentation transform. Keep the default for this clipped subclass: its custom clipping lives in `RenderTransformedContent`, while the composition-group path renders through a separate branch. Opting into retention requires reviewing that branch and the target backend; flipping the flag is not a universal optimization.

Try a translation-only transform before introducing scale or rotation. Verify both clicking and clipping at every stage, including the corners and the edges of the viewport.
