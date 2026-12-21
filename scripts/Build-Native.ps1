#requires -Version 7.2
param([Parameter(Mandatory)][string]$Fork, [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$Development)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!(Test-Path -LiteralPath (Join-Path $fork 'xrfg\provider_api.hpp'))) { throw "Missing OFXR fork headers: $fork" }
$finder = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$env:PATH = (Split-Path $finder) + ';' + $env:PATH
$vs = & $finder -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Missing MSVC' }
& (Join-Path $vs 'Common7\Tools\Launch-VsDevShell.ps1') -Arch amd64 -HostArch amd64 -SkipAutomaticLocation | Out-Null
$out = $OutputDirectory
$flags = if ($Development) { '/DRENDERX_DEV=1' } else { '/DRENDERX_DEV=0' }
[void][IO.Directory]::CreateDirectory($out)
$obj = Join-Path $out 'obj'
[void][IO.Directory]::CreateDirectory($obj)
$hlsl = Join-Path $root 'src\RenderX.Native\CameraGuides.hlsl'
foreach ($v in @(@('1', 'CameraGuidesMs.h', 'g_camera_guides_ms'), @('0', 'CameraGuidesSs.h', 'g_camera_guides_ss'))) {
    & fxc.exe /nologo /T cs_5_0 /E main /O3 /WX "/DMSAA=$($v[0])" /Fh (Join-Path $obj $v[1]) /Vn $v[2] $hlsl | Out-Null
    if ($LASTEXITCODE) { throw "CameraGuides.hlsl (MSAA=$($v[0])) failed" }
}
Push-Location $out
try {
    & cl.exe /nologo /std:c++20 /EHsc /W4 /WX /O2 /MT /LD /DNOMINMAX $flags /I $fork /I $obj "$root/src/RenderX.Native/Guides.cpp" /Fe:RenderXGuides.dll /link d3d11.lib
    if ($LASTEXITCODE) { throw 'RenderXGuides build failed' }
    Remove-Item -ErrorAction SilentlyContinue Guides.obj, RenderXGuides.exp, RenderXGuides.lib
} finally { Pop-Location }
Get-FileHash (Join-Path $out RenderXGuides.dll)
