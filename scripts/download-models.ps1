# Downloads the Whisper large-v3-turbo ggml model and the Silero VAD model to %LOCALAPPDATA%\VoicePrompt\models (idempotent).
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:LOCALAPPDATA 'VoicePrompt\models'
New-Item -ItemType Directory -Force -Path $dir | Out-Null

function Get-Model([string]$url, [string]$fileName, [long]$minBytes) {
    $dest = Join-Path $dir $fileName
    $tmp = "$dest.tmp"
    if ((Test-Path $dest) -and ((Get-Item $dest).Length -gt $minBytes)) {
        Write-Host "Model already present: $dest"
        return
    }

    Write-Host "Downloading model to $dest ..."
    if (Test-Path $tmp) { Remove-Item $tmp -Force }
    & curl.exe -L --fail --no-progress-meter --retry 5 --retry-delay 5 -o $tmp $url
    if ($LASTEXITCODE -ne 0) { throw "Download failed with curl exit code $LASTEXITCODE" }
    if ((Get-Item $tmp).Length -le $minBytes) { throw "Downloaded file is too small; download is incomplete: $fileName" }
    Move-Item -Force $tmp $dest
    Write-Host "Done: $dest"
}

Get-Model 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin' 'ggml-large-v3-turbo.bin' 1GB
Get-Model 'https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin' 'ggml-silero-v6.2.0.bin' 500000
