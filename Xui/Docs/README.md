# Xui documentation builder

A .NET 10 console application. ASP.NET Core supplies the local static-file server
through a framework reference. [Markdig](https://github.com/xoofx/markdig) renders
Markdown at build time; visitors receive ordinary static HTML.

Building the bundled playground also requires Node.js 24 and the .NET 10
`wasm-tools` workload. Visitors need only a browser.

Run these commands from the repository root:

```sh
# Generate static files and exit.
dotnet run --project Xui/Docs

# Generate, serve at http://localhost:5080, and restart when sources change.
dotnet watch --project Xui/Docs --no-hot-reload

# Serve without watching, or explicitly request a one-off build.
dotnet run --project Xui/Docs -- serve
dotnet run --project Xui/Docs -- build
```

`Program.cs` detects the `DOTNET_WATCH=1` environment variable set by
[`dotnet watch`](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-watch).
An explicit `build` or `serve` argument takes precedence over detection.
`--no-hot-reload` makes C#, HTML, CSS, JavaScript, and asset edits restart the process and rerun generation;
refresh the browser after a rebuild. Stop the server with Ctrl+C.
The local server sends `Cache-Control: no-store` so page and asset edits are not
hidden by browser caching. If upgrading from an older preview, hard-refresh once
to discard previously cached files. This header does not change the static output
or GitHub Pages caching.

Output is the `site` directory beside the executable, normally
`Xui/Docs/bin/Debug/net10.0/site/` (or `Release` with `-c Release`). Its contents
are static files suitable for GitHub Pages; no server is needed in production.

## Source folders

- `Pages/` contains authored HTML, starting with the existing homepage, `index.html`.
- `Assets/` contains shared CSS, homepage JavaScript, images, icons, and the domain file.
- `Layouts/` contains the header and footer shared by the homepage and articles, plus the article layout.
- `Content/docs/` contains Markdown article folders and `navigation.json`.
- Inter fonts are linked from `Xui/Core/Fonts/Inter` into `Assets/fonts` during the build.

MSBuild stages these inputs beside the executable. `SitePages.cs` renders the shared layout tokens, copies static assets, and builds
the Markdown articles. `Program.cs` adds
`.nojekyll` for GitHub Pages. Rebuilding clears staged inputs and regeneration
clears site output so removed files do not linger. Edit the source folders, not
the copies under `bin/`.

## WebAssembly demo

The builder publishes `Xui/Apps/DemoApp/DemoApp.Browser.csproj` on its first run
and copies the resulting `wwwroot/` into `site/wasm/`. The homepage loads that app
on demand in an iframe, with desktop and emulated phone modes. Both use the same
published bundle. Nothing is installed on the visitor's machine.

```sh
# Rebuild the demo after changing DemoApp or its dependencies.
dotnet run --project Xui/Docs -- --wasm

# Rebuild the demo and then serve the site.
dotnet run --project Xui/Docs -- serve --wasm

# Build a fresh ahead-of-time demo for deployment.
dotnet workload install wasm-tools
dotnet run --project Xui/Docs -c Release -- build --wasm --aot
```

The default uses a Release publish with `RunAOTCompilation=false`: C# assemblies
run on the .NET WebAssembly runtime. `--aot` selects native WebAssembly compilation
with `RunAOTCompilation=true` and `WasmStripILAfterAOT=true`, matching the existing
deployment. AOT needs the `wasm-tools` workload and takes considerably longer.

Successful publishes are cached separately under `artifacts/docs-wasm/interpreted`
and `artifacts/docs-wasm/aot`. Ordinary builds and watch restarts reuse the selected
cache, including after the generated site is cleared. **Shared documentation demo source changes invalidate the cache automatically.**
Other app source changes require `--wasm` to republish. Avoid leaving that
flag on the watch command when only editing pages. To preview the cached AOT demo,
use `dotnet watch --project Xui/Docs --no-hot-reload run -- --aot`.

The equivalent standalone publish command, run from the repository root, is:

```sh
dotnet publish Xui/Apps/DemoApp/DemoApp.Browser.csproj -c Release \
  -p:RunAOTCompilation=false -p:WasmStripILAfterAOT=false \
  -o artifacts/demoapp-wasm
```

Copy the **contents** of that output's `wwwroot/` directory to the site's `wasm/`
directory. It includes HTML, JavaScript, `_framework/*.wasm`, fonts, and app assets.
The docs builder handles publishing and copying automatically using its own cache;
the standalone output above is also used by the existing deployment script.

## Markdown articles

Each article owns a folder:

```text
Content/docs/getting-started/
  index.md
  diagram.svg          # optional colocated assets
```

The builder copies ordinary Markdown and assets unchanged, then generates
`docs/getting-started/index.html` beside them. Readers open
`/docs/getting-started/`; tools can retrieve `/docs/getting-started/index.md`.
The page links to its Markdown source using both a visible link and
`<link rel="alternate" type="text/markdown">`.

To add a page, create its `index.md` and register it in `Content/docs/navigation.json`:

```json
{
  "title": "Start here",
  "pages": [
    {
      "file": "getting-started/index.md",
      "title": "Getting Started",
      "description": "Install .NET, create a Xui app, and run it in the phone emulator."
    }
  ]
}
```

The file contains an array of groups like this one. The first group supplies the
prominent Getting Started and Reference links. Subsequent groups set `category`
to a broad section, such as `Graphics and 3D`, and `title` to a topic, such as
`Canvas and 2D drawing`. Categories appear in first-occurrence order; topic/page
order within each category follows the JSON. Categories use section headings;
topics use compact chevron disclosures, with the current article's topic open.
Set a topic's `file` to its authored overview (for example `canvas/index.md`)
and include that overview first in `pages`. Its Markdown contains an introduction
and a linked article list. Clicking an unselected topic or article navigates and
expands it; clicking the selected row toggles expansion. Articles expose links to
their Markdown headings, using the same generated IDs as their HTML content.
Keep the overview's article list and Reference up to date alongside navigation.
These disclosures work without JavaScript. See AGENTS.md for the 4-7 item
taxonomy guideline and when to consolidate or subdivide groups.
Every listed path must exist, use lowercase slugs, and end in
`/index.md` (or be the section's `index.md`); duplicate paths fail the build.
`Content/docs/reference/index.md` is the table of contents at `/docs/reference/`, with
planned article scopes grouped in reading order. Only published articles have links;
replace a planned title with its article link when the guide is written and register
the new page in navigation. Getting Started is the first menu item and links to
Reference, the second item. Without a section `index.md`, the landing URL redirects
to the first registered page. The sidebar marks the active article, and wraps above the article on narrow
screens. There is no JavaScript routing or client-side Markdown rendering.

Author cross-article links as `[Other page](../other-page/index.md#heading)`.
The HTML renderer rewrites these to `../other-page/#heading`, while raw Markdown
links continue to work. Image links such as `![Diagram](diagram.svg)` work in both
formats. Fenced code blocks, headings with anchors, tables, and authored HTML are
supported. Source links are expanded at build time as described below; their
published Markdown contains the extracted code and asset links.

`LlmIndex.cs` lists article Markdown URLs in the root `llms.txt`; there is no
separate docs `llms.txt` for this small collection. New guide source lives here;
`www/docs` remains the legacy collection until its pages are migrated.

## Article demos and source snippets

The shared catalog is `Xui/Apps/DemoApp/Docs/DocumentationDemos.cs`. Each entry has
an ID, title, source path relative to `DemoApp/Docs`, named region, and a view
factory. Those sources compile into both DemoApp and the docs builder. They must
stay platform independent. The builder references Core, Core.DI, Fonts, ToolKit.UI,
Software, and Test, and runs the CompileTime shader analyzer. Static previews
activate the view in a deterministic test window, render with bundled fonts, then
remove it to release activation-scoped work. GPU examples show their explicit
Canvas fallback in SVG; their live browser demo exercises the real GPU path.

An article includes source with a standalone, ordinary Markdown link. The path is
relative to the authored article, and the fragment names a C# region:

```markdown
[Example 1](../../../../../Apps/DemoApp/Docs/Canvas/Fundamentals/Example1.cs#CanvasFundamentals)
```

This link is visible in source-control previews and opens the source in VS Code.
At build time it becomes a highlighted C# block. Omit the fragment to include the
whole file. Links inside prose, code fences, or comments remain ordinary Markdown;
images and external links are never expanded.

To pair the region with its runnable demo, put this comment outside the region in
the C# source:

```csharp
// xui-demo: canvas/fundamentals/example1
#region CanvasFundamentals
// Required usings and complete view declaration go here.
#endregion
```

The comment identifies the registered catalog entry and supplies the demo ID used
by the app's `--demo` argument and browser query. Its source path must match the
catalog. Linking the whole file or the catalog's region adds the SVG and live preview beside the
snippet; linking another region, or a file without this comment, produces code
only. The comment is a normal C# comment, not a custom compiler pragma.

`ArticleDemos.cs` parses Markdown links and uses Roslyn to find the named `#region`
and format its declarations. Include the required `using` directives inside the
region. `DemoApp/Docs/**/*.cs` and `Docs/Content/**/*.cs` are embedded at compilation,
so extraction cannot accidentally read a newer file than the compiled preview and
works from staged build output. To include another source tree, add an
`EmbeddedResource` in `Xui.Docs.csproj` with a logical name of
`SnippetSources/<repository-relative-path>`. Missing sources, missing/duplicate
regions, invalid demo metadata, or incomplete declarations fail generation.

The builder instantiates the same view through `SVGDocument` at 400 by 600 logical
units with bundled Inter fonts embedded in the SVG. It writes the SVG and extracted
C# beside the article. The published `index.md` contains the expanded C# fence and
links to the preview and runnable demo; there are no unresolved source includes for AI
readers. Source Markdown keeps the clickable link, so there is no manually copied code.
Generated output belongs under `bin` or the deployment directory, not in source.

On wide screens code and preview sit beside each other; smaller screens stack
them. Start demo creates an iframe using `wasm/?embed=1&demo=<id>`, relative to the
site root (including GitHub Pages project paths). Only that view is hosted, with
no gallery navigation or emulator chrome, in a 400 by 600 browser viewport. The
first SVG frame and the live view use the same content. Browser font rendering
can differ slightly from the software renderer. Progress comes from actual WASM
download events; ready/error messages are checked against the iframe and origin.
Close removes the iframe and restores the static preview. No JavaScript means the
SVG, snippet, downloads, and Open demo link still work.

The **Edit in VSCode Web** action opens the same example's complete source file
and starts its browser-player preview. Saving updates the preview. The editor
uses a virtual copy, so edits do not change DemoApp's source files on disk.
The current browser profile excludes the GPU triangle because it requires the
shader generator.

Normal `build`, `serve`, and deployment `pages` commands build and copy the
complete static editor into `playground/`. Install Node.js 24 alongside the .NET
and WASM prerequisites. The builder installs locked npm dependencies and bundles
Code OSS, Xui Player, Roslyn, .NET WASM, fonts, and the editable examples. It caches
the output in `artifacts/playground` using a source fingerprint; article-only
edits reuse the cache. Delete `artifacts/playground.sha256` to force a rebuild.

The generated `playground.json` defaults to `./playground/`, resolved relative to
that file. Local docs open `http://localhost:5080/playground/`; the same output
on GitHub Pages opens `https://xuiapps.com/playground/`, including support for a
project-site prefix. No backend, account, or installed SDK is needed to edit and
preview. Saved edits to the bundled files persist in that browser's local
storage; they are not uploaded or committed. See
[the static playground guide](../Utils/Player/Playground/README.md) for limits.

For extension development, you can still start Microsoft's local test host:

```sh
cd Xui/Utils/Player/VSCode
npm ci
npm run build
npm run dev:web
```

Set `XUI_PLAYGROUND_URL=http://localhost:5093/` before running Docs to use this
host instead. The override accepts an absolute HTTP or HTTPS URL. The deployed
playground uses MIT-licensed Code OSS packages, not Microsoft's test distribution.

The Player build runs `dotnet run --project Xui/Docs -c Release -- players
<directory>` to export the catalog into `.playground/demos`. Each directory
contains `xui.player.json`, the original source under `DemoApp/Docs`, and a README.
This command skips API analysis and DemoApp WASM publishing. Regenerate with
`npm run build` after changing an example when using the development host. Both editors accept
`?demo=canvas/fundamentals/example1` and rejects unknown IDs.

To launch an isolated example from the repository:

```sh
dotnet run --project Xui/Apps/DemoApp/DemoApp.Desktop.csproj -- --demo canvas/fundamentals/example1
```

The normal desktop and mobile galleries also expose the documentation examples under
**Docs & Demos**, after enabling **Developer & preview**. When adding an example,
add a gallery wrapper/menu entry there as well as a catalog entry. A direct demo
launch deliberately bypasses the gallery and does not change the user's setting.

Editing a shared documentation demo causes watch to rebuild snippets/SVGs and
republish cached WASM. The deployment `pages` command assumes its WASM bundle was
already published from the same checkout, as the Web workflow does. Other DemoApp
changes still need `--wasm` locally.

## Publishing and API

To render into an already assembled site without publishing WASM:

```sh
dotnet run --project Xui/Docs -c Release -- pages _site
```

This overlays the homepage, shared assets, and new guides, regenerates the API,
then refreshes the root `llms.txt`. It preserves WASM output. Ordinary `build`/`serve`
commands clear their output first. When assembling a deployment, begin with a clean
site directory so removed legacy files cannot survive.

The existing Web workflow builds legacy DocFX guides and the AOT DemoApp, then
calls this C# renderer as the final step of `tools/build-web.ps1`. The published
Getting Started URL uses this layout; its old `.html` URL redirects to it.
The .NET builder generates the API in both local preview and deployment.

## API reference

`api-projects.json` lists repository-relative project paths. It includes Core,
Core.DI, ToolKit.UI, Emulator, and every runtime project: Software, Test, E2E,
Browser, Windows, macOS, iOS, Android, and Android.Host.
Add another project to include another assembly. The builder restores each project;
install any SDK workloads they require. The Android.Host reference needs the
`android` workload (`dotnet workload install android`), an Android SDK, and JDK 21.
The builder honors `JAVA_HOME` and `ANDROID_HOME`; on macOS it can locate an
installed JDK 21 via `java_home` if the configured Java path is missing.
The other runtime libraries
target plain .NET and can be analyzed on any host OS. Add new source paths to the `Watch` items
in `Xui.Docs.csproj` if their edits should restart the preview automatically.

`ApiReference` uses Roslyn's `MSBuildWorkspace` to load each actual project in
Release configuration, including its compile items, preprocessor symbols,
references, implicit usings and partial declarations. Compilation errors stop
generation. This is a build-time analyzer in the documentation application;
Core has no dependency on documentation tooling.
Android documentation uses SDK reference assemblies; the custom Java/native build
targets skip design-time analysis, so no NDK or native bridge compilation is needed.
Normal Android builds still run those targets and require the native toolchains.

Only public, protected and protected-internal declarations in externally visible
types are included. Private, internal and private-protected declarations are
omitted. Constructors, methods, operators and accessors have no bodies; ordinary
field/property initializers and constructor calls are removed. Constants, enum
values, attributes, generic constraints and optional argument defaults remain.
The `.cs` output is reference syntax (`public void Run();`), not compilable source.
Record and primary-constructor syntax is retained; compiler-synthesized members
are not expanded. Inherited members remain on their declaring type.
Shared usings appear once at the file root. Declarations with matching local
imports share a namespace block; separate alias scopes remain separate. XML
comments following another member are separated by a blank line.

Output is compactly grouped by assembly and namespace:

```text
api/index.html                         # assembly table of contents
api/index.md
api/xui-core/index.html                # namespace table of contents
api/xui-core/index.md
api/xui-core/index.cs                  # complete assembly outline for AI
api/xui-core/xui-core-abstract/index.html
api/xui-core/xui-core-abstract/index.md
api/xui-core/xui-core-abstract/index.cs # namespace outline with XML comments
```

The API sidebar starts with a selectable API Reference overview, then groups its
Assembly → Namespace → Type tree under source-area headings: Core, Middleware,
Runtime, Tests, and ToolKit. Test and E2E runtimes appear under Tests. These headings
are static; only assemblies and namespaces expand. Native HTML disclosures
collapse assemblies and namespaces without JavaScript. Clicking any part of an
unselected row, including its chevron, opens its page and expands it. Clicking the
selected row toggles expansion. Type links jump to declaration anchors. The current
assembly and namespace open automatically; the rows also support keyboard activation.
Only the selected assembly's namespaces and the selected namespace's types are
included in each sidebar, keeping pages small as the catalog grows. Selecting a
different row loads its page and expanded branch.

Every C# outline has matching HTML and Markdown. Namespace pages contain type
declarations and readable XML summaries, parameters, returns, remarks and
examples. `cref` links within the assembly use stable anchors; `<inheritdoc/>`
resolves overridden and implemented members (including explicit `cref`). External
references without a generated target remain text. Root `llms.txt` lists each
complete assembly C# outline with its smaller namespace outlines nested beneath it,
including line counts and an assembly Markdown guide link. It explains that the
assembly already contains its namespaces, so consumers can choose the whole API
or a focused part without downloading duplicates. There is no separate API map
or page per member. The root map is ASCII-only; generation rejects non-ASCII
characters in indexed titles or paths rather than silently replacing them.

C# fences in guides and API pages are parsed with Roslyn and highlighted at build
time in the shared Xui palette. Generated declaration names link to their member
sections, which have permalink titles and individual signatures. Symbol annotations
also link referenced types to their declarations across all analyzed assemblies,
including aliases, generic arguments, base types, and member signatures. Types
outside the generated reference remain plain text. Roslyn symbol resolution
distinguishes identically named types in different namespaces. The annotations
preserve the correct destinations for overloads, and Markdown source offsets keep
identical signatures on different types distinct. Markdown and C# downloads remain
plain text; no browser highlighter or JavaScript is needed.

The renderer replaces the generated `api/` directory, so removed declarations do
not leave stale pages. Generated files live under `bin/` or the deployment output;
edit Core's XML comments rather than generated reference files. The older
`tools/XuiApiExport` remains independent for its existing MCP resource consumer.

## Validation

```sh
dotnet test Xui/Tests/Docs/Xui.Tests.Docs.csproj -c Release
node Xui/Runtime/Browser/browser-tests/docs.mjs http://localhost:5080
```

The browser test uses the repository's existing Playwright test setup. It also
accepts a generated site directory, and checks desktop/mobile layouts, links,
Markdown retrieval, and shared navigation with JavaScript disabled. These checks
run in the Web workflow before publishing.

## Web Harness

Open `/harness/` on the generated site, or serve `Xui/Docs/Assets` with
`python3 -m http.server --directory Xui/Docs/Assets` and open
`http://localhost:8000/harness/`. Select **Open folder** to replace the bundled
BlankApp examples with a local directory. Documents open read-only, with their
full workspace-relative paths as identities. Folder contents stay in the browser.

The shell in `Assets/harness/app.js` composes trusted JavaScript modules using
the registry in `plugins.js`. A panel supplies an ID, title, icon and
`render(element, context)`. A viewer supplies an ID, `accepts(file)` and
`render(element, file)`, which can be asynchronous. Register specific viewers
before the source fallback. Each file exposes its path, byte size and a lazy
text reader. Workspace files are never imported as plugins.

Run `python Xui/Tests/Player/harness.py` with Python Playwright and its Chromium
browser installed. Set `CHROMIUM` to use a system Chromium executable.
