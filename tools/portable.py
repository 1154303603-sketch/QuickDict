"""Create a self-contained zip from the release directory. No user settings."""
import sys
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
