param([Parameter(Mandatory)][string]$Llama,[Parameter(Mandatory)][string]$Build)
# llama.cpp 1e411d8f5a1e23525fa3265dfb4bd76265465397 (STQ1_0), MinGW x64
$ErrorActionPreference='Stop'
Set-Location (Join-Path $PSScriptRoot '..\..')
$dest='.cache\optional\hy'
New-Item -ItemType Directory -Force $dest | Out-Null
$libs=(Get-ChildItem $Build -Recurse -Filter '*.a' | Where-Object Name -Match '^(lib)?(ggml.*|llama)\.a$').FullName
& g++ -std=c++17 -O2 -static -s "-I$Llama\include" "-I$Llama\ggml\include" tools/native/hy.cpp '-Wl,--start-group' @libs '-Wl,--end-group' -lws2_32 -lbcrypt -o "$dest\worker.exe"
if($LASTEXITCODE){throw 'HY worker build failed'}
Copy-Item "$Llama\LICENSE" "$dest\llama-LICENSE.txt" -Force
