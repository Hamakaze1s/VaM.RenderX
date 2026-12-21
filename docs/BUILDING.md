# Building the RenderX plugin

Use Windows x64, PowerShell 7.2+, Visual Studio 2022 with C++ desktop tools, Roslyn, .NET Framework reference assemblies, and the Windows SDK with fxc. The scripts locate Visual Studio through vswhere. Use a dedicated PowerShell process for the Visual Studio environment.

1. Supply a local VaM 1.x installation with BepInEx 5 x64. The tested builds are 5.4.21 and 5.4.23.6. The input adapter references SteamVR.dll from VaM and 0Harmony.dll from BepInEx/core.
2. Check out [the matching OFXR fork](https://github.com/Hamakaze1s/OFXR-Bridge/tree/f56a5e8762a491f7c88c3f09ed06a09c6530c986) with LF line endings. The build validates the provider header.
3. Set VAM_ROOT and OFXR_SOURCE to the corresponding local directories. Run from the repository root.

```powershell
pwsh -File ./scripts/Build.ps1 -GameRoot $env:VAM_ROOT -OfxrSource $env:OFXR_SOURCE
```

The outputs are `artifacts/product/RenderX.dll` and `artifacts/product/RenderXGuides.dll`. The build reads the local game assemblies without installing anything. VR rendering also requires compatible patched OpenComposite and OFXR builds. The command above builds the two plugins only. See [dependency notices](../THIRD_PARTY_NOTICES.md).

## Build the installer

The optional local setup harness requires a separate, matching private OFXR build with its hash inventory and the tested OpenComposite rx5 binary. It embeds bridge components and the official NVIDIA FG runtime. The build inputs are obtained separately. See the component notices and the release manifest for the shipped versions.

```powershell
pwsh -File ./scripts/Build-LocalSetup.ps1 -LayerBuild $env:OFXR_BUILD -OpenComposite $env:OPENCOMPOSITE_DLL
```

## Rebuilding the bridge components

Use disposable checkouts under `local/tools` with LF line endings, Git, CMake for Visual Studio 2022, Python and the upstream prerequisites. Keep this tree separate from personal checkouts. Do not copy output over an installed game.

1. Clone [OpenOVR](https://gitlab.com/znixian/OpenOVR) at `cff07db75c4823afe93ed7027b03d5f7bc86f164` under `local/tools/src/OpenOVR`. Run `git submodule update --init --recursive` there. Follow the Windows instructions in its README for the Vulkan 1.1.85.0 mini SDK under `libs/vulkan`. Verify all inputs from trusted sources. The script checks the x64 Vulkan library and applies all four patches in `patches/opencomposite` to the clean checkout.
2. Obtain the [OFXR 0.5.1 v1344 signed ZIP](https://github.com/tig3rmast3r/OFXR-Bridge/releases/tag/v0.5.1), SHA-256 `FEC09E670DCF9DB5DFC1A3456C05859FC02B32577BB0358A01D7AF19183F6358`. Extract into `local/tools/ofxr-0.5.1` so the ofxr and ofxr_x86 folders are directly below it. This supplies extra upstream build inputs. Leave the release pristine. Review the pinned vendor SDK terms before building.
3. Run the following in the RenderX root. The OFXR script uses Git to obtain the fork, DLSS, OpenVR, Streamline and FidelityFX. It temporarily applies the three in-tree extensions during compilation and records the input revisions and output hashes in build-info.txt. Use a new output path on each build. Use -SkipDeps only after preparing the dependency tree.

```powershell
pwsh -File ./scripts/Build-OpenComposite.ps1
pwsh -File ./scripts/Build-Ofxr.ps1 -RenderXMenu -OutDir local/tools/ofxr-renderx
```

4. Review the resulting `local/tools/src/openovr-build/bin/Release/vrclient_x64.dll`. Native rebuilds can differ byte-for-byte. Set OPENCOMPOSITE_DLL to the reviewed path and OFXR_BUILD to the output directory containing build-info.txt. The default installer requires the original tested rx5 hash. For an independently audited rebuild only, pass `-VerifiedBridgeSha256` with its expected 64-digit SHA-256 to Build-LocalSetup.ps1. Setup installs only that exact bridge. It also recognizes managed alpha.1 and alpha.2 installations with their respective published rx2 and rx3 hashes for upgrades and recovery. Uninstall custom builds with the matching installer before switching bridges. This option does not permit replacing an unknown installed OpenVR DLL.

See the [component list](../THIRD_PARTY_NOTICES.md) for the upstream terms and notices. For release builds, match the tested payload hashes listed in the release manifest.
## End-to-end build with a locally rebuilt OpenComposite

After the two bridge builds above, run from the repository root. Set VAM_ROOT to your own VaM folder with BepInEx 5 x64. Use a separate stock-OpenVR VaM copy when running the installer. The x64 Vulkan mini SDK and OFXR release ZIP are build inputs from upstream.

```powershell
$env:OFXR_SOURCE = (Resolve-Path local/tools/src/OFXR-Bridge).Path
pwsh -File ./scripts/Build.ps1 -GameRoot $env:VAM_ROOT -OfxrSource $env:OFXR_SOURCE
$bridge = (Resolve-Path local/tools/src/openovr-build/bin/Release/vrclient_x64.dll).Path
$layer = (Resolve-Path local/tools/ofxr-renderx).Path
$bridgeSha256 = (Get-FileHash -LiteralPath $bridge -Algorithm SHA256).Hash
pwsh -File ./scripts/Build-LocalSetup.ps1 -LayerBuild $layer -OpenComposite $bridge -VerifiedBridgeSha256 $bridgeSha256
```

Run `local/setup-test/RenderX.Setup.exe` and follow the [user guide](../GUIDE.md). Use a new disposable checkout if you need to rerun the OpenComposite build from the beginning. It leaves the patches applied.

## Validation coverage

The installer has passed isolated install, upgrade, interrupted-install recovery, dependency and runtime import, and OpenVR restoration tests. The alpha.2 candidate loaded a real VaM scene on Quest 3 with Virtual Desktop after an in-place upgrade from alpha.1. On the same PC without a headset, launching VaM.exe returned to desktop. Recovery tests covered each managed plugin, the bridge and the install record during the upgrade. The desktop checks on the A3000 test machine cover installation and runtime selection. See the [compatibility notes](../GUIDE.md#hardware-and-runtime-choice) for tested hardware and known issues. Locally rebuilt bridge binaries can differ from those in the VR-tested candidate.
