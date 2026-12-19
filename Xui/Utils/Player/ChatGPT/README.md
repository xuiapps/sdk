# Xui Player for ChatGPT

Codex publishes an immutable build, then calls `xui_play(build_id)` to
display it. A self-contained browser bundle includes the app, its .NET
WebAssembly runtime, the Xui version it was built against, and its assets.
Each widget loads its build by hash.

## Publish a self-contained app

Publish your browser project using its usual SDK and build settings. For example:

```sh
dotnet publish Xui/Apps/DemoApp/DemoApp.Browser.csproj -c Release -o artifacts/demo-browser
python Xui/Utils/Player/ChatGPT/publish.py artifacts/demo-browser/wwwroot
```

Set the publisher origin and token as described below. Pass the printed
`{"build_id":"…"}` to `xui_play`. The client uploads a ZIP directly over HTTPS.
Tool arguments contain only the ID. The host serves the original files below
a per-build path; the app must use base-relative URLs (such as
`<base href="./">`). For this format the preview host needs Python,
the ChatGPT app files and a persistent build directory. It does not need
a .NET SDK or a separately installed Xui Player runtime.

The default upload limit is 20 MiB compressed. Set `XUI_BUNDLE_MAX_BYTES`
on both publisher and server for larger builds and configure your reverse
proxy to accept that request size. The server caps each expanded bundle at
256 MiB and 8,192 entries. ZIP creation skips compression sidecars when
their original file exists. Serve only trusted builds at this dedicated
preview origin; all published apps run code on that origin.

## Start the Player

For DLL previews only, build the shared runtime once with the Node.js command below. For self-contained apps, start with the following `cd` command:

```sh
node Xui/Utils/Player/VSCode/build.mjs --skip-examples
cd Xui/Utils/Player/ChatGPT
python -m venv .venv
. .venv/bin/activate
pip install -r requirements.txt
export XUI_PUBLIC_ORIGIN=http://127.0.0.1:8000
export XUI_PUBLISH_TOKEN="$(python -c 'import secrets; print(secrets.token_urlsafe(32))')"
python -m uvicorn app:app --port 8000
```

For ChatGPT, host this service at a dedicated HTTPS origin, set
`XUI_PUBLIC_ORIGIN` to it and preserve the Host header. Register its `/mcp`
URL as a developer-mode app. Reading and playing a published build is public
to anyone with its ID. Give the publishing token to authorized builders through
their environment. Publishing is disabled when the token is unset.
Set `XUI_BUILD_DIR` to a persistent volume to keep past previews across
restarts. When using scene DLLs, keep the shared runtime compatible with previously published DLLs.

## Publish a scene DLL using the shared runtime

Use a compiled .NET scene DLL targeting the hosted Xui Player's API. The public
entry type must be a concrete Xui View or Window. Compile scene-specific
dependencies into the assembly and embed needed resources. The current format
supports one assembly up to 16 MiB including its Base64 envelope. Build
constants belong in the scene project and are applied during compilation.

From the ChatGPT directory, with the same publishing token and origin:

```sh
dotnet build Forklift/Forklift.csproj -c Release
python publish.py Forklift/bin/Release/net10.0/Forklift.dll \
    --entry-type Xui.Apps.DemoApp.Pages.Archery.ForkliftPro --mode desktop
```

Pass the printed JSON object directly as the arguments to `xui_play`. Use
`--mode phone` for the phone emulator. Each widget loads its invocation's build
from the Player origin. The same build is available standalone at
`/scene/?build=<build_id>`. No widget registration or runtime publish is
required for subsequent compatible builds.

## Verify

With the server running, the Forklift sample built, and the token available,
install Playwright and Pillow, run `playwright install chromium`, then
`python smoke.py "$XUI_PUBLIC_ORIGIN"`. The test publishes two scene definitions,
checks tool output and replay IDs, loads the widget in Chromium and measures
forklift movement after holding its pedal. Set `XUI_CAPTURE` for a PNG.

To verify the self-contained DemoApp through the MCP widget, run
`python smoke_bundle.py /path/to/published/wwwroot`. It waits for rendered frames and checks that the browser requested the bundled .NET runtime.
