# Build an interactive drawing surface

Build a tiny diagram editor with one card. Drag the card to move it; drag the empty background to pan the camera. On a host that routes magnification, zoom around the gesture anchor.

The important design choice is to keep the card in **world coordinates** and the camera in **view coordinates**. Panning changes the camera, not every object in the document.

[Drag, pan, and zoom a canvas](../../../../../Apps/DemoApp/Docs/Canvas/Drawing/DrawingSurface.cs#DrawingSurface)

## Use the same camera in both directions

Drawing translates by the frame origin and pan offset, then scales by `zoom`. `ToWorld` reverses those steps: subtract the frame origin and pan, then divide by zoom.

Pointer events arrive with positions mapped through ancestor view transforms. The default view still uses its arranged frame coordinates, so this sample subtracts `Frame.X` and `Frame.Y` explicitly. Do not subtract them again if you change the view's coordinate mapping to make its origin local.

On press, convert the pointer to world coordinates and test the card rectangle there. Store whether the drag started on the card. The choice stays fixed for that gesture so a background pan does not suddenly become a card drag when the pointer crosses the card.

## Preserve a drag outside the view

Capture the pointer with the `Drag` gesture marker and remember its ID. On movement, card coordinates change by `delta / zoom`; the camera changes by the unscaled view delta. That makes a ten-pixel hand movement look like ten pixels on screen at any zoom.

Release capture on up, cancellation, lost capture, or deactivation. Clear the stored ID before release to tolerate capture-change callbacks. Ignore other pointer IDs while one drag is active.

This surface deliberately claims a drag immediately. Inside a scrolling page, that means dragging it manipulates the drawing instead of scrolling the parent. For a mixed gesture design, add a threshold or explicit tool mode rather than accidentally making both handlers own the same movement.

## Keep the zoom anchor stationary

`ZoomEventRef.Position` is a window-space anchor, so convert it with `GlobalToLocal` before using the camera math. First find the world point under the anchor, update the positive clamped zoom, then recompute pan so that world point still lands at the same screen location.

The handler accepts only finite positive scale factors and sets `Handled` after applying them. Magnification delivery depends on the host. This sample does not turn two arbitrary touch contacts into a pinch recognizer, and it does not reinterpret wheel scrolling as zoom. Dragging and panning remain available when magnification is absent.

## Keep editing state separate from decoration

The dot grid is a small fixed world-space grid; it is not infinite. The instruction label is drawn after restoring the camera transform so it stays in place. The viewport clip prevents the card from painting into surrounding UI.

For multiple objects, hit-test from front to back and store a stable selected-object identity. Add undo at the document-operation level, such as a completed move, instead of recording every pointer sample as a separate user action.
