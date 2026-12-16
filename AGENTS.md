# Xui

Xui is a cross-platform .NET UI framework. Application code is written against a
platform-independent core; runtime projects connect that core to Windows, macOS,
iOS, Android, the browser, or deterministic software/test implementations.

Most projects target .NET 10. `Xui.CompileTime` targets `netstandard2.0` because it
is a Roslyn component. The repository solution is `Xui.sln`.

## Scoped guidance

Before changing one of these areas, read its local instructions in addition to
this file:

- `Xui/Runtime/AGENTS.md` — platform backends, native interop, and runtime parity.
- `Xui/Tests/AGENTS.md` — test-layer selection, deterministic harnesses, and
  snapshot handling.
- `Xui/Apps/AGENTS.md` — shared app sources and platform project composition.
- `Xui/Docs/AGENTS.md` — article authoring, compiled examples, navigation, and Markdown for AI readers.
- `www/AGENTS.md` — authored documentation, generated assets, and DocFX.

## Remote collaboration on visual changes

Xui can render headlessly. When a change affects what a user sees, write or
extend a visual test at the narrowest level that exercises the behavior. Use a
unit test for a drawing primitive, a component test for a view, or an integration
test for a screen or interaction. Capture the relevant states as SVGs or raster
images, inspect the output, and assert the expected visual result. For example,
when testing a keyed list, assert that the focused editor keeps its draft and
capture the list before and after the row moves.

Share these captures regularly while working with a remote developer. Attach
the actual test output in the chat when the first render works, when a failure
needs discussion, and when a fix changes the visible result. Include a PNG
preview when it makes an SVG easier to inspect inline. Caption each capture
with the action taken and the visible detail to check.

For a substantial feature advance, compose captures from the Xui tests into a
single SVG storyboard and share it with a PNG preview. Number the screens in
reading order and connect them with arrows. Follow one user goal from its
starting state through the interaction to its visible outcome. Give independent
features their own storyboards. Label the action or state change
between screens so a developer can follow how the feature works and see which
parts are complete. Place callouts beside the relevant screen detail, keeping
that detail visible. Match the tone to the app’s audience. For a small visual
change, a single captioned capture is enough.

## Architecture

### Abstract, Actual, and Middleware

The central boundary is in `Xui/Core/Core`:

- `Xui.Core.Abstract` contains the application-facing `Application`, `Window`,
  window contracts, lifecycle, and input event contracts.
- `Xui.Core.Actual` contains the interfaces a platform must implement:
  `IRuntime`, `IRunLoop`, `IDispatcher`, `IWindow`, and image services.
- A concrete `IRuntime` creates an Actual window for an Abstract window. Native
  events travel from the Actual window into the Abstract window; invalidation,
  title changes, keyboard requests, and other operations travel back to Actual.
- `Xui.Core.Middleware` defines components that implement both sides of the
  boundary. Middleware can sit between an app window and a real runtime to
  transform events or rendering. The emulator and DevTools use this pattern.

The usual object flow is:

```text
Application
  -> IRuntime / IRunLoop
  -> Abstract.Window <-> optional Middleware <-> Actual.IWindow
  -> RootView -> View tree
```

### UI, input, and rendering

- `Xui.Core.UI.RootView` connects an Abstract window to its `View` hierarchy.
- Native mouse, touch, keyboard, and frame callbacks enter
  `Xui.Core.Abstract.Window`, then pass to `RootView`.
- `Xui.Core.UI.Input.EventRouter` performs view-tree hit testing and event
  routing. Input and window event carriers are short-lived `ref struct` values.
- Rendering is driven by invalidation. A platform supplies
  `Xui.Core.Canvas.IContext`; the Abstract window updates and renders its
  `RootView` into that context.
- `Xui.Core.Canvas` is the Web-like 2D drawing and text-measure contract used by
  native, browser, SVG, and software contexts.
- `Xui.Core.UI.Layout` contains FlexBox and Grid. Basic views, layers, focus,
  overlays, text input, and view lifecycle code also live under `Xui.Core.UI`.
- `Xui.Core.GPU` contains the experimental GPU API, shader types, intermediate
  representation, and HLSL/MSL backends. `Xui.CompileTime` supplies the Roslyn
  compile-time side of this shader pipeline.

## Project map

### Core

- `Xui/Core/Core/Xui.Core.csproj` — foundational abstractions and shared
  implementation. Important areas include `Abstract`, `Actual`, `Animation`,
  `Canvas`, `Curves2D`, `Curves3D`, `GPU`, `Math1D`, `Math2D`, `Math3D`,
  `Memory`, `Middleware`, `Set`, and `UI`.
