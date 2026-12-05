# Shared pointer gestures

Build a slider-like surface that keeps following a drag when the pointer leaves its track. Press anywhere on the track, move horizontally, and release. A second contact cannot take over the first.

[Capture one drag](../../../../../Apps/DemoApp/Docs/Input/DragPad.cs#DragPad)

## Capture the sequence

`pointer` starts empty. A primary-button `Down` stores the ID and calls `CapturePointer` with `PointerGestures.Drag`. Later events must match that ID before they can change the value. The fraction stays between zero and one even when capture delivers a point outside the view.

The example subtracts `Frame.X` and the track's inset from the routed point. It then divides by the usable track width. Rendering applies the inverse relationship to place the thumb. Keep input and drawing geometry together like this; independent magic numbers eventually drift apart.

On release, clear state before releasing capture because capture changes can synchronously deliver `LostCapture`. Cancellation and lost capture clear the state too. Deactivation releases an unfinished sequence so the old page cannot retain the interaction.

The value label is formatted only when its displayed percentage changes. `RenderCore` reuses that string, so drawing another frame does not allocate another label. The explicit string also avoids the current browser issue with the Canvas interpolated-string overload.

## Tell containers what you recognize

| Marker | Meaning for cooperating containers |
| --- | --- |
| `PointerGestures.Tap` | A possible tap; an ancestor drag may steal it after movement crosses a threshold. |
| `PointerGestures.Drag` | A committed drag; ancestor scroll views should stand down. |
| `DragHorizontalTentative` | A horizontal candidate that can yield to vertical movement before commitment. |
| `DragVerticalTentative` | A vertical candidate that can yield to horizontal movement before commitment. |

These markers describe the gesture; they do not recognize it for you. Your control still decides when motion crosses its threshold and when to replace a tentative capture with `Drag`.

During `Down`/`Tunnel`, an ancestor can advertise a potential gesture with `PushPotentialGesture`. Descendants read `PotentialGestures` to adjust press feedback while recognition remains pending. The span belongs to that dispatch and must not be stored.

## Choose the right interaction

This example commits immediately, which suits a dedicated drag surface. For a horizontal slider inside a vertical scroller, use tentative horizontal recognition so an unmistakably vertical swipe can scroll the parent. For a button, commit the click only after a valid release inside its bounds; a press or cancelled sequence is not a click.

The demo concentrates on pointer ownership. A production slider also needs keyboard adjustments, visible focus, and a meaningful label. See [Focus and keyboard navigation](../../text-input/focus/index.md) for the next part.
