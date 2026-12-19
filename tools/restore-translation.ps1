$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-Location (Split-Path $PSScriptRoot -Parent)
New-Item -ItemType Directory -Force -Path .cache\translation,.cache\mt | Out-Null
if (!(Test-Path .cache\translation\ctranslate2-4.9.3.dist-info) -or
    !(Test-Path .cache\translation\sentencepiece-0.2.3.dist-info)) {
    python -m pip install --only-binary=:all: --python-version 3.15 --platform win_amd64 --implementation cp --abi cp315 --target .cache\translation --no-compile --require-hashes -r tools\translation-requirements.txt
    if ($LASTEXITCODE) { throw 'Cannot restore translation dependencies' }
}
# Official Argos 1.9 OPUS-MT packages. Keep the authors' credits and license
# notice. Sentence segmentation is local, so Stanza weights aren't needed.
$models = @{
    en_zh = '433E7C4F034D87FBE2353161E05F18646D7999452F801A4E1F0378522B9850AB'
    zh_en = '62E7AF5A3A48B530E47B7B3E5C78C2DE79073ECD815750D2BF3AB35B4A67DA2D'
}
foreach ($direction in $models.Keys) {
    $package = "translate-${direction}-1_9"
    $archive = ".cache\mt\$direction.zip"
    if (!(Test-Path -LiteralPath $archive)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://argos-net.com/v1/$package.argosmodel" -OutFile $archive
    }
    if ((Get-FileHash -LiteralPath $archive).Hash -ne $models[$direction]) { throw "Checksum mismatch: $direction" }
    tar.exe -xf $archive -C .cache\translation "$package/model" "$package/sentencepiece.model" "$package/metadata.json" "$package/README.md"
    if ($LASTEXITCODE) { throw "Cannot unpack $direction" }
}
foreach ($entry in @(
    @('OpenNMT/CTranslate2','v4.9.3','CTranslate2'),
    @('google/sentencepiece','v0.2.3','SentencePiece')
)) {
    $uri="https://raw.githubusercontent.com/$($entry[0])/$($entry[1])/LICENSE"
    $target=".cache\translation\$($entry[2])-LICENSE.txt"
    if (!(Test-Path -LiteralPath $target)) {
        Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $target
    }
}
