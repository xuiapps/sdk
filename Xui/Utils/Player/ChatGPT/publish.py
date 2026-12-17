"""Upload a locally built assembly and print the arguments for xui_play."""
import argparse
import base64
import json
import os
from pathlib import Path
from urllib.parse import urlsplit

import httpx
from builds import Scene, pack


def publish(origin, token, dll, entry_type, mode):
    url = urlsplit(origin)
    if url.scheme != "https" and not (url.scheme == "http" and url.hostname in ("localhost", "127.0.0.1")):
        raise ValueError("Use HTTPS or local loopback HTTP for publication")
    scene = Scene(assembly=base64.b64encode(dll.read_bytes()).decode(), entry_type=entry_type, mode=mode)
    build_id, data = pack(scene)
    response = httpx.put(origin.rstrip("/") + "/builds/" + build_id, content=data,
                         headers={"Authorization": "Bearer " + token, "Content-Type": "application/json"},
                         timeout=90)
    response.raise_for_status()
    return build_id


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dll", type=Path)
    parser.add_argument("--entry-type", required=True)
    parser.add_argument("--mode", choices=["desktop", "phone"], default="desktop")
    parser.add_argument("--origin", default=os.environ.get("XUI_PUBLIC_ORIGIN", "http://127.0.0.1:8000"))
    args = parser.parse_args()
    print(json.dumps({"build_id": publish(args.origin, os.environ["XUI_PUBLISH_TOKEN"], args.dll,
                                          args.entry_type, args.mode)}))
