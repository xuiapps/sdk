# Build a reusable interactive control

Build a play/pause toggle that works with a mouse, touch, or keyboard. Drawing a button shape is the easy part; a reusable control also needs rules for cancellation, focus, and disabled state.

This example activates on a completed pointer press. Drag outside and release to cancel. Press Tab to focus it, then use Space or Return. The pink outline shows keyboard focus.

[Action toggle](../../../../../Apps/DemoApp/Docs/Views/ActionToggle.cs#ActionToggle)

## Make activation one operation

`Toggle` changes the state, invalidates the appearance, and raises `Changed`. Both pointer and keyboard paths call it. A consumer subscribes to `Changed` instead of duplicating the input logic.

Pointer-down only starts a pending press. Store the pointer ID so a second finger cannot complete the first finger's action. Capture that pointer to receive its release even if it leaves the control. Use `PointerGestures.Tap` to tell an ancestor scroll view that it may take over when the gesture becomes a drag.

On pointer-up, test the routed position against the frame, release capture, then activate only if the release is inside. On cancellation or lost capture, clear the press without activating. Clear the stored ID before releasing capture because releasing may itself deliver a capture-change notification.

The example keeps its pressed appearance until release or cancellation. A more polished control can track inside/outside movement separately while retaining capture.

## Offer a keyboard path

`Focusable` makes the enabled control eligible for focus traversal. A pointer press also requests focus. `OnFocus` and `OnBlur` repaint the outline.

`OnKeyDown` handles Return and Space, ignores automatic repeats for activation, and marks the key handled. This implementation activates on key-down because this view contract exposes key-down rather than a paired key-up override. State that behavior deliberately instead of assuming it exactly matches every native button.

Changing `Enabled` to false cancels a pending press, releases focus, and repaints. It also removes the control from subsequent focus traversal. Disabled behavior must affect input as well as color.

## Test the unpleasant cases

Press, drag out, and release: the state must stay unchanged. Start a press, then disable or remove the control: it must not activate later. Hold Space: one physical press should not toggle repeatedly. Put it in a scroll view and drag: scrolling should be able to cancel the tap.

These interaction rules do not by themselves publish a native accessibility role or label. Use the existing ToolKit controls when they fit, and verify accessibility integration on each target before claiming screen-reader parity.
