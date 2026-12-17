"""Upload a locally built assembly and print the arguments for xui_play."""
import argparse
import base64
import json
import os
from pathlib import Path
from urllib.parse import urlsplit

import httpx
from bundles import bundle_directory
from builds import Scene, pack


def publish(origin, token, dll, entry_type=None, mode="desktop"):
    url = urlsplit(origin)
    if url.scheme != "https" and not (url.scheme == "http" and url.hostname in ("localhost", "127.0.0.1")):
        raise ValueError("Use HTTPS or local loopback HTTP for publication")
    if dll.is_dir():
        if entry_type or mode != "desktop":
            raise ValueError("Browser bundles supply their own entry point and layout")
        build_id, data = bundle_directory(dll)
        content_type = "application/zip"
    else:
        if not entry_type:
            raise ValueError("Supply --entry-type for a scene DLL")
        scene = Scene(assembly=base64.b64encode(dll.read_bytes()).decode(), entry_type=entry_type, mode=mode)
        build_id, data = pack(scene)
        content_type = "application/json"
    response = httpx.put(origin.rstrip("/") + "/builds/" + build_id, content=data,
                         headers={"Authorization": "Bearer " + token, "Content-Type": content_type},
                         timeout=90)
    response.raise_for_status()
    return build_id


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("artifact", type=Path)
    parser.add_argument("--entry-type")
    parser.add_argument("--mode", choices=["desktop", "phone"], default="desktop")
    parser.add_argument("--origin", default=os.environ.get("XUI_PUBLIC_ORIGIN", "http://127.0.0.1:8000"))
    args = parser.parse_args()
    print(json.dumps({"build_id": publish(args.origin, os.environ["XUI_PUBLISH_TOKEN"], args.artifact,
                                          args.entry_type, args.mode)}))
