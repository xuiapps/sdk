# Mouse interaction on desktop

Make a surface respond to hover without making hover necessary. The pointer pad changes its background under a mouse and draws a circle while a contact is pressed. A touch user can still press and drag without needing the hover state.

[Observe hover and active contacts](../../../../../Apps/DemoApp/Docs/Input/PointerPad.cs#PointerPad)

## Separate hover from pressing

`Enter` and `Leave` change presentation. `Down`, `Move`, and `Up` describe the action. The example checks `PointerType.Mouse` before showing hover feedback; touch can generate enter/leave-related notifications as contacts appear, but that is not a persistent mouse hover.

The current router emits enter/leave transitions for the changed target; do not assume a complete DOM-style enter/leave sequence for every ancestor. Keep hover behavior local to the hit target and clear it when your view deactivates.

## Recognize the intended button

`State.Button` identifies the button associated with an event. A primary-action control should check `PointerButton.Left` on `Down`; a context action can explicitly choose `Right`. The pad intentionally visualizes any received press. Do not copy that permissive behavior into a destructive action.

Do not infer a drag solely from `State.Buttons` on `Move`. Some native event adapters synthesize move states without a pressed-button mask. Remember the active pointer ID from `Down`, capture it, and stop on `Up`, `Cancel`, or `LostCapture`.

Pressure is optional. Only treat `State.Pressure` as a measured value when `HasPressure` is true; a synthesized pressure of one can merely mean “button pressed.” Do not require pressure or a persistent hardware ID for ordinary interaction.

## Keep the action reachable

Hover should reveal feedback, not hide the only way to discover or invoke an action. Supply a visible label or affordance, and add focus plus keyboard behavior for custom controls. A `View` does not become keyboard-interactive merely because it handles mouse input.

Try moving across the pad, pressing, leaving its bounds while still pressed, and releasing. Capture keeps the active sequence attached to the pad. For a real slider that tracks one primary contact and ignores additional fingers, continue with [Shared pointer gestures](../gestures/index.md).
