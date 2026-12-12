# Build a screen with ViewController

Start **Gift box builder** below, or open it in DemoApp under **Docs & Demos** with developer features enabled. Switch from Keepsake to Letterbox. The match jar stays in the draft, its compartment changes appearance, and two actions appear below it. Swap it for slim matches. The packing tray changes again while the gift note survives. The shelf still offers the writing prompt deck because the candle and notebook are still packed.

[Run the gift box builder](../../../../../Apps/DemoApp/Docs/State/Gifts/GiftScope.cs#GiftScope)

## Give the screen a service scope

Derive a top-level partial class from `Xui.ToolKit.UI.Controllers.ViewController`. It hosts the single view returned by `Template()`. The gift screen creates a draft for each instance and publishes it to its descendants.

```csharp
[Export] public GiftBox Box { get; } = new();
```

A packing panel requests that same instance with a writable property.

```csharp
[Import] public GiftBox Box { get; private set; } = null!;
```

The source generator emits service lookup by the member's declared type. On attach, imports resolve starting at the parent. A panel can import an upstream service and export its own instance of the same type to its children. Use a nullable property for an optional import. A missing required import fails at attachment. Override `OnImportsReady()` to initialize anything that needs the resolved values before children attach. The application owns the lifetime of each exported object.

## Turn a service change into a new branch

The gift service owns the box size, packed items and selected themes. A button calls a service operation such as `Box.SetBox(true)`. The service raises `INotifyPropertyChanged`. In an automatic template, the following conditional can replace an editing panel with a recipient view.

```csharp
[AutoRebind]
protected override View Template() => Box.Preview
    ? new RecipientPanel()
    : (View)new PackingPanel();
```

The controller records observable property and collection reads during evaluation. Notifications queue an update on the next animation frame before layout. After each successful update it stops observing sources the current branch no longer reads. If a helper hides observable reads inside its body, use `Observe(source, nameof(source.Property))` there or expose a change on the service. Background notifications can use the UI dispatcher. The service remains responsible for safe concurrent access to its data.

## Keep the right child when a list changes

Each view constructed in an automatic template has a source location that identifies its site. For a repeated site, set `[Key]` to a stable item identity. An index changes when an earlier row disappears. In the gift shelf, the gift identifier stays with its tile. Keys must be unique at a site within its parent.

```csharp
Content = [
    .. Box.Shelf.Select(gift => new Button
    {
        [Key] = gift,
        Text = GiftBox.Name(gift),
        Clicked = () => Box.Offer(gift)
    })
]
```

The generator reuses the keyed view and updates changed inputs. Removing or inserting another row can move that instance with its editing or focus state intact. Use parameterless view constructors, writable inputs, and a collection expression for children. Keep a draft that must survive removing an entire branch in the service. The gift note uses this rule when switching to recipient preview and back.

## Choose how the controller updates

A plain template rebuilds its content when an observed dependency changes. Add `[AutoRebind]` when you want the generator to reconcile the tree. For custom updates, implement `IControllerViewUpdate.Rebind(View? root)`. On the first pass the root is null. Return the view to display and call `Observe` for dependencies read by the handwritten update. Use `RequestRebind()` for an explicit refresh.

On detach the controller clears its imports, removes listeners, and releases its content tree. Reattaching starts again against the new parent. The ToolKit NuGet package includes the generator. When using project references, reference `Xui.CompileTime` as an analyzer as DemoApp does.

The smaller parts example lets you edit a field and move its row while watching the same editor retain its draft.

[Editable parts list](../../../../../Apps/DemoApp/Docs/State/PartsExample.cs#PartsExample)
