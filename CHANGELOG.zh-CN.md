# 更新日志

[English](CHANGELOG.md) · [使用指南](GUIDE.zh-CN.md)

## [v0.1.0-alpha.6](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.6) · 2026-12-23

- 修复在 5.4.5 等旧版 BepInEx 5 上，Touch 手柄兼容不生效的问题。表现为即使设置了 `Thumbstick = SwapAxis`，按下摇杆也没有切换。无需更新 BepInEx。
- 支持从 alpha.1、alpha.2、alpha.3 或 alpha.5 原地升级，保留现有配置与 NR 运行库。

## [v0.1.0-alpha.5](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.5) · 2026-12-23

- 混合插帧和 DLSS FG 新增 3 倍插帧。适合头显为 90 或 120 Hz、游戏帧率达不到刷新率一半的情况。4 倍画面尚不稳定，暂不开放。
- 修复同时开启 DLSS NR 和插帧时，人物和皮肤持续闪烁的问题。
- 修复只开 DLSS NR、不开插帧时，只有一只眼有效果且两眼不同步的问题。
- 支持从 alpha.1、alpha.2 或 alpha.3 原地升级，保留现有配置与 NR 运行库。alpha.4 没有公开发布。

## [v0.1.0-alpha.3](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.3) · 2026-12-22

- VR 中 Touch 手柄改为遵循 VaM 自身的手柄设置：摇杆按下的功能（互换移动和转向、抓取世界或两者都要）、禁用自由移动、互换抓取和扳机，以及抓取加扳机切换手。只对默认 Touch 绑定生效，不改动自定义 SteamVR 绑定。如需保持旧行为，在 `BepInEx/config/local.renderx.cfg` 的 `[Input]` 下设置 `TouchCompatibility = false`。
- 摇杆可以滚动菜单和滑块，左手菜单键可用于快速传送，与 VaM 原生 Oculus 模式一致。
- 修复双手手柄都醒着时右摇杆按下无效的问题。
- 修复一只手按键会被另一只手当成松开的问题。这可能导致另一只手抓着的物体掉落，alpha.1 起就存在。
- 手柄休眠后唤醒不再被当成一次松开，休眠的手柄也不再在日志里刷错误。
- 支持从 alpha.1 或 alpha.2 原地升级，保留现有配置与 NR 运行库。
## [v0.1.0-alpha.2](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.2) · 2026-12-21

- 修复未连接头显时双击 `VaM.exe` 可能弹出 OpenComposite 错误并退出的问题。现在游戏可以回退到桌面模式。插帧和 DLSS NR 仍仅用于 VR。
- 通过安装器启动 VR 时，若 OpenVR 初始化失败，安装器会提示检查头显连接和 OpenXR。
- 支持从 alpha.1 原地升级，保留现有配置与 NR 运行库。参见[升级、中断恢复与降级](GUIDE.zh-CN.md#升级)。
- OpenComposite 报错只显示源文件名，移除了本机构建路径。

## [v0.1.0-alpha.1](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.1) · 2026-12-21

首个 Windows x64 预发布版，面向 VaM 1.x 和使用 Virtual Desktop 的 Quest 3 玩家。

- VR 插帧提供 Hybrid 2X 和 DLSS FG，支持相机运动补偿和深度输入。
- 可选 DLSS NR，支持模型 A、B 及 NVIDIA 和 ShortFuse 运行库。
- 新增中英文游戏内菜单、可定制性能悬浮窗，以及支持在线下载和离线导入的安装器。
