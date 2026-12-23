# Changelog

[简体中文](CHANGELOG.zh-CN.md) · [User guide](GUIDE.md)

## [v0.1.0-alpha.6](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.6) · 2026-12-23

- Fixed Touch controller support not starting with older BepInEx 5 versions such as 5.4.5. Pressing a thumbstick did nothing there, even with `Thumbstick = SwapAxis`. BepInEx does not need to be updated.
- Upgrade directly from alpha.1, alpha.2, alpha.3 or alpha.5 while keeping settings and NR runtimes.

## [v0.1.0-alpha.5](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.5) · 2026-12-23

- Added 3X frame generation for Hybrid and DLSS FG. It helps when the headset runs at 90 or 120 Hz and the game cannot reach half of that. 4X stays disabled because its picture is not stable yet.
- Fixed flickering skin and characters when DLSS NR and frame generation were on together.
- Fixed DLSS NR without frame generation showing in only one eye, with the two eyes out of step.
- Upgrade directly from alpha.1, alpha.2 or alpha.3 while keeping settings and NR runtimes. There was no public alpha.4.

## [v0.1.0-alpha.3](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.3) · 2026-12-22

- Touch controllers now follow VaM's own controller settings in VR: thumbstick click (swap move and turn, grab world, or both), disable free move, swap grab and trigger, and the grab plus trigger hand toggle. This applies to the default Touch bindings; custom SteamVR bindings are left alone. To keep the previous behavior, set `TouchCompatibility = false` under `[Input]` in `BepInEx/config/local.renderx.cfg`.
- The thumbsticks can now scroll menus and sliders, and the left menu button works as quick teleport, as in VaM's native Oculus mode.
- Fixed the right thumbstick click being ignored while both controllers were awake.
- Fixed a button press on one controller registering as a release on the other. This could drop an object held in the other hand. The issue existed since alpha.1.
- A controller waking from sleep no longer counts as a button release, and a sleeping controller no longer floods the log with errors.
- Upgrade directly from alpha.1 or alpha.2 while keeping settings and NR runtimes.
## [v0.1.0-alpha.2](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.2) · 2026-12-21

- Fixed an OpenComposite error that could close VaM when opening `VaM.exe` without a connected headset. VaM can now fall back to desktop mode. Frame generation and DLSS NR remain VR-only.
- When OpenVR fails to initialize after **Launch VR**, Setup prompts you to check your headset and OpenXR.
- Upgrade directly from alpha.1 while keeping settings and NR runtimes. See [upgrades, recovery and downgrades](GUIDE.md#upgrade).
- Removed local build paths from OpenComposite error messages.

## [v0.1.0-alpha.1](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.1) · 2026-12-21

First Windows x64 prerelease for VaM 1.x and Quest 3 with Virtual Desktop.

- Added Hybrid 2X and DLSS frame generation in VR with camera motion and depth inputs.
- Added optional DLSS NR with presets A and B and a choice of NVIDIA or ShortFuse runtimes.
- Added an English and Chinese in-game menu, a customizable performance overlay and Setup with online downloads and offline import.
