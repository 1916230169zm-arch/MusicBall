# SPDX-License-Identifier: GPL-3.0-only
[CmdletBinding()]
param([string]$AppDirectory = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $AppDirectory).ProviderPath
$app = @(Get-ChildItem -LiteralPath $folder -File -Filter '*.exe')
if ($app.Count -ne 1) { throw 'Pass -AppDirectory with a single MusicBall executable.' }
$exe = $app[0].FullName
$ff = Join-Path $folder 'tools\ffmpeg.exe'
$work = Join-Path $PSScriptRoot ('test-output\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Test output: $work"

function Invoke-MusicBallTest {
    & $exe @args | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "MusicBall failed: $args" }
}
function Assert-MusicBallVideo([string]$Path, [string]$Size) {
    # Require an audio and a video stream, decode both completely.
    $stream = & $ff -nostdin -v error -xerror -i $Path -map 0:v:0 -map 0:a:0 -f null -
    if ($LASTEXITCODE -ne 0) { throw "Decode failed: $Path" }
    $data = & $ff -nostdin -v error -i $Path -frames:v 1 -an -c:v rawvideo -f framecrc - | Out-String
    if ($LASTEXITCODE -or $data -notmatch ('dimensions 0: ' + $Size)) { throw "Wrong video size: $Path" }
}
$score = Join-Path $work 'demo.mid'
Invoke-MusicBallTest --midi --demo $score --mode full
if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($score),0,4) -ne 'MThd') { throw 'Invalid MIDI header.' }
foreach ($name in 'flat0','flat1','flat2','flat3','orbit','duet','glass','neon','piano','chimes') {
    $clip = Join-Path $work "$name.mp4"
    $stage = $name
    $extra = @()
    if ($name.StartsWith('flat')) { $stage = '2d'; $extra = @('--theme',$name.Substring(4)) }
    if ($name -eq 'piano') { $extra = @('--camera','front','--rain','cascade') }
    Invoke-MusicBallTest --render $score $clip --stage $stage --duration 3 --mode full --width 720 --fps 30 @extra
    if ($name -eq 'piano') { Assert-MusicBallVideo $clip '1280x720' }
    else { Assert-MusicBallVideo $clip '720x1280' }
    Write-Host "OK $name"
}
$custom = Join-Path $work 'custom.mp4'
$background = Join-Path $work 'orbit.mp4'
$skin = Join-Path $PSScriptRoot 'src\Art\Nocturne.png'
Invoke-MusicBallTest --render $score $custom --stage glass --duration 3 --mode full --width 1080 --fps 60 --background $background --ball $skin --insert '1 3 5 3' --at 1
Assert-MusicBallVideo $custom '1080x1920'
Write-Host 'OK custom background, single skin, phrase insertion and 1080p export.'
