param([string]$Folder="bin",[switch]$Initialize)
$ErrorActionPreference="Stop"
Set-Location (Split-Path $PSScriptRoot -Parent)
Add-Type -AssemblyName System.Security
$keyFile=Join-Path $env:LOCALAPPDATA 'QuickDict\release-key.dpapi'
$pub='src\UpdateKey.cs'
$rsa=[Security.Cryptography.RSACryptoServiceProvider]::new(3072,[Security.Cryptography.CspParameters]::new(24))
$rsa.PersistKeyInCsp=$false
try {
    if($Initialize) {
        if((Test-Path $pub) -or (Test-Path $keyFile)){throw "Signing identity already exists"}
        [IO.Directory]::CreateDirectory((Split-Path $keyFile)) | Out-Null
        [IO.File]::WriteAllBytes($keyFile,[Security.Cryptography.ProtectedData]::Protect($rsa.ExportCspBlob($true),$null,'CurrentUser'))
        $public=[Convert]::ToBase64String($rsa.ExportCspBlob($false))
        Set-Content -Encoding ASCII $pub ('namespace QuickDict { static class UpdateKey { internal const string Public = "'+$public+'"; } }')
        return
    }
    $rsa.ImportCspBlob([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyFile),$null,'CurrentUser'))
    if(!(Get-Content -Raw $pub).Contains([Convert]::ToBase64String($rsa.ExportCspBlob($false)))){throw 'Signing key mismatch'}
    $folderPath=(Resolve-Path $Folder).Path
    $v=(Get-Item "$folderPath\QuickDict.exe").VersionInfo.ProductVersion
    if($v -cnotmatch '^[0-9]+(\.[0-9]+){1,3}(-fix[1-9][0-9]*)?$'){throw 'Invalid version'}
    $dest=Join-Path $PWD ".cache\release-$v"
    New-Item -ItemType Directory -Force $dest | Out-Null
    & "$folderPath\voice\python.exe" -I -B tools\portable.py $folderPath "$dest\QuickDict-$v-Windows-x64.zip" $v
    if($LASTEXITCODE){throw 'Packaging failed'}
    $data=[IO.File]::ReadAllBytes("$dest\manifest.json")
    [IO.File]::WriteAllBytes("$dest\manifest.sig",$rsa.SignData($data,'SHA256'))
    Write-Output $dest
} finally { $rsa.Dispose() }
