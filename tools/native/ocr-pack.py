"""Stage RapidOCR PP-OCRv6 weights and CPU runtime, no Python on target."""
import sys, shutil
from pathlib import Path
packages=Path(sys.argv[1]).resolve()
sys.path.insert(0,str(packages))
import onnxruntime as ort
dst=Path(".cache/optional/ocr")
dst.mkdir(parents=True,exist_ok=True)
for kind in ("det","rec"):
    shutil.copy(packages/"rapidocr"/"models"/f"PP-OCRv6_{kind}_small.onnx",dst/(kind+".onnx"))
for name in ("LICENSE","ThirdPartyNotices.txt","capi/onnxruntime.dll","capi/onnxruntime_providers_shared.dll"):
    shutil.copy(packages/"onnxruntime"/name,dst)
licenses=next(packages.glob("rapidocr-*.dist-info/licenses"))
shutil.copy(licenses/"MODEL_LICENSES.md",dst)
shutil.copy(licenses/"LICENSE",dst/"RapidOCR-LICENSE.txt")
session=ort.InferenceSession(str(dst/"rec.onnx"),providers=["CPUExecutionProvider"])
keys=session.get_modelmeta().custom_metadata_map["character"].splitlines()
assert len(keys)==18708
(dst/"keys.txt").write_bytes(("\n".join(keys)+"\n").encode("utf-8"))
