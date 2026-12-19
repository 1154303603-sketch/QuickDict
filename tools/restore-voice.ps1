$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
New-Item -ItemType Directory -Force -Path .cache\voice | Out-Null
$archive = '.cache\python.zip'
if (!(Test-Path $archive)) {
    Invoke-WebRequest -UseBasicParsing -Uri 'https://www.python.org/ftp/python/3.15.2/python-3.15.2-embed-amd64.zip' -OutFile $archive
}
if ((Get-FileHash $archive).Hash -ne 'D012F3AA29CF07436DAE8AEA1FEC0FD195C2612A0B059B1F915AE0AFB9AD1F62') {
    throw 'Unexpected Python archive checksum'
}
Expand-Archive -Path $archive -DestinationPath .cache\voice -Force
python -m pip install --only-binary=:all: --python-version 3.15 --platform win_amd64 --implementation cp --abi cp315 --target .cache\voice --no-compile -r tools\requirements.txt
if ($LASTEXITCODE) { throw 'Cannot restore speech dependencies' }
