#requires -Version 7.2
# Build the pinned OFXR-Bridge fork (Hamakaze1s/OFXR-Bridge, branch renderx/v1344) into local/tools/ofxr-src-<build>.
# Everything lives under local/ (not tracked). Closed provider DLLs (FSR FG, AFW) and the 32-bit layer come from
# the matching official release package, which must already be extracted to local/tools/ofxr-0.5.1.
# The fork commit and every fetched dependency are pinned; a mismatch stops the build. -OutDir builds next to a
# running copy for hash comparison. build-info.txt in the output records inputs and output hashes.
[CmdletBinding()]
param(
    [string]$Branch = 'renderx/nr-eye-region',
    [string]$Commit = '15dbe8fd3154263042952969214367e33d12a008',   # Post-Tonemap NR fixes for one double-wide image per eye (bridge fences, eye region), provider API V3-V5 (V5: D3D11 guide intake; V4 edits under the settings lock), meter NR state and GPU timing, DLSS FG guide watchdog, on upstream v1344 (ca92dfe)
    [string]$OutDir,
    [switch]$RenderXMenu,
    [switch]$SkipDeps)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = Split-Path $PSScriptRoot
$tools = Join-Path $project 'local\tools'
$src = Join-Path $tools 'src'
$repo = Join-Path $src 'OFXR-Bridge'
$deps = Join-Path $src 'ofxr-deps'
$build = Join-Path $src 'ofxr-build'
$release = Join-Path $tools 'ofxr-0.5.1'
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$cmake = & $vswhere -latest -products '*' -find 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' | Select-Object -First 1
if (!$cmake) { throw 'Visual Studio CMake tools missing' }
$dlssCommit = '374959484e79a640feaba44c93ac8cfb0a03f5b5'   # DLSS SDK 310.9.1, as pinned by OFXR docs/BUILDING.md
# Upstream OFXR does not pin these; versions are the ones the first working build (2026-12-17) used.
$pins = @{
    OpenVR     = @{ Url = 'https://github.com/ValveSoftware/openvr.git'; Tag = 'v2.18.4'; Commit = '89a78f2224fae83a99334ee87609be92daed17f1' }
    Streamline = @{ Url = 'https://github.com/NVIDIA-RTX/Streamline.git'; Tag = 'v2.14.16'; Commit = '625db07d4bca5abc67d781c42af7e7fb0761f1b6' }
    FidelityFX = @{ Url = 'https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK.git'; Tag = 'v1.1.4'; Commit = 'c6efa6bf7f2027b3ec94f28578bb5965eabb9e55' }
}
$vulkanSha256 = '613F9998C3563107CDFB685D13A3F0BA97997DD4C004A66C92FD8397016EB005'   # OpenOVR cff07db libs/vulkan
function Invoke-Checked([string]$File, [string[]]$Arguments) {
    & $File @Arguments
    if ($LASTEXITCODE) { throw "$File failed ($LASTEXITCODE): $($Arguments -join ' ')" }
}
function Assert-Commit([string]$Dir, [string]$Expected) {
    $actual = (& git -C $Dir rev-parse HEAD).Trim()
    if ($actual -ne $Expected) { throw "$Dir is at $actual, expected $Expected" }
}
# Shallow-clone a pinned tag, check its commit and copy one subtree out. A stamp file skips the work next time.
function Sync-Headers([string]$Name, [string]$SubDir, [string]$Target) {
    $pin = $pins[$Name]
    $stamp = Join-Path $Target '.rx-pin'
    if ((Test-Path -LiteralPath $stamp) -and (Get-Content -LiteralPath $stamp -Raw).Trim() -eq $pin.Commit) { return }
    $tmp = Join-Path $deps "$Name-src"
    if (Test-Path -LiteralPath $tmp) { throw "Existing checkout: $tmp" }
    Invoke-Checked git @('clone', '-q', '--depth', '1', '-b', $pin.Tag, $pin.Url, $tmp)
    Assert-Commit $tmp $pin.Commit
    if (Test-Path -LiteralPath $Target) { throw "Unexpected existing headers: $Target" }
    [void][IO.Directory]::CreateDirectory($Target)
    Copy-Item -Recurse (Join-Path $tmp "$SubDir\*") $Target
    Set-Content -LiteralPath $stamp -Value $pin.Commit -NoNewline
    # Retain the pinned source checkout alongside the headers.
}
foreach ($p in @($cmake, (Join-Path $release 'ofxr\PDAFWPlugin.dll'))) { if (!(Test-Path -LiteralPath $p)) { throw "Missing: $p" } }
[void][IO.Directory]::CreateDirectory($src)
if (!(Test-Path -LiteralPath $repo)) { Invoke-Checked git @('clone', '-q', 'https://github.com/Hamakaze1s/OFXR-Bridge.git', $repo) }
if ((& git -C $repo rev-parse HEAD) -ne $Commit) { Invoke-Checked git @('-C', $repo, 'fetch', '-q', 'https://github.com/Hamakaze1s/OFXR-Bridge.git', $Branch) }
if (& git -C $repo status --porcelain --untracked-files=no) { throw "$repo has local changes" }
Invoke-Checked git @('-C', $repo, 'checkout', '-q', $Commit)
Assert-Commit $repo $Commit
if (& git -C $repo status --porcelain --untracked-files=no) { throw "$repo has local changes" }

