# QuickDict optional components

Build on 64-bit Windows with MinGW-w64, CMake and Ninja. Run from the repository root. All third-party assets go under the ignored .cache directory. No optional binaries, model manifests or runtime scripts belong in the portable ZIP.

## OCR

Install rapidocr 3.10.1 and onnxruntime 1.32.0 with dependencies into .cache/ocr/packages (Python 3.12). Obtain onnxruntime_c_api.h from Microsoft ONNX Runtime v1.22.0, path include/onnxruntime/core/session, in .cache/180. The API 22 interface loads the newer CPU runtime dynamically.

    python tools/native/ocr-pack.py .cache/ocr/packages
    g++ -O2 -static -s -std=c++17 -I.cache/180 tools/native/ocr.cpp -o .cache/optional/ocr/ocr.exe

The process accepts a little-endian width, height and tightly packed BGRA bytes on stdin, and returns UTF-8 on stdout. The runtime does not require Python. Keep the model notices and runtime licenses in the package.

## Optional second offline engine

Use llama.cpp commit 1e411d8f5a1e23525fa3265dfb4bd76265465397 with STQ1_0 support. Use a clean static CPU build directory.

    cmake -G Ninja -S .cache/llama -B .cache/llama-build -DCMAKE_BUILD_TYPE=Release -DLLAMA_BUILD_COMMON=OFF -DLLAMA_BUILD_EXAMPLES=OFF -DLLAMA_BUILD_TESTS=OFF -DLLAMA_BUILD_TOOLS=OFF -DLLAMA_BUILD_SERVER=OFF -DGGML_NATIVE=OFF -DGGML_AVX=OFF -DGGML_AVX2=OFF -DGGML_BMI2=OFF -DGGML_FMA=OFF -DGGML_F16C=OFF -DGGML_OPENMP=OFF -DBUILD_SHARED_LIBS=OFF
    cmake --build .cache/llama-build --target llama
    .\tools\native\build-hy.ps1 .cache/llama .cache/llama-build

Place the [Tencent model license](https://huggingface.co/tencent/Hy-MT1.5-1.8B-1.25bit/blob/main/LICENSE) in .cache/optional/hy/Tencent-LICENSE.txt and the notice required by section 3(d) in Notice.txt. Review the license and territory restrictions before using or distributing the model. The signed runtime manifest contains the pinned download URL, length and SHA-256 for the separate GGUF. For offline import put Hy-MT1.5-1.8B-1.25bit.gguf beside hy.qdpkg. No code executes from the model directory before installation.

## Packaging

Use tools/package-18.ps1 -Optional with the usual signing key and full runtime directory. Distribute ocr.qdpkg and hy.qdpkg in the component repository alongside the three existing packages. The base release only needs the portable ZIP. The regular /full installer includes the three basic components only.

Tests.exe optional checks signed bundles in an isolated directory containing an empty marker file named isolated-test-root. An optional path to the local PNG test fixtures enables OCR regression checks. This command does not start the translation model.
