# Xui Player for ChatGPT

Codex can publish a scene assembly after each build and call the same read-only
tool, `xui_play(build_id)`, to display it. Each ID identifies the exact DLL,
entry type and device mode. Repeating an upload returns the same ID. Changing
any of those inputs creates a separate preview.

## Start the Player

Build the WebAssembly runtime once from the repository root with .NET 10 and Node.js:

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
restarts. Runtime updates should preserve compatibility with those builds.

## Publish from a coding session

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
