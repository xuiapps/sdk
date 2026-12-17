"""Xui Player ChatGPT app. Serve using uvicorn app:app from this directory."""
import hashlib
import os
import secrets
from tempfile import NamedTemporaryFile

from html import escape
from pathlib import Path
from urllib.parse import urlsplit

from mcp.server.fastmcp import FastMCP
from mcp.server.transport_security import TransportSecuritySettings
from mcp.types import ToolAnnotations
from pydantic import BaseModel
from starlette.concurrency import run_in_threadpool
from starlette.responses import FileResponse, RedirectResponse, Response
from starlette.staticfiles import StaticFiles

from builds import BUILD_ID, MAX_PACKAGE, Scene, pack
from bundles import MAX_UPLOAD, install

HERE = Path(__file__).resolve().parent
ORIGIN = os.environ.get("XUI_PUBLIC_ORIGIN", "http://127.0.0.1:8000").rstrip("/")
url = urlsplit(ORIGIN)
if (not url.hostname or url.username or url.password or url.path or url.query or url.fragment
        or (url.scheme != "https" and not (url.scheme == "http" and url.hostname in ("localhost", "127.0.0.1")))):
    raise ValueError("XUI_PUBLIC_ORIGIN must be an HTTPS origin or local HTTP loopback origin.")

PLAYER = Path(os.environ.get("XUI_PLAYER_DIR", HERE.parents[3] / "artifacts/player-host/wwwroot"))
STORE = Path(os.environ.get("XUI_BUILD_DIR", HERE / "builds"))
STORE.mkdir(parents=True, exist_ok=True)
BUNDLES = STORE / "sites"
BUNDLES.mkdir(exist_ok=True)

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
    if not BUILD_ID.fullmatch(build_id) or not ((STORE / build_id).is_file() or (BUNDLES / build_id).is_dir()):
        raise ValueError("Unknown scene build. Publish the browser directory or scene DLL first.")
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
    bundle = request.headers.get("content-type", "").split(";")[0] == "application/zip"
    limit = MAX_UPLOAD if bundle else MAX_PACKAGE
    body = bytearray()
    async for chunk in request.stream():
        if len(body) + len(chunk) > limit:
            return Response(status_code=413)
        body.extend(chunk)
    if bundle:
        if hashlib.sha256(body).hexdigest() != build_id:
            return Response("Build ID does not match bundle", status_code=400)
        try:
            await run_in_threadpool(install, body, BUNDLES / build_id)
        except ValueError as error:
            return Response(str(error), status_code=400)
        return Response(status_code=204)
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


@server.custom_route("/scene/", methods=["GET"])
async def launch(request):
    build = request.query_params.get("build", "")
    if BUILD_ID.fullmatch(build) and (BUNDLES / build).is_dir():
        return RedirectResponse(f"/sites/{build}/")
    return FileResponse(HERE / "web/index.html")


@server.custom_route("/sites/{build}/{asset:path}", methods=["GET", "HEAD"])
async def bundle_asset(request):
    build = request.path_params["build"]
    if not BUILD_ID.fullmatch(build) or not (BUNDLES / build).is_dir():
        return Response(status_code=404)
    files = StaticFiles(directory=BUNDLES / build)
    asset = request.path_params["asset"] or "index.html"
    response = await files.get_response(asset, request.scope)
    response.headers["X-Content-Type-Options"] = "nosniff"
    response.headers["Cache-Control"] = "public, max-age=31536000, immutable"
    return response


app = server.streamable_http_app()
app.mount("/scene", StaticFiles(directory=HERE / "web", html=True))
if (PLAYER / "player-assets.json").is_file():
    app.mount("/runtime", StaticFiles(directory=PLAYER))
