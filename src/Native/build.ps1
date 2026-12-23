[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\..\tools'))
$ErrorActionPreference = 'Stop'

# Keep both the compiler environment and the generated shader headers local to this build.
$root = $PSScriptRoot
$out = Join-Path $root ('.build-' + [Guid]::NewGuid().ToString('N'))
$saved = @{}
try {
    $vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $vswhere -products '*' -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Visual Studio C++ x64 build tools are required.' }
    $dev = Join-Path $vs 'Common7\Tools\VsDevCmd.bat'
    $variables = & $env:ComSpec /d /c call $dev -no_logo -arch=x64 -host_arch=x64 '>nul' '&&' set
    if ($LASTEXITCODE -ne 0) { throw 'Could not initialize Visual Studio.' }
    foreach ($entry in $variables) {
        if ($entry -match '^([^=]+)=(.*)$') {
            $key = $Matches[1]
            if (!$saved.ContainsKey($key)) { $saved[$key] = [Environment]::GetEnvironmentVariable($key) }
            [Environment]::SetEnvironmentVariable($key, $Matches[2])
        }
    }
    New-Item -Path $out -ItemType Directory | Out-Null
    $shader = Join-Path $root 'Stage.hlsl'
    foreach ($entry in 'MeshVS','LightVS','PenumbraVS','PenumbraPS','SurfacePS','WallPS','GlowVS','GlowPS','ResolveVS','ResolvePS',
                        'BrightPS','HorizontalPS','VerticalPS','FilmPS','KeyMirrorVS','PanelMirrorVS','MirrorPS','PianoPS') {
        $profile = if ($entry.EndsWith('VS')) { 'vs_5_0' } else { 'ps_5_0' }
        $header = Join-Path $out "$entry.h"
        & fxc.exe /nologo /Ges /O3 /WX /T $profile /E $entry /Fh $header /Vn $entry $shader
        if ($LASTEXITCODE -ne 0) { throw "Shader compilation failed for $entry" }
    }
    $source = Join-Path $root 'Stage.cpp'
    & cl.exe /nologo /std:c++17 /O2 /MT /EHsc /utf-8 /W4 /LD /I $out "/Fo$out\Stage.obj" $source /link /NOLOGO /MACHINE:X64 /OPT:REF /OPT:ICF "/OUT:$out\BallStage.dll" "/IMPLIB:$out\BallStage.lib" d3d11.lib d3dcompiler.lib
    if ($LASTEXITCODE -ne 0) { throw 'Native stage compilation failed.' }
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $destination = Join-Path $OutputDirectory 'BallStage.dll'
    Copy-Item -LiteralPath (Join-Path $out 'BallStage.dll') -Destination $destination -Force
}
finally {
    foreach ($entry in $saved.GetEnumerator()) { [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value) }
    if (Test-Path -LiteralPath $out) {
        $resolved = (Resolve-Path -LiteralPath $out).ProviderPath
        if ($resolved -eq $out -and (Split-Path -Parent $resolved) -eq $root) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
