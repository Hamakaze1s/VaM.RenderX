# Changelog

[简体中文](CHANGELOG.zh-CN.md) · [User guide](GUIDE.md)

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
