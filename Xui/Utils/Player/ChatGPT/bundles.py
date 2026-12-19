"""Pack a browser publish and atomically install it at a content-addressed URL."""
import hashlib
import io
import os
import shutil
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, BadZipFile, ZipFile, ZipInfo

MAX_UPLOAD = int(os.environ.get("XUI_BUNDLE_MAX_BYTES", 20 * 1024 * 1024))
MAX_EXPANDED = 256 * 1024 * 1024
MAX_FILES = 8192


def bundle_directory(root):
    if not (root / "index.html").is_file():
        raise ValueError("Select the published directory containing index.html")
    output = io.BytesIO()
    with ZipFile(output, "w") as archive:
        for path in sorted(root.rglob("*")):
            if path.is_symlink():
                raise ValueError(f"Unexpected symlink: {path}")
            if not path.is_file():
                continue
            if path.suffix in (".br", ".gz") and path.with_suffix("").is_file():
                continue  # HTTP compression sidecars duplicate the underlying file.
            entry = ZipInfo(path.relative_to(root).as_posix())
            entry.compress_type = ZIP_DEFLATED
            with path.open("rb") as source, archive.open(entry, "w") as target:
                shutil.copyfileobj(source, target)
    data = output.getvalue()
    if len(data) > MAX_UPLOAD:
        raise ValueError(f"Compressed bundle is {len(data)} bytes; limit is {MAX_UPLOAD}")
    return hashlib.sha256(data).hexdigest(), data


def install(data, destination):
    if destination.is_dir():
        return
    with TemporaryDirectory(dir=destination.parent) as temp:
        staging = Path(temp) / "site"
        staging.mkdir()
        try:
            with ZipFile(io.BytesIO(data)) as archive:
                entries = archive.infolist()
                if len(entries) > MAX_FILES or sum(e.file_size for e in entries) > MAX_EXPANDED:
                    raise ValueError("Expanded bundle exceeds the file or byte limit")
                for e in entries:
                    name = e.filename.rstrip("/")
                    if (not name or "\\" in name or ":" in name or
                            any(p in ("", ".", "..") for p in name.split("/"))):
                        raise ValueError("Invalid bundle path")
                    path = staging / name
                    if e.is_dir():
                        path.mkdir(parents=True, exist_ok=True)
                        continue
                    path.parent.mkdir(parents=True, exist_ok=True)
                    with archive.open(e) as source, path.open("xb") as target:
                        shutil.copyfileobj(source, target)
        except (BadZipFile, RuntimeError, FileExistsError, NotADirectoryError, IsADirectoryError) as error:
            raise ValueError("Invalid browser bundle") from error
        if not (staging / "index.html").is_file():
            raise ValueError("Bundle requires index.html")
        try:
            staging.rename(destination)
        except OSError:
            if not destination.is_dir():
                raise
