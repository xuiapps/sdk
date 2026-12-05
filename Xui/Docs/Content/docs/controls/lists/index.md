# Lists and repeated content

Show four trails and report which one the user selects. A ToolKit `ListView` provides a scrollable surface and selection visuals while each row supplies its own content.

[Choose a trail](../../../../../Apps/DemoApp/Docs/Controls/ListExample.cs#ListExample)

## Build rows from data

The example separates the names array from its row views. Each `ListViewItem` hosts a label through `ItemContent`. The list receives those rows through its init-only `Content` property, and `SelectionChanged` updates the heading using the selected index.

A Grid reserves a 72-unit heading row and gives the rest of the available height to the list. That bounded second row matters: the list contains its own `ScrollView`, so it needs a viewport rather than unlimited vertical space.

`DesignSystemView` supplies the selected and hover colors, item shape, and spacing. Keep the list and its items inside the provider.

## Treat selection as application state

`SelectedIndex` uses `-1` for no selection. A user selection invokes `SelectionChanged`; assigning the property programmatically redraws the list but does not invoke that callback. Update your model explicitly when code selects an item.

The current item implementation selects during pointer Down in the tunneling phase. Selection can therefore change at the beginning of a gesture that becomes scrolling. Do not use this callback for an irreversible action such as deleting a record or sending a payment. Let selection preview an item and use a separate explicit action to commit work.

This list does not provide complete keyboard selection behavior by default. Evaluate keyboard and accessibility requirements separately.

## Keep collection size under control

The list eagerly creates and measures its child views. It does not virtualize rows, recycle containers, or provide an observable collection binding layer. Four trails are inexpensive; thousands of rich rows require a different strategy.

For a changing small collection, rebuild the list content at an intentional boundary and restore selection using a stable data ID. Do not assume an old numeric index still names the same item after sorting or deleting. For a large collection, add paging or a virtualizing container and measure the result.

Try adding enough rows to make the example scroll, then select a row near the bottom. Check that the selected record, the visual highlight, and your application state still agree after any data update.
