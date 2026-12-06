# Static Xui Playground

This directory packages a browser editor and Xui Player as ordinary static files.
The Docs build publishes it at `playground/`, beside the homepage, articles, and
API reference. GitHub Pages serves the same files as the local Docs server.

Open `/playground/` for the counter, or
`/playground/?demo=canvas/fundamentals/example1` for the original documentation
example. Xui opens first in the Activity Bar, the source opens in the editor, and
the preview starts. Save a source file to compile and replace the preview.

## Build

Use .NET 10 with `wasm-tools` and Node.js 24:

```sh
dotnet run --project Xui/Docs -- serve
```

The Docs builder installs locked npm dependencies, exports the original DemoApp
sources, publishes the interpreter and compiler, then builds this editor with
Vite. It caches the bundle under `artifacts/playground`. Source changes invalidate
`artifacts/playground.sha256`; delete that stamp to force a rebuild. A prose-only
change reuses the bundle. Deployment's `pages <site-directory>` command includes
the same build, so the existing Web workflow uploads everything in one artifact.

To iterate on just the editor:

```sh
cd Xui/Utils/Player/VSCode
npm ci
npm run build
cd ../Playground
npm ci
npm run build
```

Serve `artifacts/playground` with any static HTTP server. The bundle uses relative
URLs, including workers, extension resources, and demo files. Both domain-root
and project-prefixed Pages paths work. No special headers, backend, compiler
service, or Microsoft development editor server is required. Serve over HTTPS
(or localhost) for browser workers and service workers.

## Editor and workspace

The workbench uses the MIT-licensed Code OSS packages maintained by
[CodinGame](https://github.com/CodinGame/monaco-vscode-api). It is not Microsoft's
Visual Studio Code distribution. The build includes component licenses and
`THIRD-PARTY-NOTICES.txt`. The Xui extension runs in a local web worker; compiler
and app runtimes use the same sandboxed Player pipeline as the packaged extension.
The host supplies its same-site asset URL through extension manifest metadata.
This avoids Safari's inconsistent interception of VS Code's synthetic resource
URLs. It is not a workspace setting; packaged extensions keep VS Code's private
webview resource URLs and local resource restrictions.

Each demo has a static file manifest and an in-memory workspace. Saving changes
to the bundled files also stores them in localStorage, scoped to the site path
and demo. Reloading restores those saved files. Clearing site storage restores
the shipped examples. Browser edits never change repository files or upload code.
New files and renames are currently session-only; export your work before leaving
the page. Storage may be unavailable in restricted browsers or when its quota is
full. This is a playground, not repository hosting or a replacement for backups.

The bundled profile provides C# syntax coloring, diagnostics from compilation,
and the Xui preview. It does not include C# language-server IntelliSense, a shell,
MSBuild, NuGet restore, shader generators, account login, or coding-agent plugins.
The GPU triangle therefore has no editor link. See [Player limits](../README.md)
for the supported runtime and compiler surface.

## Verify

```sh
cd Xui/Utils/Player/VSCode
npx playwright install chromium webkit
cd ../../../..
node Xui/Tests/Player/static-playground.mjs
XUI_PLAYER_BROWSER=webkit node Xui/Tests/Player/static-playground.mjs
```

The test uses an ordinary static server with production Chromium timer behavior.
Its WebKit variant disables `OffscreenCanvas` in every page and preview frame to
exercise the HTML canvas fallback required by Windows WebKit, even on macOS.
It checks root and project-prefixed URLs, automatic source/preview selection,
configuration discovery, save/reload, browser persistence, bundled resources,
and rejection of unknown demo IDs. The Web workflow runs this against the actual
Pages artifact before deployment.