- `Xui/Core/Core.DI/Xui.Core.DI.csproj` — integration with
  `Microsoft.Extensions.Hosting` and application/window dependency injection.
- `Xui/Core/Fonts/Xui.Core.Fonts.csproj` — bundled Inter font assets used for
  consistent rendering and software text measurement.
- `Xui/Core/Core.Tests/Xui.Core.Tests.csproj` — xUnit tests for Core math, curves,
  UI layout, GPU types, shader generation, and software GPU behavior.
- `Xui/CompileTime/Xui.CompileTime.csproj` — Roslyn source generator/analyzer for
  GPU shader discovery and emission. It links the shared GPU IR and backend
  sources from Core.

### Platform runtimes

Each primary runtime implements the Actual contracts and references only Core:

- `Xui/Runtime/Windows/Windows.csproj` — Win32 windowing/input plus COM wrappers
  for Direct2D, Direct3D 11, DirectComposition, DirectWrite, DXGI, and WIC.
- `Xui/Runtime/MacOS/MacOS.csproj` — AppKit and Objective-C interop with
  CoreFoundation, CoreGraphics, CoreText, CoreAnimation, Metal, and dispatch
  wrappers.
- `Xui/Runtime/IOS/IOS.csproj` — UIKit and Objective-C interop with
  CoreFoundation, CoreGraphics, CoreText, CoreAnimation, and Metal wrappers.
- `Xui/Runtime/Android/Android.csproj` — binding-free Android retained composition
  targeting `net10.0`, with a C/JNI bridge and Java Canvas player.
  `Xui/Runtime/Android/Host/Android.Host.csproj` is the optional `net10.0-android`
  bootstrap/packaging adapter.
- `Xui/Runtime/Browser/Browser.csproj` — browser/WASM runtime backed by DOM and
  Canvas APIs.
- `Xui/Runtime/Software/Xui.Runtime.Software.csproj` — deterministic managed
  implementations used by tests and tooling: SVG drawing, font parsing and text
  measurement, tessellation, rasterization, bitmap rendering, and software GPU.

Supporting runtimes:

- `Xui/Runtime/Test/Xui.Runtime.Test.csproj` — deterministic application/window
  harness built on Core, Software, Fonts, DI, and Emulator.
- `Xui/Runtime/E2E/Xui.Runtime.E2E.csproj` — client-side harness for driving a
  real application through the DevTools protocol.

### Middleware and developer tooling

- `Xui/Middleware/EmulatorLegacy/Xui.Middleware.EmulatorLegacy.csproj` — wraps a desktop
  runtime, draws mobile device chrome/safe areas, and translates desktop input
  into emulated mobile input.
- `Xui/Middleware/DevTools/Xui.Middleware.DevTools.csproj` — runtime middleware
  for UI-tree inspection, SVG screenshot capture, synthetic input, and named-pipe
  control of debug desktop apps.
- `Xui/Middleware/DevTools.Client/Xui.Middleware.DevTools.Client.csproj` —
  protocol client shared by E2E infrastructure and the MCP server. This project
  exists in the repository but is not currently listed in `Xui.sln`.
- `Xui/ToolKit/UI/Xui.ToolKit.UI.csproj` — higher-level design-system primitives
  and widgets built on Core UI.
- `Xui/ToolKit/UI.Tests/Xui.ToolKit.UI.Tests.csproj` — UI library tests.

### Test projects

- `Xui/Tests/Component/Xui.Tests.Component.csproj` — component and rendering
  tests using Core, DemoApp, ToolKit UI, and the Software runtime; includes SVG
  and image snapshots.
- `Xui/Tests/Integration/Xui.Tests.Integration.csproj` — deterministic DemoApp
  scenarios driven through `Xui.Runtime.Test`, including desktop and emulated
  device variants. Expected SVGs live beside scenario README files.
- `Xui/Tests/E2E/Xui.Tests.E2E.csproj` — drives a real DemoApp process through
  `Xui.Runtime.E2E` and DevTools.
- `Xui/Tests/Memory/Xui.Tests.Memory.csproj` — isolated allocation regressions,
  stdio subprocess checks, and opt-in native frame profiling.
- `Xui/Tests/Docs/Xui.Tests.Docs.csproj` — documentation builder tests for Markdown,
  navigation, API outlines, LLM indexes, and embedded demos; also generates SVG figures.
