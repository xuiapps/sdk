"""The serialized build is the unit of publication and replay."""
import base64
import hashlib
import json
import re
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field

BUILD_ID = re.compile(r"[0-9a-f]{64}")
MAX_PACKAGE = 16 * 1024 * 1024


class Scene(BaseModel):
    model_config = ConfigDict(extra="forbid")
    entry_type: str = Field(min_length=1, max_length=512)
    mode: Literal["phone", "desktop"] = "desktop"
    assembly: str


def pack(scene):
    data = json.dumps(scene.model_dump(), sort_keys=True, separators=(",", ":")).encode()
    if len(data) > MAX_PACKAGE:
        raise ValueError("Scene package exceeds 16 MiB")
    binary = base64.b64decode(scene.assembly, validate=True)
    if not binary.startswith(b"MZ"):
        raise ValueError("Expected a compiled .NET scene DLL")
    return hashlib.sha256(data).hexdigest(), data
