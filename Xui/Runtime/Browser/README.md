# .NET browser runtime

The browser host runs shared Xui app code on .NET 10 WebAssembly through the
Blazor WebAssembly SDK. DemoApp includes both the desktop gallery and the mobile
emulator with its full catalogue. The published demo is at
https://xuiapps.com/wasm/.

## Live development

From the repository root with .NET 10, run

```sh
dotnet run dev.cs
```

Open [the phone app](http://localhost:5000/?device=phone&app=1) or use
the root URL for the emulator. For a private workspace preview, bind to
its forwarded port with `dotnet run dev.cs --urls http://0.0.0.0:3000`.
Use a trusted network or authenticated preview because the server has no
sign-in of its own.

The server watches DemoApp and SDK sources under Xui and publishes locally
after edits. It keeps the last successful build in memory during compilation
and on build errors. Wait for `Xui ready` in the terminal. In the installed
app or with `?app=1`, tap **(reload)** when the new build is detected.
The emulator can be refreshed normally. Stop with Ctrl+C.

The dev server packages app binaries, fonts, scripts and demo assets into
`app-assets.zip`. On HTTPS or localhost the service worker checks
`app-assets.json` against the page build, unpacks the first download and
verifies the SHA-256 digest of each file before caching it. Later launches
request only missing or changed assets. Launch scripts, sign-in navigations
and build checks stay on the network. The app falls back to normal file
requests if the pack, storage or raw DEFLATE support is unavailable.
The startup file count includes locally cached files.

## Run and publish

```sh
dotnet workload install wasm-tools
dotnet run --project Xui/Apps/DemoApp/DemoApp.Browser.csproj -c Release
# Compile managed methods to WebAssembly and strip their compiled IL:
dotnet publish Xui/Apps/DemoApp/DemoApp.Browser.csproj -c Release \
  -p:RunAOTCompilation=true -p:WasmStripILAfterAOT=true -o artifacts/demoapp-wasm
python3 -m http.server 5083 --directory artifacts/demoapp-wasm/wwwroot
```

Normal development uses the .NET interpreter/Jiterpreter. AOT is a publish-time
option, still backed by .NET runtime services such as GC, metadata and interop.
Desktop NativeAOT uses a separate compilation pipeline.
The Instruments panel identifies the build mode. `BlankApp.Browser` and `DemoApp.Browser`
use the same host assets and build imports.

The host uses relative URLs and works under `/wasm/` without a server backend.
Serve `.wasm` as `application/wasm` and JavaScript as `text/javascript`. The
trailing slash matters when hosting below a directory. `tools/build-web.ps1`
builds DocFX and the WASM DemoApp and assembles the deployable `_site` directory.

## Install DemoApp

Open the gallery in a browser over HTTPS or localhost. In Safari on iPhone,
choose Share → Add to Home Screen and enable Open as Web App if offered.
In Chrome, use Install app. The installed shortcut runs the mobile shell directly
on the full browser canvas. The manifest requests fullscreen display. The
launch page uses `viewport-fit=cover` and the iOS `black-translucent` status bar
style. The theme color is unset. iOS may still overlay a gradient. To compare status bar behavior on iOS, remove the existing Home
Screen app and install it again from Safari. Xui applies the CSS safe-area
insets once to navigation and exposes them through `ISafeAreaInsets` for
controls over full-screen content. The canvas remains edge to edge.
The startup panel shows
file and font counts plus the current action until the first frame renders.
The page detects standalone mode and iOS home screen launches. The manifest
also passes `?device=phone&app=1` for launchers without standalone detection.
Each workspace preview origin has its own identity. Ordinary phone previews
continue to draw the emulator frame.

The PWA uses the development icon in `Resources/AppIcon/appicon-dev.svg`.
Export it at 180, 192 and 512 pixels to update DemoApp's `wwwroot/icon-*.png`.

The app needs network access and any sign-in required by its host. The service
worker revalidates the launcher and .NET boot configuration on load. Each
build embeds its `build.txt` stamp in the launch page so even a cached page
can recognize a newer deployment. A separate web worker checks it on
launch, every 30 seconds and on resume. A changed stamp reveals a reload
button below the status bar. A failed launch also shows the button and the
startup error, even when the build is current. The Blazor and .NET loaders
use the build stamp in their URLs to avoid stale startup metadata. A blocked
browser UI thread must recover before it can display or handle the button.

Tapping the top-right reload button opens a fresh document URL without
clearing cookies or other site data.

With the browser test dependencies installed, run
`node browser-tests/install.mjs http://127.0.0.1:5083/` against the running
gallery using a recent Chromium with the DevTools PWA commands.

## Homepage and embedding

DemoApp accepts `?device=desktop` or `?device=phone`; the default remains the
phone emulator for existing links. `WindowEmulatorPlatform` supplies desktop
device identity while forwarding rendering, input and GPU services to the browser.
The browser host owns the window frame and resizes it to its available area.

The desktop gallery's `DesktopDemoOptions.ShowMobileEmulator` option controls
the Mobile Emulator menu item and overview card together. Native desktop hosts
include it by default. Browser hosts omit it because the website already offers
a Phone mode; `?device=desktop&emulator=1` opts back in for development.

Add `&embed=1` to hide the standalone host controls and the phone emulator's
settings toolbar. The homepage starts one iframe only after a visitor clicks
Start, replaces it when switching devices, and pauses drawing while offscreen.
The expanded homepage demo fills the browser viewport. Desktop content wraps
down to 600 logical pixels before the iframe scales to fit narrower space.
At that same width, `DesktopDemoShell` switches to an icon-only rail. Mouse hover
animates a fly-out over a dimmed page; leaving it collapses the menu. A touch tap
on an icon opens the menu and selects that page immediately. Tapping the backdrop
or pressing Escape closes it. The compact rail and its fly-out share the same
icon positions and row heights; group headings keep their space and fade with
the labels as the menu expands or collapses. Wider
windows always show the interactive expanded menu at one fixed width. Layout
depends on window width, while hover handling uses the actual pointer type.
Keep `DesktopDemoShell.CompactWidth` and the minimum width in `Docs/Assets/home.js`
in sync.

The same-origin embed protocol uses `postMessage`: the app emits
`xui-demo-ready` after its first rendered frame and `xui-demo-error` on failure.
Its parent sends `{ type: 'xui-demo-visibility', visible: boolean }`. Both sides
check the sender's origin and window. Paused time is excluded from the animation
clock so returning to the preview does not jump an animation forward.

Build and preview the complete site from the repository root:

```sh
pwsh tools/build-web.ps1
python3 -m http.server 5086 --directory _site
```

Use a checkout with full Git history (Nerdbank.GitVersioning reads commit height),
the .NET 10 SDK selected by `global.json`, its `wasm-tools` workload, and PowerShell
7. The build restores the pinned DocFX tool from `.config/dotnet-tools.json`,
regenerates figures and API metadata, and replaces generated site and publish
directories. No pre-existing `_site`, `www/api`, `bin` or `obj` files are required.
The Pages workflow uses this same script; `-SkipDocs` is only an incremental
local shortcut, not the deployment build.

For CSS/HTML-only iteration, `dotnet tool run docfx -- build docfx.json` updates the homepage without
republishing the runtime. After changing the gallery, refresh its two real app
screenshots with `npm run preview:gallery -- http://127.0.0.1:5086` from
`Xui/Runtime/Browser/browser-tests`, then visually review the updated posters in
`Xui/Docs/Assets` before committing them.

## Rendering and interop

Canvas operations are recorded into a reusable numeric command buffer and replayed
in JavaScript once per frame. Strings are deduplicated per frame; font and text
measurements are cached. Span-backed upload views are consumed synchronously and
never retained beyond the interop call. Input crosses as primitive values and
enters Xui's normal window dispatch and mobile emulator routing.

GPU surfaces use WebGL 2 with generated GLSL shaders, retained framebuffer targets,
vertex/uniform buffers and texture uploads. Presentation blits to an offscreen
canvas and composites in Canvas draw order without CPU readback. Explicit GPU
readback remains available. Image uploads and GPU presentation use
`OffscreenCanvas` when available, or a detached HTML canvas otherwise. These
operations run on the window thread and do not require worker canvas support.
The host tries to create a WebGL context and accepts
success; it does not inspect GPU vendor strings or reject browser-selected drivers.
When creation fails, `ICompositionContext.GpuSurface(..., out failure)` reports
`GpuSurfaceFailure.NotSupported` and the cube displays “Not supported on this device”.
Portable SVG/clip fallbacks are distinguished by `PortableFallbackRequired`.

Current limits: a single top-level browser window; no sampled render-target
texture or clamp-to-border sampler support. WebGL context loss reports an error
and requires a reload. Browser composition uses immediate Canvas replay rather
than native DOM layers for every retained group.

## Verification and measurement

```sh
npm ci --prefix Xui/Runtime/Browser/browser-tests
cd Xui/Runtime/Browser/browser-tests
npx playwright install chromium --only-shell
npm test -- /absolute/path/to/published/wwwroot
npm run test:homepage -- /absolute/path/to/_site
npm run perf -- http://127.0.0.1:5083/
```

The smoke test mounts published output at `/wasm/` and checks startup, canvas
navigation, text input, WebGL rendering/resource disposal with both canvas types, and unavailable-WebGL
behavior. `XUI_EXPECT_AOT=1` additionally requires the AOT build label. Screenshots
are written to ignored `browser-tests/artifacts/`. Set
`PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH` to use an installed Chrome executable.

The homepage check verifies lazy loading, desktop navigation and text entry,
phone navigation, device switching, offscreen pausing, responsive sizing and a
failed download followed by a successful retry. The Pages workflow runs both
checks against the published AOT bundle before deployment.

The performance script enables continuous rendering, discards five reporting
windows, then samples five windows without canvas instrumentation. The header
reports browser rAF frequency, actual rendered FPS and CPU time. Results depend
on device, browser, display refresh and page; compare identical workloads after
warmup, and distinguish CPU frame cost from display-limited FPS.
