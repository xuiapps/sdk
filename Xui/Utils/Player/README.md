# Xui Player

Compile C# source files in the browser and run the resulting DLL in Xui's
WebAssembly interpreter. The VS Code extension bundles the runtime, Roslyn,
reference assemblies, emulator, and fonts. Preview users do not install .NET,
Microsoft's C# extension, or a development server.

This is the first browser preview profile, not an MSBuild implementation or a
replacement for a normal application build.

The [static playground](Playground/README.md) bundles the editor too. Normal Docs
builds publish it at `/playground/`, including the matching documentation sources
and previews. It runs entirely on GitHub Pages without a separate editor server.

## Build and install

Extension developers need the .NET 10 SDK, its matching `wasm-tools` workload,
and Node.js 24. These tools run only when building the extension package:

```sh
dotnet workload install wasm-tools
cd Xui/Utils/Player/VSCode
npm ci
npm run package
```

The output is `Xui/Utils/Player/VSCode/xui-player.vsix`. In VS Code, use
**Extensions: Install from VSIX** and select that file. The manifest contains
only a `browser` entry point, so execution uses the web extension host even in
desktop VS Code. No C# extension dependency is declared.

For browser extension development:

```sh
cd Xui/Utils/Player/VSCode
npm run build
npm run dev:web
```

This starts Microsoft's local VS Code web test environment with Xui Player
loaded at `http://localhost:5093` and a virtual copy of the example workspace.
On first visit, the dedicated **Xui Playground** profile places Xui first in the
Activity Bar and opens its sidebar. The editor opens `Counter.cs` and starts its
preview automatically. Later visits preserve the profile's Activity Bar order.
The host enables `xui.player.playground`; ordinary extension installations leave
this setting off and wait for an explicit Run. Automatic startup requires a
trusted workspace and an existing valid player configuration.
The development wrapper stages the browser tests and launches test-web.
It is not shipped in the extension. It does not publish an
extension to the Marketplace. Installation on the public vscode.dev site is a
separate distribution step; the local development host works before publication.

Open the **Xui** Activity Bar icon. The **Players** sidebar discovers
`xui.player.json` configurations; use the play button on a row to launch that
player, or click the row to edit its settings. The list updates when configurations
change. In an empty writable workspace, use **Create Player Example**.
The commands **Xui: Run Preview** and **Xui: Create Player Example** remain available.
The development host also supports documentation links with `?demo=<catalog-id>`. For example,
`http://localhost:5093/?demo=canvas/fundamentals/example1` opens the original
`Example1.cs` and runs that view immediately. `npm run build` exports the
supported DemoApp examples through the Docs app into `.playground/demos`; these
development workspaces are not included in the VSIX. The default editor opens
the counter under `.playground/Example`. Editing the virtual workspace preserves
the exported files and repository sources on disk. GPU shader generation remains
outside the browser profile, so that example does not advertise an editor link.
Edit `Counter.cs` and save to update the preview automatically. Saves are debounced
by 300 ms, and a save during a build schedules the latest revision afterward.
File changes made outside the editor also trigger updates for the active project.
Uncheck **Reload on save** to pause automatic updates. Manual Run includes unsaved
edits. Each update starts with fresh app state; this is a reload, not CLR metadata
hot reload. The previous app stays visible until the replacement renders.
Compilation failures appear in Problems and preserve the last working app.
Stop or closing the panel disables automatic updates until the next manual Run.

The progress strip shows the active stage and elapsed time. Asset, runtime,
reference, and source counts reflect completed work within that stage. Roslyn's
binding/emission stage is indeterminate; there is no invented overall percentage.
Compiler references travel as one content-addressed gzip bundle (about 10 MB for
the current profile), with byte progress during download and assembly counts
during preparation. The Player retains the bundle across Stop/Run and keeps the
initialized compiler across source edits. Download progress renews the runtime's
two-minute inactivity watchdog, with a ten-minute maximum per operation. The
managed reference download also has a five-minute deadline.
After the download, progress switches to unpacking, reference preparation,
parsing, and compilation. Roslyn runs in a dedicated worker so synchronous
emission does not block the editor or depend on hidden-frame timer scheduling.

## Preview an existing app

Put `xui.player.json` next to the app's shared sources:

```json
{
  "entryType": "Xui.Apps.BlankApp.MainWindow",
  "sources": ["**/*.cs"],
  "exclude": ["Program.cs", "Platform.cs", "Platforms/**"],
  "mode": "phone"
}
```

Use the full name of a public concrete `View` or `Window`. A View receives a
window and the default Xui design system. A Window supplies its own content and
theme. The Player creates the entry object using `ActivatorUtilities`; its service
provider supplies the browser runtime and Inter fonts. Custom application service
registration and Application/Program entry points are not implemented yet.

