"""Create a self-contained zip from the release directory. No user settings."""
import sys
import hashlib
import json
import struct
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

folder, output = map(Path, sys.argv[1:3])
with ZipFile(output, "w", ZIP_DEFLATED, compresslevel=3) as archive:
    for name in ("QuickDict.exe", "README.md", "translate.py", "speak.py", "assets", "voice", "translation"):
        src = folder / name
        if not src.exists():
            raise FileNotFoundError(src)
        for item in sorted(src.rglob("*")) if src.is_dir() else [src]:
            if item.is_file() and "__pycache__" not in item.parts and item.suffix not in (".pyc", ".log"):
                archive.write(item, "QuickDict/" + item.relative_to(folder).as_posix())
print(output, output.stat().st_size)

if len(sys.argv) == 4:
    files = []
    with ZipFile(output) as archive, output.open("rb") as stream:
        for item in archive.infolist():
            if item.compress_type != ZIP_DEFLATED:
                raise ValueError(item.filename)
            stream.seek(item.header_offset + 26)
            name, extra = struct.unpack("<HH", stream.read(4))
            with archive.open(item) as source:
                digest = hashlib.file_digest(source, "sha256").hexdigest()
            files.append(dict(path=item.filename[len("QuickDict/"):], size=item.file_size,
                              start=stream.tell()+name+extra, packed=item.compress_size, hash=digest))
        stream.seek(0)
        package = hashlib.file_digest(stream, "sha256").hexdigest()
    manifest = dict(version=sys.argv[3], length=output.stat().st_size, hash=package, files=files)
    output.with_name("manifest.json").write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf8")
