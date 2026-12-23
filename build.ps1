# SPDX-License-Identifier: GPL-3.0-only
[CmdletBinding()]
param(
    [string]$FFmpegPath,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'MusicBall targets Windows x64.' }
$project = Join-Path $PSScriptRoot 'src\MusicBall.csproj'
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (-not $FFmpegPath) {
    $FFmpegPath = Join-Path $PSScriptRoot 'tools\ffmpeg.exe'
    if (-not (Test-Path -LiteralPath $FFmpegPath -PathType Leaf)) {
        $FFmpegPath = (Get-Command ffmpeg.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    }
}
if (-not $FFmpegPath -or -not (Test-Path -LiteralPath $FFmpegPath -PathType Leaf)) {
    throw 'Supply a Windows FFmpeg build with libx264 and AAC using -FFmpegPath, tools\ffmpeg.exe or PATH.'
}
$ff = (Resolve-Path -LiteralPath $FFmpegPath).ProviderPath
$encoders = & $ff -hide_banner -encoders | Out-String
if ($LASTEXITCODE -or $encoders -notmatch '\blibx264\b' -or $encoders -notmatch '\baac\b') {
    throw 'The selected FFmpeg must include libx264 and aac encoders.'
}
if (-not (Get-Command dotnet.exe -ErrorAction SilentlyContinue)) { throw 'Install .NET 10 SDK first.' }

# Use a fresh subdirectory so old application files cannot leak into a new build.
$stage = Join-Path $PSScriptRoot ('.publish-' + [guid]::NewGuid().ToString('N'))
try {
    & (Join-Path $PSScriptRoot 'src\Native\build.ps1')
    dotnet restore $project -r win-x64 --locked-mode -p:SelfContained=true
    if ($LASTEXITCODE) { throw 'NuGet restore failed.' }
    dotnet publish $project -c Release -r win-x64 --self-contained true --no-restore "-p:FFmpegPath=$ff" -o $stage
    if ($LASTEXITCODE) { throw 'Publishing MusicBall failed.' }
    $exe = @(Get-ChildItem -LiteralPath $stage -Filter '*.exe' -File)
    if ($exe.Count -ne 1) { throw 'Expected one desktop executable.' }
    foreach ($file in 'tools\ffmpeg.exe','tools\BallStage.dll','tools\notices\Model.txt') {
        if (-not (Test-Path -LiteralPath (Join-Path $stage $file) -PathType Leaf)) { throw "Missing $file" }
    }
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    Copy-Item -LiteralPath $exe[0].FullName -Destination $destination -Force
    Copy-Item -LiteralPath (Join-Path $stage 'tools') -Destination $destination -Recurse -Force
    foreach ($path in 'LICENSE','THIRD_PARTY.md','docs\guide.txt') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $path) -Destination $destination -Force
    }
    Write-Host "Built $destination"
} finally {
    if (Test-Path -LiteralPath $stage) {
        $stageItem = Get-Item -LiteralPath $stage -Force
        if ($stageItem.Parent.FullName -eq $PSScriptRoot -and $stageItem.Name -match '^\.publish-[0-9a-f]{32}$' -and
            -not ($stageItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            Remove-Item -LiteralPath $stageItem.FullName -Recurse -Force
        }
    }
}