if (!$SkipDeps) {
    [void][IO.Directory]::CreateDirectory($deps)
    $dlss = Join-Path $deps 'DLSS'
    if (!(Test-Path -LiteralPath $dlss)) {
        Invoke-Checked git @('clone', '-q', '--filter=blob:none', '--no-checkout', 'https://github.com/NVIDIA/DLSS.git', $dlss)
        Invoke-Checked git @('-C', $dlss, 'sparse-checkout', 'set', 'include', 'lib/Windows_x86_64')
    }
    Invoke-Checked git @('-C', $dlss, 'checkout', '-q', $dlssCommit)
    Sync-Headers OpenVR 'headers' (Join-Path $deps 'OpenVR\include')
    Sync-Headers Streamline 'include' (Join-Path $deps 'Streamline')
    $ffxSrc = Join-Path $deps 'FidelityFX-src'
    if (!(Test-Path -LiteralPath $ffxSrc)) { Invoke-Checked git @('clone', '-q', '--depth', '1', '-b', $pins.FidelityFX.Tag, $pins.FidelityFX.Url, $ffxSrc) }
    Assert-Commit $ffxSrc $pins.FidelityFX.Commit
    $ffxSdk = Join-Path $ffxSrc 'sdk'
    # OFXR isolates the FidelityFX symbols; its ffx_private_build.cmake renames the two libraries.
    Invoke-Checked $cmake @('-S', $ffxSdk, '-B', (Join-Path $ffxSdk 'build'), '-G', 'Visual Studio 17 2022', '-A', 'x64',
        '-DFFX_API_BACKEND=DX12_X64', '-DFFX_ALL=OFF', '-DFFX_OF=ON', '-DFFX_AUTO_COMPILE_SHADERS=1',
        "-DCMAKE_PROJECT_INCLUDE=$((Join-Path $repo 'ffx_private_build.cmake') -replace '\\','/')")
    Invoke-Checked $cmake @('--build', (Join-Path $ffxSdk 'build'), '--config', 'Release', '--parallel')
    $ffx = Join-Path $deps 'FidelityFX'
    [void][IO.Directory]::CreateDirectory((Join-Path $ffx 'sdk\bin'))
    [void][IO.Directory]::CreateDirectory((Join-Path $ffx 'ffx-api'))
    Copy-Item -Recurse -Force (Join-Path $ffxSdk 'include') (Join-Path $ffx 'sdk')
    Copy-Item -Recurse -Force (Join-Path $ffxSdk 'bin\ffx_sdk') (Join-Path $ffx 'sdk\bin')
    Copy-Item -Recurse -Force (Join-Path $ffxSrc 'ffx-api\include') (Join-Path $ffx 'ffx-api')
    foreach ($pair in @(@('runtime\fsr-optiscaler', 'ofxr_amd_fidelityfx_framegeneration_dx12.dll'), @('runtime\afw-beta6', 'PDAFWPlugin.dll'))) {
        [void][IO.Directory]::CreateDirectory((Join-Path $deps $pair[0]))
        Copy-Item -Force (Join-Path $release "ofxr\$($pair[1])") (Join-Path $deps $pair[0])
    }
    [void][IO.Directory]::CreateDirectory((Join-Path $deps 'Vulkan'))
    $vk = Join-Path $tools 'src\OpenOVR\libs\vulkan\Lib\vulkan-1.lib'
    if (Test-Path -LiteralPath $vk) { Copy-Item -Force $vk (Join-Path $deps 'Vulkan') }
}
$vkLib = Join-Path $deps 'Vulkan\vulkan-1.lib'
if ((Get-FileHash -LiteralPath $vkLib).Hash -ne $vulkanSha256) { throw "Unexpected $vkLib" }
foreach ($n in 'OpenVR\include', 'Streamline') {
    $stamp = Join-Path $deps "$n\.rx-pin"
    $want = $pins[($n -split '\\')[0]].Commit
    if (!(Test-Path -LiteralPath $stamp) -or (Get-Content -LiteralPath $stamp -Raw).Trim() -ne $want) { throw "$n is not at $want; run without -SkipDeps" }
}

