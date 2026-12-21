#requires -Version 7.2
# Local integration candidate only. Includes non-redistribution-cleared dependencies.
param([Parameter(Mandatory)][string]$LayerBuild, [Parameter(Mandatory)][string]$OpenComposite,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$VerifiedBridgeSha256 = 'FA764C81298213943D683F8A78E488BE9248AA0531B621721820619AA6BAC2EE')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'local/setup-test'
[void][IO.Directory]::CreateDirectory($out)
$version = & (Join-Path $PSScriptRoot Write-Version.ps1) -OutputDirectory $out
$source = (Resolve-Path -LiteralPath $LayerBuild).Path
$bridge = (Resolve-Path -LiteralPath $OpenComposite).Path
$tested = 'FA764C81298213943D683F8A78E488BE9248AA0531B621721820619AA6BAC2EE'
if ((Get-FileHash $bridge).Hash -ne $VerifiedBridgeSha256) { throw 'Unexpected OpenComposite build' }
$record = Get-Content (Join-Path $source 'build-info.txt')
$resources = foreach ($name in 'XR_APILAYER_XRFrameBridge_diagnostic.dll','ofxr_bridge.ini','nvngx_dlssg.dll','nvngx.dll_dlssg.dll','nvngx.dll_dlssnr.dll') {
    $path = Join-Path $source "ofxr/$name"
    if ($record -notcontains "$((Get-FileHash $path).Hash)  ofxr/$name") { throw "Build mismatch: $name" }
    "/resource:$path,$name"
}
foreach ($name in 'RenderX.dll','RenderXGuides.dll') {
    $resources += "/resource:$root/artifacts/product/$name,$name"
}
$resources += "/resource:$bridge,openvr_api.dll"
$files = (Get-ChildItem (Join-Path $root 'installer/*.cs')).FullName
if ($VerifiedBridgeSha256 -ne $tested) {
    # Pin one reviewed build in the generated installer, never take a runtime override.
    $original = (Resolve-Path "$root/installer/Installation.cs").Path
    $sourceText = [IO.File]::ReadAllText($original)
    if (!$sourceText.Contains($tested)) { throw 'Bridge pin not found' }
    $generated = Join-Path $out 'Installation.g.cs'
    [IO.File]::WriteAllText($generated,$sourceText.Replace($tested,$VerifiedBridgeSha256.ToUpperInvariant()))
    $files = @($files | Where-Object { $_ -ne $original }) + $generated
}
$setup = Join-Path $out 'RenderX.Setup.exe'
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /platform:x64 /warnaserror+ "/out:$setup" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll @resources $version @files
if ($LASTEXITCODE) { throw 'Setup build failed' }
Get-FileHash $setup
