# Xui apps

App directories contain shared application source plus small host projects for
the supported environments. Follow the repository-root `AGENTS.md` first.

## Composition model

Most apps have three kinds of build file:

- `<App>.<Variant>.csproj` selects the SDK/target framework and imports the two
  target files.
- `Xui.targets` selects Core, middleware, and runtime references from the host OS,
  target framework, WebAssembly SDK, and `XuiDevEmulator`.
- `<App>.targets` supplies app identity, compiler settings, packages, and
  app-specific project references.

Shared files such as `Application.cs`, `MainWindow.cs`, `Program.cs`, and
`Platform.cs` compile into multiple variants. Platform-host resources live under
`Platforms`, `Properties`, `Resources`, or `wwwroot` and are conditionally
excluded by `Xui.targets`.

Current app families:

- `BlankApp`: Desktop, Emulator, Browser, and Mobile.
- `DemoApp`: Desktop, Emulator, Browser, and Mobile.

## Runtime selection

`Xui.targets` defines the symbols consumed by `Platform.cs`:

- Desktop selects `MACOS` or `WINDOWS` from the host OS.
- Emulator adds `EMULATOR` and wraps that desktop runtime in
  `EmulatorPlatform`.
- Mobile selects `IOS` or `ANDROID` from the target framework.
- Browser selects `BROWSER` from the WebAssembly SDK.
- All app families define `DEVTOOLS` for Debug desktop and emulator builds;
  their `Platform.cs` wraps the selected runtime in `DevToolsPlatform`.
  `--enable-stdio-jsonrpc` selects direct stdin/stdout control instead of the
  default named-pipe transport. See `Xui/Middleware/DevTools/README.md`.

Keep MSBuild conditions, project references, symbols, and the `Platform.cs`
branches synchronized. If a common `Xui.targets` behavior changes, inspect every
app's copy: these files are currently duplicated and may drift.

Do not put ordinary shared UI behavior behind platform conditionals. Keep native
host startup/resources under `Platforms`, and keep runtime selection centralized
in `Platform.cs`.

## App-specific roles

- BlankApp is the minimal starter: a logo and three pages using ToolKit navigation.
  Template packing stages these same app sources; keep them small and readable.
  `Xui/Utils/Templates/PrepareTemplate.cs` converts project references to packages
  and protects C# compiler directives during `dotnet new` processing.
- DemoApp is both a feature showcase and a test fixture. Component and
  integration projects reference its desktop project and source types.
- DemoApp's developer settings reveal Docs & Demos and Testing. The latter
  includes the former load app's rendering workload and SDK scrolling/hover checks.
  The Clock page owns a separate native desktop window and closes it on navigation.

Changes to DemoApp IDs, class names, navigation order, text, geometry, examples,
or interaction states can affect component, integration, and E2E tests. Search
`Xui/Tests` for consumers before renaming or removing them.

## Adding or changing a variant

1. Inspect another app with the same variant.
2. Keep the variant project small; put shared settings in the app targets.
3. Add the correct runtime and middleware conditions to `Xui.targets`.
4. Add or update the matching `Platform.cs` branch.
5. Check platform resources and exclusion globs.
6. Add the project to `Xui.sln` only when it is intended as a maintained solution
   project.
7. Build the new variant and at least one existing sibling variant.

Mobile projects are MAUI single-project hosts targeting `net10.0-android` and
`net10.0-ios`; they require the corresponding workloads. Browser projects use
the WebAssembly SDK and may require `wasm-tools`, especially for AOT builds.

## Validation

Use the app that owns the change:

```sh
dotnet build Xui/Apps/BlankApp/BlankApp.Desktop.csproj
dotnet build Xui/Apps/BlankApp/BlankApp.Emulator.csproj
dotnet build Xui/Apps/DemoApp/DemoApp.Desktop.csproj
dotnet build Xui/Apps/DemoApp/DemoApp.Emulator.csproj
dotnet build Xui/Apps/DemoApp/DemoApp.Browser.csproj
dotnet build Xui/Apps/DemoApp/DemoApp.Mobile.csproj -f net10.0-android
dotnet build Xui/Apps/DemoApp/DemoApp.Mobile.csproj -f net10.0-ios
```

Run DemoApp-related suites from `Xui/Tests/AGENTS.md` when shared DemoApp content
or behavior changes. A successful compile of one variant does not validate the
conditional branches of its siblings.
