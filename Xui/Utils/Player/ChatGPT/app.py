"""Xui Player ChatGPT app. Serve using uvicorn app:app from this directory."""
import os
import secrets
from tempfile import NamedTemporaryFile

from builds import BUILD_ID, MAX_PACKAGE, Scene, pack
from html import escape
from pathlib import Path
from urllib.parse import urlsplit

from mcp.server.fastmcp import FastMCP
from mcp.server.transport_security import TransportSecuritySettings
from mcp.types import ToolAnnotations
from pydantic import BaseModel
from starlette.responses import FileResponse, Response
from starlette.staticfiles import StaticFiles

HERE = Path(__file__).resolve().parent
ORIGIN = os.environ.get("XUI_PUBLIC_ORIGIN", "http://127.0.0.1:8000").rstrip("/")
url = urlsplit(ORIGIN)
if (not url.hostname or url.username or url.password or url.path or url.query or url.fragment
        or (url.scheme != "https" and not (url.scheme == "http" and url.hostname in ("localhost", "127.0.0.1")))):
    raise ValueError("XUI_PUBLIC_ORIGIN must be an HTTPS origin or local HTTP loopback origin.")

PLAYER = Path(os.environ.get("XUI_PLAYER_DIR", HERE.parents[3] / "artifacts/player-host/wwwroot"))
STORE = Path(os.environ.get("XUI_BUILD_DIR", HERE / "builds"))
STORE.mkdir(parents=True, exist_ok=True)
if not (PLAYER / "player-assets.json").is_file():
    raise RuntimeError("Publish the Player first (see README.md).")

URI = "ui://xui/player-v2.html"
MIME = "text/html;profile=mcp-app"
server = FastMCP("Xui Player", stateless_http=True, json_response=True,
                 transport_security=TransportSecuritySettings(
                     enable_dns_rebinding_protection=True, allowed_hosts=[url.netloc],
                     allowed_origins=[ORIGIN]))


@server.resource(URI, mime_type=MIME, meta={
    "ui": {"csp": {"frameDomains": [ORIGIN]}},
    "openai/widgetCSP": {"frame_domains": [ORIGIN], "connect_domains": [], "resource_domains": []},
})
def player_widget() -> str:
    """Load the build selected by this tool invocation."""
    return (HERE / "widget.html").read_text().replace("{{ORIGIN}}", escape(ORIGIN))


class Playback(BaseModel):
    build_id: str


@server.tool(meta={"ui": {"resourceUri": URI}, "openai/outputTemplate": URI},
             annotations=ToolAnnotations(readOnlyHint=True, destructiveHint=False, openWorldHint=False))
def xui_play(build_id: str) -> Playback:
    """Play an immutable Xui scene. Pass the build_id printed by publish.py."""
    if not BUILD_ID.fullmatch(build_id) or not (STORE / build_id).is_file():
        raise ValueError("Unknown scene build. Publish the scene DLL first.")
    return Playback(build_id=build_id)


@server.custom_route("/builds/{build_id}", methods=["GET", "PUT"])
async def scene_build(request):
    build_id = request.path_params["build_id"]
    if not BUILD_ID.fullmatch(build_id):
        return Response(status_code=404)
    path = STORE / build_id
    if request.method == "GET":
        if not path.is_file():
            return Response(status_code=404)
        return FileResponse(path, media_type="application/json",
                            headers={"Cache-Control": "public, max-age=31536000, immutable"})
    token = os.environ.get("XUI_PUBLISH_TOKEN")
    header = request.headers.get("authorization", "")
    if not token or not secrets.compare_digest(header.encode(), ("Bearer " + token).encode()):
        return Response(status_code=403)
    body = bytearray()
    async for chunk in request.stream():
        if len(body) + len(chunk) > MAX_PACKAGE:
            return Response(status_code=413)
        body.extend(chunk)
    try:
        digest, data = pack(Scene.model_validate_json(body))
    except ValueError:
        return Response("Invalid scene package", status_code=400)
    if digest != build_id:
        return Response("Build ID does not match package", status_code=400)
    with NamedTemporaryFile(dir=STORE) as temp:
        temp.write(data)
        temp.flush()
        try:
            os.link(temp.name, path)
        except FileExistsError:
            return Response(status_code=204)
    return Response(status_code=201)


app = server.streamable_http_app()
app.mount("/scene", StaticFiles(directory=HERE / "web", html=True))
app.mount("/runtime", StaticFiles(directory=PLAYER))
