# Installing and using RenderX

[简体中文](GUIDE.zh-CN.md) · [Bug report](.github/ISSUE_TEMPLATE/bug.md) · [Licenses](THIRD_PARTY_NOTICES.md)

## First install

Download the Windows x64 ZIP from [Releases](https://github.com/Hamakaze1s/VaM.RenderX/releases) and extract it before opening Setup. The ZIP includes SHA-256 hashes for the installer and its components. The installer is unsigned.

Start with a separate VaM 1.x x64 copy. Exit every VaM process, including desktop instances. Keep the installer for launching VR, upgrading, recovery and removal. This build recognizes the tested stock OpenVR binary (SHA-256 prefix 74EEB0C9). Restore third-party OpenVR replacements or proxy loaders with their original tools before continuing. Keep a backup of any files you changed.

1. Run `RenderX.Setup.exe` and browse to `VaM.exe`. Setup keeps a compatible BepInEx 5 x64 installation. If missing, it offers to install the shared loader.
2. Choose an optional NR runtime or skip it. Click **Install RenderX** and confirm the directory and components. Setup backs up OpenVR, replaces it in this game directory, and installs the plugins before processing NR. Existing models are checked locally.
3. Connect Quest 3 through Virtual Desktop. Start with SSW off. Use **Launch VR** to activate the private OpenXR layer for this process. Direct game launches and other launchers are outside this tested flow. No separate OFXR tray is needed.
4. Complete VaM’s first-run prompts before opening its normal menu. Press B or Y for VaM’s menu. Select **RenderX** on the right. Under **Frames**, try Hybrid first, then DLSS FG. Loss of camera data can switch generation back to Hybrid. Under **DLSS NR**, enable neural rendering manually and start with a low processing resolution. Installing a runtime leaves NR activation under your control. Use **Overlay** to compare game and output FPS. Headset Hz shows the display target.

## Upgrade

1. Close VaM and the old installer. Download the new Windows x64 ZIP from [Releases](https://github.com/Hamakaze1s/VaM.RenderX/releases) and extract it to a new folder outside the game. Keep the old installer in case you want to switch back.
2. Run the new `RenderX.Setup.exe` and select the same `VaM.exe` you used before. To update only RenderX, choose **Skip and keep existing settings**. Your NR runtimes and settings will be preserved.
3. Click **Upgrade to…** and confirm. When Setup finishes, click **Check**. Use the new installer to launch VR from now on.

If you only see **Install RenderX**, check that you selected the right copy of VaM. If Setup cannot recognize your version, check the [changelog](CHANGELOG.md) for version-specific instructions before making any changes.

**Interrupted upgrade** — Keep the `RenderX-stage-*` folder. Close VaM, select the same folder in the installer that ran the upgrade and click **Recover**. You can then retry the upgrade.

**Return to an older version** — Click **Uninstall** in the current installer, then reinstall with the older installer. Uninstalling keeps your settings and NR runtimes.

## Desktop mode

Run `VaM (Desktop Mode).bat` to start directly in desktop mode. If you open `VaM.exe` without an available headset, VaM can also fall back to desktop mode.

RenderX automatically disables frame generation and DLSS NR in desktop mode. We plan to add desktop support in a future release.

## Touch controllers

With the original VaM Touch bindings, RenderX follows VaM's saved Oculus thumbstick preference. If pressing either stick grabs the world and you want to swap movement axes instead, close VaM and edit `BepInEx/config/local.renderx.cfg` after the first run. Under `[Input]`, set `Thumbstick = SwapAxis`. Other values are `GrabWorld`, `Both` and `VaM` (default). Restart VaM. Holding the stick down should switch only once.

The adapter also covers movement preferences, slider input, grab/trigger swap and hand toggling. Quick teleport depends on the left menu button reaching the game. Custom action or Touch binding files skip the adapter. Set `TouchCompatibility = false` and restart to keep VaM's OpenVR controls.

## Hardware and runtime choice

| GPU | Suggested NR runtime | Coverage |
|---|---|---|
| RTX 50 | NVIDIA 310.9.16 | Development rendering tested on RTX 5070 Ti with Quest 3 and VDXR |
| RTX 40 | ShortFuse | Community guidance only |
| RTX 30 / A3000 Laptop | ShortFuse | Standalone inference tested on A3000 12 GB. VR untested on that machine |
| RTX 20 | ShortFuse | Community guidance only |
| Other or unknown | Skip NR | Other GPUs, headsets and streaming paths may vary |

Check the rendering adapter on multi-GPU systems. ShortFuse is an unsigned third-party build. Proceed only if you trust its source. NR compatibility does not establish DLSS FG support. To add or select another runtime, close VaM, choose it and click **Update or apply**. With both installed you can switch from the in-game menu and restart VaM. Skipping preserves your current choice.

## Offline setup

Download the exact files on a device with GitHub access and transfer them intact. Open RenderX Setup, select VaM.exe, then choose the local inputs. No third-party installer is needed.

| Component | Release and filename | In Setup |
|---|---|---|
| BepInEx | [5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) · `BepInEx_win_x64_5.4.23.6.zip` | **Local BepInEx** if missing |
| NVIDIA NR | [RTX Remix 1.6.1](https://github.com/NVIDIAGameWorks/rtx-remix/releases/tag/remix-1.6.1) · `rtx-remix-for-x64-games-release-remix-1.6.1.zip` | NVIDIA → **Local ZIP / DLL** |
| ShortFuse NR | [Community runtimes 310.9.16](https://github.com/janblade/dlssnr-runtimes/releases/tag/310.9.16) · `nvngx_dlssnr_310.9.16-shortfuse.zip` | ShortFuse → **Local ZIP / DLL** |

For either NR package you can also select the matching `nvngx_dlssnr.dll` from the ZIP root. Never extract the entire Remix package into VaM. Click Install or Update and confirm. For an independent check, use PowerShell with `Get-FileHash -Algorithm SHA256 -LiteralPath 'path to file'`.

| File / 文件 | SHA-256 |
|---|---|
| BepInEx ZIP | `6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755` |
| RTX Remix ZIP | `7DD1D44492A609050E44B0E3581CEC31135D1ED88B4A91123B4FAAE91955716A` |
| NVIDIA DLL | `2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F` |
| ShortFuse ZIP | `4D0966C87676312B6468CC513EC7EE28618BE068104FD97AF9FE58CA663A8437` |
| ShortFuse DLL | `CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED` |

### Manual NR placement

With the core installed and VaM closed, put verified DLLs at these paths relative to VaM.exe. Back up any conflicting files outside the game first. Leave other NVIDIA files in the game and system directories alone.

- `BepInEx/RenderX.NR/NVIDIA/nvngx_dlssnr.dll`
- `BepInEx/RenderX.NR/ShortFuse/nvngx_dlssnr.dll`

For a ShortFuse-only install, create an empty file called `use-shortfuse` with no extension under `BepInEx/RenderX.NR/`. Remove that marker to select NVIDIA. Setup handles the marker when you select a runtime. **Diagnostics** should report the relevant file as verified. Hardware support still requires a successful run.

## Troubleshooting and removal

- Retry a timeout. A VPN may be needed in China. Third-party downloads can change or disappear. For a 404 or unavailable range, import the exact offline files above. Reject unexpected hashes or signatures. You can skip NR and keep the core. To reclaim space, close Setup and remove downloaded files under `%LOCALAPPDATA%/VaM.RenderX/Downloads`.
- Exit any other VaM process first. For disabled NR, check your runtime, restart status and in-game message. Under heavy load, disable NR or lower processing resolution. We have seen a device loss under heavy load and intermittent crashes during scene loading. Causes remain under investigation. Stop if failures recur and note the steps and error code.
- For an interrupted core install, follow the recovery steps under [Upgrade](#upgrade). For an interrupted BepInEx install, keep `RenderX-loader.pending` and retry the same version. Back up and report any conflicts.
- **Uninstall** restores stock OpenVR and removes managed plugins. It retains shared BepInEx, NR runtimes and settings. For a full personal reset, back up `BepInEx/config/local.renderx.cfg`, `BepInEx/config/RenderX` and `BepInEx/RenderX.NR` before removing only the RenderX files you no longer need.
- After exiting VaM, use **Diagnostics** to create a new text file. Review it before sharing via the bug template. It contains no raw logs and is never uploaded automatically. Keep game files, private screenshots, crash dumps and scenes out of bug reports.
