#requires -Version 7.2
# Build only the two RenderX plugins. No downloads, installation or game writes.
param([Parameter(Mandatory)][string]$GameRoot, [Parameter(Mandatory)][string]$OfxrSource)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$fork = (Resolve-Path -LiteralPath $OfxrSource).Path
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts/product'
foreach ($item in 'VaM.exe','BepInEx/core/BepInEx.dll','VaM_Data/Managed/Assembly-CSharp.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $game $item) -PathType Leaf)) { throw "Missing game dependency: $item" }
}
$header = Join-Path $fork 'include/xrfg/provider_api.hpp'
if ((Get-FileHash -LiteralPath $header).Hash -ne '3868E775D7C7B083CB1543C085160EB4C3DD10A7B190A8D3DBBAF59DBA63E13D') { throw 'Expected OFXR f56a5e8 provider header' }
& (Join-Path $PSScriptRoot Build-Managed.ps1) -Dev $game -OutputDirectory $out
& (Join-Path $PSScriptRoot Build-Native.ps1) -Fork (Join-Path $fork include) -OutputDirectory $out
