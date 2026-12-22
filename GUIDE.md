# Installing and using RenderX

[简体中文](GUIDE.zh-CN.md) · [Bug report](.github/ISSUE_TEMPLATE/bug.md) · [Licenses](THIRD_PARTY_NOTICES.md)

## Before you start

- A Windows x64 PC and VaM 1.x x64.
- The stock `VaM_Data/Plugins/openvr_api.dll` from the game. If you installed OpenComposite or another OpenVR replacement, restore it with its own tool first. Do not delete DLLs you don't recognize.
- A VR headset connected through [Virtual Desktop](https://www.vrdesktop.net/).
- DLSS NR needs an NVIDIA RTX GPU. See [Hardware and runtime choice](#hardware-and-runtime-choice).
- For your first try, consider a separate copy of VaM before installing into the copy you play with.

## First install

1. Download the latest Windows x64 ZIP from [Releases](https://github.com/Hamakaze1s/VaM.RenderX/releases) and extract it to a folder outside the game. Keep that folder: you use it to launch, upgrade and uninstall. The installer is unsigned. The ZIP includes a SHA-256 manifest.
2. Close every VaM process, including desktop mode. Run `RenderX.Setup.exe` and click **Select VaM.exe**.
   - Setup keeps an existing BepInEx 5 x64 installation. If there is none, it installs one after you confirm.
3. Choose an NR runtime, or skip it and add one later.
4. Click **Install RenderX**, check the folder and components, and confirm. Setup backs up the stock OpenVR file, replaces it with the RenderX version and installs the plugins.

## Launching VR

1. Start Virtual Desktop and connect to your PC. Turning off SSW in Virtual Desktop is recommended, since it overlaps with frame generation.
2. Click **Launch VR** in Setup.

Frame generation and NR only work when VaM is launched from Setup. Setup loads the frame generation components for that game process only, so other games are not affected. Opening `VaM.exe` directly, using the game's .bat files or launching from Virtual Desktop's game list starts VaM without them. No separate OFXR tray is needed.

To skip opening Setup each time, create a desktop shortcut with this target:

```
"<Setup folder>\RenderX.Setup.exe" launch "<VaM folder>"
```

The shortcut shows no message if launching fails. If nothing happens, open Setup and click **Launch VR** to see the reason.

## In-game settings

On your first visit, complete VaM's own first-run prompts. Then press B or Y to open VaM's menu and select **RenderX** on the right.

- **Frames**: start with Hybrid, then try DLSS FG. The default multiplier is 2X. If the game cannot reach half of the headset refresh rate, try 3X, at the cost of more input delay. If camera motion data is lost, generation switches back to Hybrid automatically.
- **DLSS NR**: installing a runtime does not turn NR on. Enable it yourself and start with a low processing resolution.
- **Overlay**: shows game FPS, output FPS and status. Headset Hz is the display target, not the measured frame rate.

## Upgrade

1. Close VaM and the old Setup. Download the new ZIP from [Releases](https://github.com/Hamakaze1s/VaM.RenderX/releases) and extract it to a new folder. Keep the old folder in case you want to go back.
2. Run the new `RenderX.Setup.exe` and select the same `VaM.exe`. To update only RenderX, choose **Skip and keep existing settings** for NR. Your runtimes and settings are kept.
3. Click **Upgrade to…** and confirm. When it finishes, click **Check**. Launch VR from the new Setup from now on.

- If the button says **Install RenderX** instead of **Upgrade to…**, check that you selected the right copy of VaM. If Setup still does not recognize the installed version, read that version's notes in the [changelog](CHANGELOG.md) before changing anything. Do not overwrite DLLs by hand.
- **Interrupted upgrade**: keep the `RenderX-stage-*` folder in the game directory. Close VaM, select the same folder in the Setup that ran the upgrade, click **Recover**, then upgrade again.
- **Going back to an older version**: click **Uninstall** in the current Setup, then install with the older Setup. Uninstalling keeps your settings and NR runtimes.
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

Tested so far: VaM 1.22, Quest 3 through Virtual Desktop (VDXR and SteamVR OpenXR runtimes), RTX 5070 Ti. Other headsets supported by Virtual Desktop should work the same way but have not been tested. Other streaming methods such as Link, Air Link and Steam Link, and wired headsets, are not currently supported.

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
