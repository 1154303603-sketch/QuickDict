param([switch]$Test)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force -Path .cache,bin,bin\assets | Out-Null
& "$net\csc.exe" /nologo /out:.cache\icon.exe tools\Icon.cs
if ($LASTEXITCODE) {throw "Icon build failed"}
& .\.cache\icon.exe
if ($LASTEXITCODE) {throw "Icon generation failed"}
Copy-Item assets\* bin\assets -Exclude 'words.qd.gz' -Force
if (!(Test-Path -LiteralPath assets\words.qd)) {
    $source = [IO.File]::OpenRead((Join-Path $PSScriptRoot 'assets\words.qd.gz'))
    try {
        $gzip = [IO.Compression.GZipStream]::new($source, [IO.Compression.CompressionMode]::Decompress)
        try {
            $output = [IO.File]::Create((Join-Path $PSScriptRoot 'bin\assets\words.qd'))
            try { $gzip.CopyTo($output) } finally { $output.Dispose() }
        } finally { $gzip.Dispose() }
    } finally { $source.Dispose() }
}
Copy-Item src\speak.py,src\translate.py,README.md bin -Force
if ((Test-Path .cache\translation\ctranslate2) -and (Test-Path .cache\voice\python.exe)) {
    New-Item -ItemType Directory -Path bin\translation -Force | Out-Null
    Get-ChildItem -LiteralPath .cache\translation | Where-Object { $_.Name -ne 'bin' } |
        Copy-Item -Destination bin\translation -Recurse -Force
} else {Write-Warning 'Offline translation missing. Run tools\restore-voice.ps1 and tools\restore-translation.ps1.'}
if (Test-Path .cache\voice\python.exe) {Copy-Item .cache\voice bin -Recurse -Force}
else {Write-Warning 'Online speech missing. Run tools\restore-voice.ps1 for the full build.'}
$runtime='bin\translation\numpy.libs\msvcp140-a4c2229bdc2a2a630acdc095b4d86008.dll'
if ((Test-Path $runtime) -and (Test-Path bin\voice\python.exe)) {
    if ((Get-FileHash $runtime).Hash -ne 'A4C2229BDC2A2A630ACDC095B4D86008E5C3E3BC7773174354F3DA4F5BEB9CDE') {throw 'Unexpected VC runtime'}
    Copy-Item $runtime bin\voice\msvcp140.dll -Force
}
$flags = @('/nologo','/optimize+','/platform:x64','/codepage:65001',"/lib:$net\WPF",'/r:WindowsBase.dll,UIAutomationClient.dll,UIAutomationTypes.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Speech.dll,System.Security.dll,System.Net.Http.dll,System.Web.Extensions.dll,System.Windows.Forms.dll,System.Drawing.dll,System.IO.Compression.dll,Microsoft.CSharp.dll')
$flags += @("/lib:$env:WINDIR\System32\WinMetadata",'/r:Windows.Data.winmd,Windows.Media.winmd,Windows.Globalization.winmd,Windows.Storage.winmd,Windows.UI.winmd,System.Runtime.InteropServices.WindowsRuntime.dll,Windows.Foundation.winmd,Windows.Graphics.winmd,Windows.System.winmd,System.Runtime.WindowsRuntime.dll,System.Numerics.Vectors.dll,System.Runtime.dll,System.Numerics.dll')
& "$net\csc.exe" @flags /target:winexe /win32icon:assets\QuickDict.ico /win32manifest:app.manifest /out:bin\QuickDict.exe src\*.cs
if ($LASTEXITCODE) {throw "Compilation failed"}
if ($Test) {
    & "$net\csc.exe" @flags /target:exe /main:Tests /out:bin\Tests.exe src\*.cs tests\*.cs
    if ($LASTEXITCODE) {throw "Test compilation failed"}
    & .\bin\Tests.exe
    if ($LASTEXITCODE) {throw "Tests failed"}
}
