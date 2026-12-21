#requires -Version 7.2
# Use a fresh OpenOVR checkout reserved for this build. The patches remain applied.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$repo=Join-Path $root 'local/tools/src/OpenOVR'
$out=Join-Path $root 'local/tools/src/openovr-build'
if ((git -C $repo rev-parse HEAD) -ne 'cff07db75c4823afe93ed7027b03d5f7bc86f164') { throw 'Expected OpenOVR cff07db' }
if ((git -C $repo status --porcelain --untracked-files=no) -or $LASTEXITCODE) { throw 'Use a clean checkout' }
$modules=git -C $repo submodule status
if ($LASTEXITCODE -or $modules.Count -ne 3 -or ($modules -match '^[^ ]')) { throw 'Initialize the pinned submodules first' }
$vk=Join-Path $repo 'libs/vulkan/Lib/vulkan-1.lib'
if ((Get-FileHash $vk).Hash -ne '613F9998C3563107CDFB685D13A3F0BA97997DD4C004A66C92FD8397016EB005') { throw 'Check Vulkan mini SDK' }
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$cmake=& $vswhere -latest -products '*' -find 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' | Select-Object -First 1
if (!$cmake) { throw 'Visual Studio CMake tools missing' }
$patches=foreach ($file in '0001-vam-submit-bounds.patch','0002-digital-action-change-per-sync.patch','0003-desktop-fallback.patch','0004-touch-input.patch','0005-digital-change-per-source.patch') {
    Join-Path $root "patches/opencomposite/$file"
}
# Later patches depend on earlier hunks. Verify the entire series in a temporary index.
$previousIndex=$env:GIT_INDEX_FILE
$tempIndex=Join-Path ([IO.Path]::GetTempPath()) ('renderx-'+[guid]::NewGuid().ToString('N'))
try {
    $env:GIT_INDEX_FILE=$tempIndex
    git -C $repo read-tree HEAD
    if ($LASTEXITCODE) { throw 'Temporary index failed' }
    foreach ($patch in $patches) {
        git -C $repo apply --cached $patch
        if ($LASTEXITCODE) { throw "Patch preflight failed: $patch" }
    }
} finally {
    $env:GIT_INDEX_FILE=$previousIndex
    [IO.File]::Delete($tempIndex)
}
foreach ($patch in $patches) {
    git -C $repo apply $patch
    if ($LASTEXITCODE) { throw "Patch failed: $patch" }
}
& $cmake -S $repo -B $out -G 'Visual Studio 17 2022' -A x64 '-DOC_VERSION=cff07db-renderx-rx5'
if ($LASTEXITCODE) { throw 'Configure failed' }
& $cmake --build $out --config Release --target OCOVR --parallel
if ($LASTEXITCODE) { throw 'Build failed' }
Get-FileHash "$out/bin/Release/vrclient_x64.dll"