- `Xui/Tests/Player/Xui.Tests.Player.csproj` — Roslyn compiler tests; sibling JavaScript
  suites verify browser-only compilation, preview, and the VS Code web extension.
- `Xui/Tests/Templates/Xui.Tests.Templates.csproj` — packs and installs the starter
  template, verifies name substitution, and builds generated apps from packages.
  See its README for platform selection, generated-folder cleanup, and launching.

- `Xui/Docs/Xui.Docs.csproj` — static homepage and Markdown guide builder with a
  local preview server. See its README for article folders and shared layouts.

### Apps

Apps share source within each app directory and select runtime references through
their local `.targets` files.

- `Xui/Apps/BlankApp` — minimal navigation starter and template source, with Desktop, Emulator, Browser, and
  Mobile project variants.
- `Xui/Apps/DemoApp` — framework feature and interaction test bed, with Desktop,
  Emulator, Browser, and Mobile variants. Component and integration tests reuse it.

Desktop projects select Windows or macOS from the host OS. Emulator projects add
the Emulator middleware over that desktop runtime. Mobile projects target Android
and iOS through MAUI host projects. Browser projects use Blazor WebAssembly.
Debug desktop variants can insert DevTools middleware.

### Utilities and ancillary tools

- `Xui/Utils/Templates/Xui.Templates.csproj` — package staging the maintained BlankApp sources as
  `dotnet new xui`. Files below `content/` are template-specific host recipes,
  not solution projects. `Xui/Tests/Templates` verifies the packed output.
- `Xui/Utils/Player` — browser-only Roslyn compiler, WASM preview host, and VS Code
  web extension. `Playground/` bundles a static Code OSS editor into the Docs site.
  Its README covers the fixed compilation profile and VSIX build.
- `Xui/Utils/AllocationProfiler` — opt-in C++ CLR profiler for exact scoped
  allocation stacks and portable-PDB memory test snapshots.
- `Xui/Utils/MCP/Xui.MCP.csproj` — stdio MCP server that starts or connects to
  DevTools-enabled Xui apps and exposes inspection, screenshots, input, and logs.
- `tools/DocsGenerator` — documentation asset generator.
- `tools/XuiApiExport` — Roslyn-based public API export utility.
- `tools/GlyphLoader`, `tools/PngEncoder`, and `tools/TesselatorPlayground` —
  experimental software-rendering/font utilities. These tools are outside
  `Xui.sln`; verify their project references before relying on them.

## Repository-wide implementation rules

- Use `NFloat` or the `nfloat` alias for UI coordinates, dimensions, angles, and
  other values that would otherwise be `float` or `double`.
- Preserve allocation-sensitive paths. Input events are `ref struct` values and
  should travel through window/view dispatch without heap event objects.
- Keep the Abstract/Actual dependency direction intact. Core defines contracts;
  runtimes implement them. Do not introduce platform dependencies into Core.
- A change to an Actual contract or Canvas operation may require updates across
  every runtime, middleware wrapper, the Software runtime, and test doubles.
  Search for all implementers before editing the contract.
- Platform support is not uniformly complete. Do not infer parity from an
  interface alone; inspect the relevant implementation for unsupported members.
- Native interop code is intentionally unsafe and resource ownership is part of
  the API design:
  - Single-call borrowed or temporarily retained handles use `ref struct`,
    commonly with a `Ref` suffix or nested `Ref`, and dispose within the call.
  - Owned handles that span several calls use a disposable `struct`, commonly
    with a `Ptr` suffix, and are disposed by their owning object.
  - Long-lived native objects use classes wrapping Objective-C or COM pointers
    and must respect native retain/release or AddRef/Release semantics.
- Prefer a focused project build/test while iterating. Use the full solution only
  when the change crosses project or platform boundaries; some app targets
  require optional platform workloads.
- Release builds enable stricter warning behavior in important projects. Do not
  assume a successful Debug build is sufficient for package-facing changes.

## Common commands

```sh
# Core library and unit tests
dotnet build Xui/Core/Core/Xui.Core.csproj
dotnet test Xui/Core/Core.Tests/Xui.Core.Tests.csproj

# Higher-level suites
dotnet test Xui/Tests/Component/Xui.Tests.Component.csproj
dotnet test Xui/Tests/Integration/Xui.Tests.Integration.csproj
dotnet test Xui/Tests/E2E/Xui.Tests.E2E.csproj

# Full solution; may require installed mobile/WASM workloads
dotnet build Xui.sln
```

When changing snapshot-producing tests, review the generated SVG/image diff
rather than accepting regenerated snapshots solely because the test runner
produced them.
