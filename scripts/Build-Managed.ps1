#requires -Version 7.2
param([Parameter(Mandatory)][string]$Dev, [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$Development, [switch]$NrFault)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($NrFault -and !$Development) { throw 'Fault injection requires a development build' }
$project = Split-Path $PSScriptRoot
$managed = Join-Path $dev 'VAM_Data\Managed'
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$csc = & $vswhere -latest -products '*' -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$csc) { throw 'Visual Studio Roslyn compiler missing' }
$out = $OutputDirectory
[void][IO.Directory]::CreateDirectory($out)
$dll = Join-Path $out 'RenderX.dll'
if ($NrFault) {
    $dll = Join-Path $out 'RenderX.NrFault.dll'
    $flags = @('/define:NR_FAULT_TEST')
} else { $flags = @() }
$refs = foreach ($name in 'mscorlib', 'System', 'System.Core', 'UnityEngine', 'UnityEngine.CoreModule', 'UnityEngine.UI', 'UnityEngine.UIModule', 'UnityEngine.VRModule',
    'UnityEngine.TextRenderingModule', 'UnityEngine.PhysicsModule', 'UnityEngine.ScreenCaptureModule', 'UnityEngine.ImageConversionModule', 'SteamVR', 'Assembly-CSharp') {
    '/reference:' + (Join-Path $managed "$name.dll")
}
$refs += '/reference:' + (Join-Path $dev 'BepInEx\core\BepInEx.dll')
$refs += '/reference:' + (Join-Path $dev 'BepInEx\core\0Harmony.dll')
[string[]]$sources = Get-ChildItem -LiteralPath (Join-Path $project 'src\RenderX.Unity') -Filter *.cs |
    Where-Object { $Development -or $_.Name -notmatch '(Test|StandardScene|MenuPreview)\.cs$' } |
    ForEach-Object FullName
$sources += & (Join-Path $PSScriptRoot Write-Version.ps1) -OutputDirectory $out
if ($Development) { $flags += '/define:RENDERX_DEV' }
& $csc /noconfig /nostdlib+ /target:library /nologo /deterministic /optimize+ /warnaserror+ "/out:$dll" @flags @refs @sources
if ($LASTEXITCODE) { throw 'RenderX build failed' }
Get-FileHash -LiteralPath $dll
