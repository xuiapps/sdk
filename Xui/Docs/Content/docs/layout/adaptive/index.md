# Adapt to available space

Put a sketch and its notes beside each other when room permits, then stack them when the page narrows. A width threshold makes the behavior predictable in a resized desktop window as well as a phone.

[A page that reflows](../../../../../Apps/DemoApp/Docs/Layout/ResponsiveExample.cs#ResponsiveExample)

## Make one decision from the allocation

The example uses 560 logical units as its threshold. Below it, each panel gets half the available height with a gap. At or above it, each gets half the available width. The view keeps the same child instances, so a real editor's state would not disappear during a resize.

Both measure and arrange use the same threshold. Measure supplies an appropriate child constraint; arrange uses the final rectangle and includes its X and Y origin. That keeps the container correct when it sits inside another page instead of at window origin.

The fallback sizes in `MeasureCore` handle an unconstrained parent. They are desired dimensions, not a promise that every parent gives the view 400 by 320. The final rectangle still controls arrangement.

## Prefer reflow before scaling

Wrapping, changing columns, and scrolling preserve readable text and useful input targets. Scaling an entire application down can make everything technically fit while making buttons difficult to use. Give content a chance to reflow first.

Use `IDeviceInfo` for actual input and preference questions, such as a touch-oriented design preset. Use available width for a layout question. A desktop window can be narrow; a tablet can be wide; a browser frame can be smaller than either.

The fixed article preview shows the narrow arrangement. To inspect the wide arrangement, run the example in a desktop window and resize past the threshold:

```sh
dotnet run --project Xui/Apps/DemoApp/DemoApp.Desktop.csproj -- --demo layout/responsive
```

Run that command from a checkout of the Xui repository.

## Keep the breakpoint understandable

Choose a threshold from the minimum useful content widths plus the gap. Test just below and above it. Avoid adding several nearly identical thresholds that cause navigation and content to jump at unrelated sizes.

For simple collections, [FlexBox](../stacks-flexbox/index.md) can wrap naturally without a custom breakpoint. Use a custom container when the structure itself changes and the layout needs an explicit rule.
