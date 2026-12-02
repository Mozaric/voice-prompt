# Downloads the Whisper large-v3-turbo ggml model to %LOCALAPPDATA%\VoicePrompt\models (idempotent).
$ErrorActionPreference = 'Stop'
$url = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin'
$dir = Join-Path $env:LOCALAPPDATA 'VoicePrompt\models'
$dest = Join-Path $dir 'ggml-large-v3-turbo.bin'
$tmp = "$dest.tmp"

New-Item -ItemType Directory -Force -Path $dir | Out-Null
if ((Test-Path $dest) -and ((Get-Item $dest).Length -gt 1GB)) {
    Write-Host "Model already present: $dest"
    exit 0
}

Write-Host "Downloading model to $dest ..."
if (Test-Path $tmp) { Remove-Item $tmp -Force }
& curl.exe -L --fail --no-progress-meter --retry 5 --retry-delay 5 -o $tmp $url
if ($LASTEXITCODE -ne 0) { throw "Download failed with curl exit code $LASTEXITCODE" }
if ((Get-Item $tmp).Length -le 1GB) { throw "Downloaded file is too small; download is incomplete." }
Move-Item -Force $tmp $dest
Write-Host "Done: $dest"

