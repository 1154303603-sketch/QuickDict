param([string]$Full="bin",[switch]$ReuseComponents,[switch]$Optional)
Set-Location (Split-Path $PSScriptRoot -Parent)
$ErrorActionPreference='Stop'
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$flags = @('/nologo','/optimize+','/platform:x64','/codepage:65001',"/lib:$net\WPF",'/r:WindowsBase.dll,UIAutomationClient.dll,UIAutomationTypes.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Speech.dll,System.Security.dll,System.Net.Http.dll,System.Web.Extensions.dll,System.Windows.Forms.dll,System.Drawing.dll,System.IO.Compression.dll,Microsoft.CSharp.dll')
$flags += @("/lib:$env:WINDIR\System32\WinMetadata",'/r:Windows.Data.winmd,Windows.Media.winmd,Windows.Globalization.winmd,Windows.Storage.winmd,Windows.UI.winmd,System.Runtime.InteropServices.WindowsRuntime.dll,Windows.Foundation.winmd,Windows.Graphics.winmd,Windows.System.winmd,System.Runtime.WindowsRuntime.dll,System.Numerics.Vectors.dll,System.Runtime.dll,System.Numerics.dll')
& "$net\csc.exe" @flags /target:winexe /win32icon:assets\QuickDict.ico /win32manifest:app.manifest /out:bin\QuickDict.exe src\*.cs
if($LASTEXITCODE){throw 'build'}

Copy-Item README.md,src\speak.py,src\translate.py bin -Force
Add-Type -AssemblyName System.Security
$python=Join-Path $Full 'voice\python.exe'
$version=(Get-Item bin\QuickDict.exe).VersionInfo.ProductVersion
function New-ModuleArchive([string]$phase) {
    & $python -I -B tools\modules.py bin $Full dist $version $phase
    if($LASTEXITCODE){throw "Packaging failed: $phase"}
}
$key=Join-Path $env:LOCALAPPDATA 'QuickDict\release-key.dpapi'
$rsa=[Security.Cryptography.RSACryptoServiceProvider]::new(3072,[Security.Cryptography.CspParameters]::new(24))
$rsa.PersistKeyInCsp=$false
function Write-PackageSignature([string]$prefix) {
    $data=[IO.File]::ReadAllBytes((Resolve-Path "$prefix.json").Path)
    [IO.File]::WriteAllBytes((Join-Path $PWD "$prefix.sig"),$rsa.SignData($data,"SHA256"))
}
try{
    $rsa.ImportCspBlob([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($key),$null,'CurrentUser'))
    if(!(Get-Content -Raw src\UpdateKey.cs).Contains([Convert]::ToBase64String($rsa.ExportCspBlob($false)))){throw 'Signing key mismatch'}
    if($Optional){
        foreach($file in @('msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll')){
            Copy-Item (Join-Path $Full "voice\$file") .cache\optional\ocr -Force
        }
        $atomic=Join-Path $env:WINDIR 'System32\msvcp140_1.dll'
        if((Get-AuthenticodeSignature $atomic).Status -ne 'Valid'){throw 'Invalid VC runtime'}
        Copy-Item $atomic .cache\optional\ocr -Force
        New-ModuleArchive extras
        foreach($kind in @('hy','ocr')){Write-PackageSignature ".cache\packages\$kind"}
        New-ModuleArchive seal-extras
    }
    if(!$ReuseComponents){
        New-ModuleArchive split
        foreach($kind in @('runtime','translation','voice')){Write-PackageSignature ".cache\packages\$kind"}
    }
    New-Item -ItemType Directory -Force bin\assets\stock | Out-Null
    foreach($kind in @('runtime','translation','voice')){
        Copy-Item ".cache\packages\$kind.json",".cache\packages\$kind.sig" bin\assets\stock -Force
    }
    if($ReuseComponents){New-ModuleArchive rebuild}else{New-ModuleArchive core}
    Write-PackageSignature .cache\packages\base
    New-ModuleArchive finish
    Write-PackageSignature dist\manifest
}finally{$rsa.Dispose()}
& "$net\csc.exe" @flags /target:winexe /win32icon:assets\QuickDict.ico /win32manifest:app.manifest /main:QuickDict.Setup "/resource:dist\QuickDict-$version-Windows-x64.zip,Portable" "/out:dist\QuickDict-$version-Setup.exe" src\*.cs installer\Setup.cs
if($LASTEXITCODE){throw 'installer'}
New-ModuleArchive offline
Get-ChildItem dist -Recurse -File|Select-Object Name,Length