$depRoot = $deps -replace '\\', '/'
Invoke-Checked $cmake @('-S', $repo, '-B', $build, '-G', 'Visual Studio 17 2022', '-A', 'x64', "-DXRFG_DEPENDENCY_ROOT=$depRoot",
    '-DCMAKE_SHARED_LINKER_FLAGS=/PDBALTPATH:%_PDB%', '-DXRFG_TEST_NVIDIA_ROUTE=new', "-DXRFG_AFW_RUNTIME=$depRoot/runtime/afw-beta6/PDAFWPlugin.dll", '-DXRFG_BUILD_TESTS=OFF')
if ($RenderXMenu) {
    $file = Join-Path $repo src/layer/openxr_fps_overlay.cpp
    $original = [IO.File]::ReadAllBytes($file)
    $unit = [Text.Encoding]::UTF8.GetString($original)
    $include = Join-Path $project patches/ofxr/renderx_meter.inl
    $patch = [IO.File]::ReadAllText($include)
    $patch = [regex]::Replace($patch,'[^\x00-\x7F]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
    $unit = $unit.Replace('namespace xrfg {', $patch + "`nnamespace xrfg {")
    $unit = $unit.Replace('    bool place_meter(', "    unsigned rxWidth=1024;`n    bool place_meter(")
    $unit = $unit.Replace('float width=.56F;', 'const auto opt=renderx::get(); float width=.56F*float(rxWidth)/1024.F*(opt.mask?opt.size*.01F:1.F);')
    $unit = $unit.Replace('meter.quad.pose.position={0,-.30F,-1.F};','meter.quad.pose.position={opt.x*.001F,-.30F+opt.y*.001F,-1.F};')
    $unit = $unit.Replace('width*float(meter.rows)/float(kElliottMeterWidth)','width*float(meter.rows)/float(rxWidth)').Replace('int(kElliottMeterWidth),int(meter.rows)','int(rxWidth),int(meter.rows)')
    $unit = $unit.Replace('auto pixels=rasterize_elliott_meter(paint->state,paint->now_ms,paint->bgra,paint->linear,&rows);','unsigned rxWidth=1024; auto pixels=renderx::draw(paint->state,paint->now_ms,paint->bgra,paint->linear,rows,rxWidth);')
    $unit = $unit.Replace('!pixels.empty())impl_->upload_meter(pixels,rows);','!pixels.empty() && impl_->upload_meter(pixels,rows)){impl_->rxWidth=rxWidth; if(renderx::get().mask)++renderx::paints;}')
    if (!$unit.Contains('auto pixels=renderx::draw') -or !$unit.Contains('++renderx::paints')) { throw 'Unexpected OFXR overlay revision' }
    $featureFile = Join-Path $repo src/neural/nr_feature.cpp
    $featureOriginal = [IO.File]::ReadAllBytes($featureFile)
    $nrStatus = Join-Path $project patches/ofxr/renderx_nr_status.inl
    $featureUnit = [Text.Encoding]::UTF8.GetString($featureOriginal) + "`n" + [IO.File]::ReadAllText($nrStatus)
    $hostFile = Join-Path $repo src/neural/nr_host.cpp
    $hostOriginal = [IO.File]::ReadAllBytes($hostFile)
    $runtime = Join-Path $project patches/ofxr/renderx_runtime.inl
    $hostUnit = [Text.Encoding]::UTF8.GetString($hostOriginal)
    $hostUnit = $hostUnit.Replace('std::optional<std::filesystem::path> Util::FindFilePath(', [IO.File]::ReadAllText($runtime) + "`nstd::optional<std::filesystem::path> Util::FindFilePath(")
    $hook = '    if (!strcmp(filename,"nvngx_dlssnr.dll") && !rx_runtime::selected().empty()) return rx_runtime::selected();'
    $hostUnit = $hostUnit.Replace('    auto candidate=directory/filename;', $hook + "`n    auto candidate=directory/filename;")
    if (!$hostUnit.Contains('OFXR_RenderXRuntimeV8') -or !$hostUnit.Contains($hook)) { throw 'NR patch mismatch' }
    try {
        [IO.File]::WriteAllText($featureFile,$featureUnit)
        [IO.File]::WriteAllText($hostFile,$hostUnit)
        [IO.File]::WriteAllText($file,$unit)
        Invoke-Checked $cmake @('--build', $build, '--config', 'Release', '--parallel')
    } finally {
        if ([IO.File]::ReadAllText($featureFile) -ceq $featureUnit) { [IO.File]::WriteAllBytes($featureFile,$featureOriginal) }
        else { Write-Warning 'NR feature source changed, inspect before restoring.' }
        if ([IO.File]::ReadAllText($hostFile) -ceq $hostUnit) { [IO.File]::WriteAllBytes($hostFile,$hostOriginal) }
        else { Write-Warning 'NR host source changed, inspect before restoring.' }
        if ([IO.File]::ReadAllText($file) -ceq $unit) { [IO.File]::WriteAllBytes($file,$original) }
        else { throw 'OFXR source changed during build. Inspect before restoring.' }
    }
} else { Invoke-Checked $cmake @('--build', $build, '--config', 'Release', '--parallel') }

$version = (Select-String -LiteralPath (Join-Path $repo 'CMakeLists.txt') -Pattern 'project\(XRFrameGenerationBridge VERSION 0\.(\d+)\.').Matches[0].Groups[1].Value
$out = if ($OutDir) { [IO.Path]::GetFullPath($OutDir, $project) } else { Join-Path $tools "ofxr-src-$version" }
if (Get-Process OFXRBridgeTray -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$out*" }) { throw "Tray from $out is running; exit it first." }
if (Test-Path -LiteralPath $out) { throw "Choose a new output directory: $out" }
[void][IO.Directory]::CreateDirectory($out)
Copy-Item (Join-Path $build 'Release\OFXRBridgeTray.exe') $out
Copy-Item -Recurse (Join-Path $build 'Release\ofxr') $out
Copy-Item -Recurse (Join-Path $release 'ofxr_x86') $out
Copy-Item (Join-Path $repo 'LICENSE') $out
$nr = Join-Path $release 'ofxr\nvngx_dlssnr.dll'
if (Test-Path -LiteralPath $nr) { Copy-Item $nr (Join-Path $out 'ofxr') }
$info = @("OFXR-Bridge $Commit ($Branch)", "DLSS $dlssCommit")
foreach ($k in 'OpenVR', 'Streamline', 'FidelityFX') { $info += "$k $($pins[$k].Tag) $($pins[$k].Commit)" }
if ($RenderXMenu) { $info += "RenderX V9 $((Get-FileHash $nrStatus).Hash)", "RenderX V8 $((Get-FileHash $runtime).Hash)", "RenderX V7/V10 $((Get-FileHash $include).Hash)" }
$info += "vulkan-1.lib $vulkanSha256", '', 'SHA256:'
$info += Get-ChildItem -LiteralPath $out -Recurse -File | Sort-Object FullName | ForEach-Object {
    "$((Get-FileHash -LiteralPath $_.FullName).Hash)  $([IO.Path]::GetRelativePath($out, $_.FullName) -replace '\\', '/')"
}
Set-Content -LiteralPath (Join-Path $out 'build-info.txt') -Value ($info -join "`n") -NoNewline
Write-Host "Built $out from $Commit"
