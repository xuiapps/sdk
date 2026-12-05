# Deterministic UI tests

Test a counter without opening a native window. The test runtime supplies window services and software drawing; the test controls when layout, input, and animation occur.

The complete example below lives in an xUnit project. It needs Core, Core.DI, ToolKit.UI, Runtime.Test, bundled Inter fonts, and xUnit. The repository's Docs test project already supplies those references. It is test code, not app startup code for a native host.

[Counter test](../../../../../Tests/Docs/Examples/CounterTest.cs#CounterTest)

## Read the interaction in order

`Render()` establishes the initial layout. `RequireView` finds a stable ID and reports the intended action if it is missing. The mouse helpers target that view through the harness's coordinate conversion. Down and up travel through the window and event router; they do not invoke `Clicked` directly.

`Advance` moves the controlled frame clock so press feedback can finish. A second render brings the visual state current, and the assertion verifies that the label changed to `1`.

Use `app.Run` around the scenario. It preserves an earlier assertion failure if cleanup also discovers a snapshot mismatch. Dispose the harness even when the test fails.

## Remove sources of chance

Pass clocks, random sources, and data services into production code. Choose fixed data for a test instead of fetching a live network response. Advance animations with the harness rather than `Task.Delay`. Use bundled fonts whenever text metrics affect layout.

The harness also offers desktop and phone-emulator variants. A phone variant tests geometry and translated touch behavior; it does not turn a software test into a real iOS or Android IME test.

## Try another action

Send a second down/up pair and assert `2`. Then resize or use an emulator variant and verify the same behavior. Keep the assertion about the user's result, not private implementation fields.

For pixel and layout changes, add a [reviewed visual baseline](../visual-regressions/index.md) after the behavior assertion.
