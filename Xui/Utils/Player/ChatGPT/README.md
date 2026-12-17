# Xui Player for ChatGPT

The read-only `play_forklift` MCP tool returns a ChatGPT component containing the
real Forklift Pro scene. The scene DLL is built from the DemoApp and managed
Box2D sources. Xui Player loads it in the .NET WebAssembly interpreter and
renders it through the Xui browser backend. This launch path skips source
compilation in the browser.

## Build and run

From the repository root, with the .NET 10 SDK, Node.js and Python 3.11+:

```sh
dotnet build Xui/Utils/Player/ChatGPT/Forklift/Forklift.csproj -c Release
node Xui/Utils/Player/VSCode/build.mjs --skip-examples
cd Xui/Utils/Player/ChatGPT
python -m venv .venv
. .venv/bin/activate
pip install -r requirements.txt
python -m uvicorn app:app --host 127.0.0.1 --port 8000
```

Open `http://127.0.0.1:8000/scene/` for the standalone scene. A client using
Streamable HTTP can initialize at `http://127.0.0.1:8000/mcp`, call
`play_forklift`, and read its declared UI resource. The app serves the scene,
assembly and static runtime on the same origin. Set `XUI_PLAYER_DIR` to use a
different published Player directory. Build the runtime and scene at the same
revision.

## Connect to ChatGPT

Host the service behind HTTPS at a dedicated origin accessible to both ChatGPT
and the user's browser. Set `XUI_PUBLIC_ORIGIN` to that exact origin and
preserve its Host header at the reverse proxy. The component declares only that
origin for its nested game frame. The public demo serves a fixed, bundled scene.

In ChatGPT developer mode, create an app called **Xui Player**, enter
`https://YOUR-HOST/mcp` as its MCP URL, and choose no authentication for a public
demo. Add it to a chat and ask it to play Forklift Pro. Check that the ramp
appears and holding FWD moves the forklift. A local browser smoke test exercises
the component and runtime; a connected ChatGPT session is required to verify
ChatGPT's own frame policies and touch behavior.

To exercise the MCP component and verify that the rendered forklift moves, start
the server and run `python smoke.py` from another terminal after installing
`playwright`, `pillow`, and Playwright's Chromium. Set `XUI_CAPTURE` to a PNG
path to save the first rendered frame.
