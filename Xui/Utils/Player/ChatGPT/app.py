"""Xui Player ChatGPT app. Serve using uvicorn app:app from this directory."""
import os
from html import escape
from pathlib import Path
from urllib.parse import urlsplit

from mcp.server.fastmcp import FastMCP
from mcp.server.transport_security import TransportSecuritySettings
from mcp.types import ToolAnnotations
from starlette.responses import FileResponse
from starlette.staticfiles import StaticFiles

HERE = Path(__file__).resolve().parent
ORIGIN = os.environ.get("XUI_PUBLIC_ORIGIN", "http://127.0.0.1:8000").rstrip("/")
url = urlsplit(ORIGIN)
if (not url.hostname or url.username or url.password or url.path or url.query or url.fragment
        or (url.scheme != "https" and not (url.scheme == "http" and url.hostname in ("localhost", "127.0.0.1")))):
    raise ValueError("XUI_PUBLIC_ORIGIN must be an HTTPS origin or local HTTP loopback origin.")

PLAYER = Path(os.environ.get("XUI_PLAYER_DIR", HERE.parents[3] / "artifacts/player-host/wwwroot"))
ASSEMBLY = HERE / "Forklift/bin/Release/net10.0/Forklift.dll"
if not ASSEMBLY.is_file() or not (PLAYER / "player-assets.json").is_file():
    raise RuntimeError("Build the scene and publish the Player first (see README.md).")

URI = "ui://xui/forklift-v1.html"
MIME = "text/html;profile=mcp-app"
server = FastMCP("Xui Player", stateless_http=True, json_response=True,
                 transport_security=TransportSecuritySettings(
                     enable_dns_rebinding_protection=True, allowed_hosts=[url.netloc],
                     allowed_origins=[ORIGIN]))


@server.resource(URI, mime_type=MIME, meta={
    "ui": {"csp": {"frameDomains": [ORIGIN]}},
    "openai/widgetCSP": {"frame_domains": [ORIGIN], "connect_domains": [], "resource_domains": []},
})
def forklift_widget() -> str:
    """Display the playable scene. Its assets load from the Player origin."""
    return ('<!doctype html><meta name="viewport" content="width=device-width,initial-scale=1">'
            '<style>body{margin:0}iframe{display:block;width:100%;height:clamp(300px,68vw,540px);border:0}</style>'
            f'<iframe title="Forklift Pro" src="{escape(ORIGIN)}/scene/" '
            'allow="fullscreen" sandbox="allow-scripts allow-same-origin"></iframe>')


@server.tool(meta={"ui": {"resourceUri": URI}, "openai/outputTemplate": URI},
             annotations=ToolAnnotations(readOnlyHint=True, destructiveHint=False, openWorldHint=False))
def play_forklift() -> str:
    """Play the Xui Forklift Pro ramp delivery scene with its pedals and lift lever."""
    return "Drive the loaded forklift up the ramp and lower the crate at Receiving."


@server.custom_route("/scene/Forklift.dll", methods=["GET"])
async def scene_assembly(request):
    return FileResponse(ASSEMBLY, media_type="application/octet-stream")


app = server.streamable_http_app()
app.mount("/scene", StaticFiles(directory=HERE / "web", html=True))
app.mount("/runtime", StaticFiles(directory=PLAYER))
