# Focus and keyboard navigation

Let someone use a custom control without pointing at it. This pad becomes focusable, draws a visible focus border, and changes its number with the Left and Right keys.

[A focusable keyboard pad](../../../../../Apps/DemoApp/Docs/TextInput/KeyboardPad.cs#KeyboardPad)

Click the live pad or press Tab after the embedded app has browser focus. A purple border indicates that the pad owns Xui keyboard focus. Left decreases the number, Right increases it, and Escape releases focus. The example requires a hardware keyboard; it does not request the phone's software keyboard.

## Opt in, then show feedback

`View.Focusable` is false by default. Override it to participate in Tab traversal. `Focus()` requests focus through the nearest `IFocus` service and returns false if the view has no such service, as can happen before attachment.

`IsFocused` reports whether that service names this view. `OnFocus` and `OnBlur` invalidate the border's appearance. Setting `Focusable` alone does not draw a focus ring or define Enter/Space behavior; those remain the control's responsibility.

The pad's pointer handler requests focus. Other custom controls must also decide whether a pointer action should move focus. Avoid forcing focus on every frame or every hover: that steals typing from the field the user chose.

## Keep traversal predictable

`RootView` handles Tab and Shift+Tab before forwarding ordinary keys to the focused view. Its traversal follows the view tree and considers views whose `Focusable` returns true. `IFocus.Next()` and `Previous()` use the same order and wrap; `GetNext()` and `GetPrevious()` inspect neighbors without wrapping by default.

Arrange the tree in a sensible reading order. Do not assume CSS tab indices or a platform accessibility tree controls this traversal. A view's focusability and keyboard behavior must be implemented explicitly, including in custom widgets.

## Release and restore focus

Call `Blur()` when a focus-owning custom view deactivates. Core `TextBox` already does this. A popup flow should remember a valid previous focus target and restore it only if that target still belongs to the active tree; a stale reference to a removed page is not a useful destination.

Software-keyboard requests follow `RequiresKeyboard`, which defaults to true for `ITextInputClient`. A non-text control can accept hardware keys without opening a software keyboard. Continue with [Keys and shortcuts](../keys/index.md) to distinguish commands from text entry.