Globs are relative to the manifest. `obj`, `bin`, `node_modules`, and `.git` are
always excluded. Keep source paths inside the project directory. The initial
limits are 256 C# files and 2 million source characters. Multiple configurations
open a project picker. `mode` accepts `phone` or `desktop`.

The profile provides C# 13, nullable annotations, unsafe code, standard SDK
implicit usings, and `BROWSER`, `EMULATOR`, `XUI_PLAYER`, `DEBUG`, `TRACE`, `NET`,
`NET10_0`, and `NET10_0_OR_GREATER` symbols. Add custom symbols with `defines`.
Bundled references include Core, Core.DI, ToolKit.UI, Fonts, Emulator, Browser,
and the host's .NET dependencies. The exact versions match the built extension.

The Player does not evaluate `.csproj` or `.targets`, restore NuGet packages,
run source generators, compile Razor, package native apps, or implement arbitrary
build tasks. Custom assets/resource embedding and GPU shader generation are not
part of this first profile. Inter and the browser runtime assets are bundled.
Use normal `dotnet build`/publish for the actual app and its platform targets.

## Agent and extension integration

The `xui_player` VS Code language-model tool exposes `run`, `status`, `inspect`,
`click`, and `screenshot`. Agents using VS Code's tool API can discover it; other
agent extensions are not automatically compatible. No AI account, model, or
credential is bundled with the Player.

Other extensions can use the exported extension API (`run`, `status`, `inspect`,
`screenshot`, `click`) or the `xui.preview.run`, `xui.preview.inspect`,
`xui.preview.screenshot`, and `xui.preview.click` commands.

- Run returns a status and Roslyn diagnostics, including zero-based source ranges.
- Status includes `progress` while busy: `stage`, optional `role`, and measured
  `completed`/`total` counts. A zero/missing total means indeterminate; terminal
  states clear progress. The runtime forwards these as `progress` protocol events.
- Inspect returns type names, IDs, frames, button text, and children (bounded to
  32 levels and 1,000 views). App frames are in Xui's coordinate space; a phone
  emulator can transform them relative to the canvas.
- Click accepts `{ "x": 120, "y": 250 }` in canvas CSS pixels and routes mouse
  input through the browser runtime. Use a screenshot to locate emulated content.
- Screenshot returns a PNG data URL through the command API, or image content
  through the language-model tool where that VS Code API is available.

The versioned `xui-player/1` message protocol connects the Player to its runtime
frames. The extension mediates editor access; user code cannot issue arbitrary
VS Code commands. An opaque sandboxed frame owns the compiler worker; a separate
sandboxed frame executes the app. The compiler worker has no application entry
point and receives only the compilation request and bundled assets.
Each successful run replaces the execution frame, including its loaded assemblies
and static state. Stop releases both runtimes, including the compiler worker.
This profile executes trusted workspace code; it is not a robust
execution service for hostile programs or infinite loops.

## Static website reuse

`npm run build` also writes `artifacts/player-host/wwwroot`. Its `index.html` is a
small development harness using the same `XuiPlayer` JavaScript API as VS Code.
The output contains no backend. The parent loads bundled assets and relays their
bytes into opaque runtime frames. This works with ordinary static hosting and
VS Code’s private resource URLs, which child frames cannot fetch directly.
JavaScript modules and fonts receive frame-local blob URLs; other runtime and
compiler assets use a bounded, read-only media relay. User code never receives
the extension’s editor-message capability.

The compiler emits ordinary PE DLL bytes in memory. Roslyn reference DLLs are
exported at publish time, separately from the runtime's WebCIL assets. Trimming
and user-code AOT are disabled so future source can call the bundled APIs. The
extension build may relink the WASM interpreter; this happens once at packaging,
not when a user presses Run.

## Verify

```sh
dotnet test Xui/Tests/Player/Xui.Tests.Player.csproj -c Release
cd Xui/Utils/Player/VSCode
npm ci
npm run build
npx playwright install chromium
npm test
npm run test:browser
npm run test:web
npm run test:playground
```

The browser suite compiles and executes the example DLL, clicks its button,
checks diagnostics and restart state, exercises desktop/phone modes, and captures
screenshots under `artifacts/player-tests`. It uses full Chromium with normal
background throttling, checks worker shutdown, and injects a worker startup
failure to verify immediate error reporting. The VS Code suite runs in a real web
extension host with no C# tools and verifies virtual workspace reads, unsaved
edits, diagnostics, inspection, and screenshot messages.
The playground suite starts its own host on port 5097 and verifies per-demo
source selection, the rendered entry type, save reload, and preservation of the
original sources. `XUI_PLAYGROUND_PORT` overrides the development server port.
