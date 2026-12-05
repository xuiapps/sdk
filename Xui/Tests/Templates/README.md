# Packaged starter tests

Run from the repository root:

```sh
dotnet test Xui/Tests/Templates/Xui.Tests.Templates.csproj
```

The fixture cleans **only this directory's ignored `Apps/` and `Artifacts/` folders**,
packs the local Xui packages (including `Xui.Templates`), installs the template into
an isolated template-engine hive, and generates three independent apps:

- `StarterCheck`: a simple name.
- `Acme.Widget`: a dotted namespace.
- `hello-xui`: a project name requiring C# identifier normalization.

Stop any apps launched from this folder before rerunning. The generated apps remain
available after tests; edits there will be discarded on the next run. A file lock
rejects overlapping test runs.

Three parameterization checks verify filenames, namespaces, mobile application IDs,
runtime compiler branches, and absence of repository project references. Build tests
then compile every name on every selected target, in Release. Every subprocess has
a timeout and a complete log in `Artifacts/`. A fresh NuGet cache and source mapping
require `Xui.*` packages to come from the local feed.

## Platform selection

By default, macOS and Windows test **Desktop, Emulator, Browser**; Linux tests
**Browser**. Desktop means the current host's native backend. A Mac build does not
validate Windows. Mobile builds require explicit selection and installed SDKs;
unselected platforms are not claimed as tested.

```sh
# macOS: configure installed Android tooling, then request all five targets.
export JAVA_HOME=/path/to/jdk-21/Contents/Home
export ANDROID_HOME=/path/to/Android/sdk
export ANDROID_NDK_HOME=/path/to/Android/sdk/ndk/version
XUI_TEMPLATE_TARGETS=Desktop,Emulator,Browser,Android,IOS \
  dotnet test Xui/Tests/Templates/Xui.Tests.Templates.csproj
```

Set `XUI_TEMPLATE_TARGETS` in your shell or CI environment. Android requires the
.NET MAUI Android workload (`dotnet workload install maui-android`), Java 21,
Android SDK and NDK to pack the native host. iOS requires macOS, compatible Xcode
and the MAUI iOS workload (`dotnet workload install maui-ios`). The starter's mobile
project uses MAUI for packaging, so the standalone `android` or `ios` workload is
not sufficient. iOS tests build for the host-architecture
simulator without signing. Device signing, store packaging, and browser AOT are not
covered by these tests.

To verify already packed release artifacts without repacking:

```sh
XUI_TEMPLATE_PACKAGES="$PWD/packages" \
  dotnet test Xui/Tests/Templates/Xui.Tests.Templates.csproj
```

The feed must contain exactly one template version and its matching Xui dependencies,
including `Xui.Runtime.Android.Host` when testing Android. Feeds inside `Apps/` or
`Artifacts/` are rejected before cleanup.

## Launch a generated app

After the corresponding build test passes:

```sh
dotnet run --file Xui/Tests/Templates/Run.cs -- --target Desktop
dotnet run --file Xui/Tests/Templates/Run.cs -- --target Emulator --name Acme.Widget
dotnet run --file Xui/Tests/Templates/Run.cs -- --target Browser --name hello-xui
dotnet run --file Xui/Tests/Templates/Run.cs -- --target Android --device emulator-5554
dotnet run --file Xui/Tests/Templates/Run.cs -- --target IOS --device YOUR_SIMULATOR_UDID
```

Browser serves at `http://localhost:5082`; override with `--url`. Desktop and emulator
open native windows. Android needs a connected device or running emulator; iOS uses
a simulator. Toolchain environment variables from the build also apply at launch.
The build tests compile apps without launching them. Apple CI then runs the iOS
simulator smoke check explicitly:

```sh
dotnet run --file Xui/Tests/Templates/SmokeIOS.cs
```

This check creates a temporary iPhone simulator on the newest installed iOS runtime,
installs the packaged starter, checks that it survives startup and a background/foreground
cycle, and saves logs and screenshots in `Artifacts/`. It deletes its simulator afterwards.
Pass a built `.app` path to check a local host instead of the generated starter.

The launcher is a .NET 10 file-based C# app using `Process.Start`; no shell script
is required. It holds a lock so tests cannot clean a running app. The generated
project is ordinary .NET code, so the launcher is optional:

```sh
dotnet run --project Xui/Tests/Templates/Apps/StarterCheck/StarterCheck.Desktop.csproj -c Release --no-build
```
