# Xui Player

Run a Xui preview beside your C# files, entirely in the browser. The extension
bundles Roslyn and the .NET WebAssembly interpreter; you do not need an installed
.NET SDK or the Microsoft C# extension to preview supported source files.

1. Open a folder or repository.
2. Click the **Xui** logo in the Activity Bar on the left.
3. The **Players** sidebar finds `xui.player.json` files. Press the play button
   beside a player to preview it, or **Create Player Example** to start a counter.
4. Edit the source and **save** to update the preview. **Reload on save** starts
   enabled; uncheck it to pause automatic updates. **Run** also includes unsaved edits.

Click a player row to edit its settings. The list updates as configurations are
created, edited, or removed. The sidebar also has Add and Refresh buttons.

For existing sources, add `xui.player.json`:

```json
{
  "entryType": "MyApp.Counter",
  "sources": ["*.cs"],
  "exclude": ["Program.cs", "Platform.cs"],
  "mode": "phone"
}
```

The entry type must be a public Xui View or Window. Phone mode includes device
selection and rotation. Set `mode` to `desktop` for a desktop window preview.
Compiler errors appear in Problems and leave the last working preview visible.
The replacement appears after its first rendered frame. Each update starts a new
app instance, so state resets. Stop releases the preview and compiler and prevents
saves from restarting it until you press Run again.

The progress strip shows loading, parsing, compilation, and startup stages with
measured counts where available and elapsed time. The final compiler phase uses
an animated indicator because Roslyn does not report a percentage.
Compiler references download in one compressed bundle with byte progress. The
bundle is reused after Stop/Run, and the compiler stays loaded between edits.
Once downloaded, the status shows unpacking and reference preparation separately
from compilation. Roslyn runs in a dedicated worker so hidden-frame throttling
does not stall it and the progress UI stays responsive during compilation.

A dedicated playground host can enable `xui.player.playground` to open the first
valid player's source and start its preview automatically in a trusted workspace.
The local playground also seeds a fresh profile with Xui first in the Activity
Bar and its sidebar open. Normal extension installs keep your existing layout
and start previews only when requested.

This initial profile compiles C# 13 against bundled Xui/.NET references. It does
not evaluate MSBuild, restore packages, run source generators, embed arbitrary
assets, or build native applications. It also does not provide IntelliSense.

VS Code agents can use the `xui_player` tool to run, inspect, click, and capture
the preview. Tool availability depends on the agent's integration with VS Code;
no coding agent or login is included.

See the [repository guide](https://github.com/xuiapps/sdk/tree/main/Xui/Utils/Player)
for building the VSIX, developing in browser VS Code, testing, and the message API.
