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

## Compose a service-backed screen

Declare a partial `ViewController` in the ToolKit. Mark an application-owned service with `[Export]` to provide it to descendants. A child controller can request the service by its declared type with `[Import]` on a writable property. Imports resolve on attach and clear on detach. Use `OnImportsReady()` when a local export depends on an upstream service. Your application creates and disposes exports.

[Edit and reorder a parts list](../../../../../Apps/DemoApp/Docs/State/PartsExample.cs#PartsExample)

Type into a part’s text box, then move its row. The row keeps its focus and draft because `[Key] = part.Id` identifies that part within the repeated construction site. Selecting a part replaces the details branch. Use distinct, stable keys among siblings from the same site.

An ordinary template rebuilds on an observed change. Add `[AutoRebind]` to reuse views and update bound properties. Use parameterless view constructors and writable properties in automatic templates. Express collection children with `Content = [...]`. The generator tracks observable property reads and collection changes during evaluation. Notifications queue one update for the next frame. The service must still synchronize any shared data read by the UI.

For custom reconciliation implement `IControllerViewUpdate.Rebind(View? root)`. Register reads there with `Observe(model, nameof(model.Property))`. The same helper lets a method called by a template declare dependencies that live inside the method.
