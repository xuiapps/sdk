# State and UI updates

Make a tap change what the reader sees. This counter keeps one integer and redraws a circle when it changes. Start the demo and tap anywhere: the number advances without rebuilding the view tree.

[A counter with local state](../../../../../Apps/DemoApp/Docs/State/CounterView.cs#CounterView)

## Store the fact, derive the picture

`count` is the state. `RenderCore` reads it and draws the current picture. The pointer handler changes it. Keeping those roles separate lets Xui redraw after a resize or exposure without accidentally incrementing again.

The handler uses `Bubble` because ordinary pointer events visit a view during both tunnel and bubble routing. Reacting to both would count one press twice. This example deliberately counts a **press**, not a completed click: dragging away after pressing still increments. Use a button or a capture-and-release gesture for actions that should cancel when the finger leaves.

## Request the right update

| Change | Request |
| --- | --- |
| A color, selection highlight, or number drawn inside a fixed area | `InvalidateRender()` |
| Text or content changes the desired size | `InvalidateMeasure()` and redraw |
| A custom container changes where children belong | `InvalidateArrange()` from inside the container, then redraw |
| A custom property affects several layout phases | `SetViewProperty(ref field, value)` inside a `View` subclass |

Built-in properties such as `Label.Text` already request their updates. Assign the property; do not rebuild the label merely to change its text. For a custom color property, `SetViewRenderProperty` avoids work when the value stays the same.

Invalidation asks the framework to schedule work. It does not synchronously paint, and several changes may share one frame. Do not call `RenderCore` yourself or start a permanent animation just to keep ordinary state visible.

## Pick an owner

Keep transient interaction state in the view: pressed pointer ID, hover, or an unfinished drag. Keep a draft that must survive page recreation in a separate model. Share application data through an explicitly owned service. A newly constructed view starts with new fields; navigation cannot preserve state that you discard.

Update view state on the UI thread. Follow [Async work and the UI thread](../async-work/index.md) when a request completes elsewhere. For shared models, see [Own and release resources](../resources/index.md) for a subscription that stops when its view becomes inactive.
