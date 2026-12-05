---
title: Getting Started
description: Create a Xui app with a desktop sidebar and mobile page navigation using dotnet new.
---

# Getting Started

The Xui starter has a home page with the Xui logo and three buttons: **Hello, Xui!**,
**Counter**, and **About**. On a phone, a button opens a page with Back navigation.
On desktop, a menu on the left switches the main content and preserves page state.
The application pages are shared C# source in both layouts.

## Prerequisites

- .NET 10 SDK.
- Windows 11 or macOS 14+ for native desktop and the phone emulator.
- An editor with C# support.

## Create an application

Install the template package, then create and run an application:

```sh
dotnet new install Xui.Templates
dotnet new xui -n MyApp
cd MyApp
dotnet run --project MyApp.Desktop.csproj
```

This page describes the refreshed template in this checkout. Until that package
version is published, use the local package procedure below instead of the
NuGet.org install command.

To run the same pages inside the phone emulator:

```sh
dotnet run --project MyApp.Emulator.csproj
```

The emulator runs on the desktop runtime; it does not require an Android or iOS
SDK. For the browser host:

```sh
dotnet run --project MyApp.Browser.csproj
```

Open the URL printed by the development server. Native mobile builds use
`MyApp.Mobile.csproj` and require the corresponding .NET mobile workload and
platform tooling. Android builds require Java 21 and the Android SDK; iOS builds
require macOS and Xcode.

## Find your code

| File | Purpose |
| --- | --- |
| `MainWindow.cs` | Chooses desktop or mobile navigation and lists the three destinations. |
| `WelcomePage.cs`, `CounterPage.cs`, `AboutPage.cs` | Small, ordinary view trees. Start editing here. |
| `Application.cs` | Creates the main window when the app starts. |
| `Program.cs` | Sets up hosting and dependency injection. |
| `Platform.cs` | Selects the native/browser runtime and optional emulator/DevTools middleware. |
| `MyApp.targets` | App identity and the matching Xui package version. |
| `Xui.targets` | Shared platform symbols and package references. |

Each host project compiles the same application sources, with separate intermediate
and output directories. Specify the host project when running or building.

## Add a page

A page is a view. For example:

```csharp
using Xui.Core.UI;

namespace MyApp;

public sealed class GreetingPage : VerticalStack
{
    public GreetingPage()
    {
        Margin = 24;
        Add(new Label { Text = "Hello from my page!", FontFamily = "Inter", FontSize = 24 });
    }
}
```

Add a destination to the `NavigationShell` list in `MainWindow.cs`:

```csharp
new("Greeting", "Greeting", () => new GreetingPage()),
```

The shell creates the home button, desktop menu entry, page title, and mobile Back
button. Destination IDs must be unique; `Home` is reserved. Desktop destinations
are created lazily and retain their state when switching. Mobile pushes create a
fresh page and support the leading-edge Back gesture.

## Use shared controls

`Xui.ToolKit.UI` provides the navigation shell, buttons, inputs, and design tokens.
`DesignSystemView` supplies the theme to the controls beneath it. The starter
already wraps its shell in this provider.

`CounterPage.cs` demonstrates a button updating its own count without any platform code:

```csharp
var count = 0;
var button = new Xui.ToolKit.UI.Widgets.Button
{
    Text = "0", FontSize = 64,
    MinimumWidth = 200, MaximumWidth = 200,
    MinimumHeight = 200, MaximumHeight = 200,
    CornerRadius = new Xui.Core.Canvas.CornerRadius(100),
};
button.Clicked = () => button.Text = (++count).ToString();
```

## Build and verify the template from source

From the repository root:

```sh
dotnet test Xui/Tests/Templates/Xui.Tests.Templates.csproj
```

The verification suite packs the local framework and template, installs the `.nupkg` into an isolated template-engine hive
and generates three app names under `Xui/Tests/Templates/Apps/`. It checks name
substitution and builds Desktop, Emulator, and Browser on macOS and Windows from
the local feed. This does not change your normal `dotnet new` installation.

The suite cleans its generated apps on each run. See
[the template test README](https://github.com/xuiapps/sdk/blob/main/Xui/Tests/Templates/README.md)
for Android/iOS builds and commands to launch the generated apps.

To install the locally built template for normal use, pass its exact file path to
`dotnet new install`. When restoring the generated app, supply both the local
`packages` directory and NuGet.org as package sources until the matching framework
packages are published. Native Android host packages are built separately on an
Android-equipped machine; the release workflow performs that build and verifies
the generated Android app.

The template stages BlankApp's source files into `obj` during packing. It does not
keep another copy of the starter's pages or edit tracked files to stamp versions.
