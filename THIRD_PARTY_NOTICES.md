# Licensing and dependencies

Original RenderX code is licensed under [GNU GPL version 3 only](LICENSE) (SPDX GPL-3.0-only). Third-party components retain their own terms.

| Component | Version used for integration | Terms and origin |
|---|---|---|
| OpenComposite | cff07db75c4823afe93ed7027b03d5f7bc86f164 | [GPL-3.0-or-later](https://gitlab.com/znixian/OpenOVR/-/tree/cff07db75c4823afe93ed7027b03d5f7bc86f164). Local patches adjust eye bounds, controller input, startup error handling and diagnostic paths. |
| OFXR-Bridge | 15dbe8fd3154263042952969214367e33d12a008 | [GPL-3.0 and upstream notices](https://github.com/Hamakaze1s/OFXR-Bridge/tree/15dbe8fd3154263042952969214367e33d12a008/licenses). The fork fixes DLSS NR on double-wide eye images. RenderX adds meter, multiplier, runtime selection and NR diagnostics. |
| BepInEx | 5.4.21 | [MIT](https://github.com/BepInEx/BepInEx/blob/v5.4.21/LICENSE). Existing installations are preserved. Optional fresh installs download [5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) ([MIT](https://github.com/BepInEx/BepInEx/blob/v5.4.23.6/LICENSE)) and its bundled dependencies from upstream. |

This source snapshot contains no game assets, Unity assemblies, NVIDIA SDK, runtime DLLs or third-party executables. The GPL grant for RenderX does not extend to those components. NVIDIA SDKs have [separate terms](https://github.com/NVIDIA/DLSS/blob/main/LICENSE.txt).
## Windows installer inventory

- OpenComposite eye bounds and controller changes were made on 2026-12-17. The Touch state and inactive skeleton patch was added on 2026-12-21, and per-source digital change tracking on 2026-12-22. The OFXR fork and the RenderX meter, runtime selection and diagnostics extensions were integrated during 2026-12-17 through 2026-12-20. See build instructions in docs/BUILDING.md and the patches directory in the source tree.
- The private OFXR layer uses NVIDIA NGX. The Windows installer contains the release DLSS FG binary from [DLSS 3749594](https://github.com/NVIDIA/DLSS/tree/374959484e79a640feaba44c93ac8cfb0a03f5b5) under its [SDK terms](https://github.com/NVIDIA/DLSS/blob/374959484e79a640feaba44c93ac8cfb0a03f5b5/LICENSE.txt). The two filenames containing `nvngx.dll_` identify OFXR forwarders. The SDK is not covered by the RenderX GPL license.
- Optional NR files are downloaded or supplied separately. [RTX Remix 1.6.1](https://github.com/NVIDIAGameWorks/rtx-remix/releases/tag/remix-1.6.1) is the source of the NVIDIA-signed DLL. [ShortFuse via janblade](https://github.com/janblade/dlssnr-runtimes) is an unofficial, unsigned modification. NVIDIA retains its rights in the original file. Tool licenses do not grant rights to the model. Neither runtime is included in the installer.
- The release ZIP contains upstream license texts in ThirdPartyNotices, the matching source snapshot in source/, and a component manifest. The private OFXR layer links the NVIDIA NGX SDK library at build time. The vendor terms apply to the included NVIDIA components. The installer does not include VaM, BepInEx, scenes, user settings or third-party VaM plugins.
