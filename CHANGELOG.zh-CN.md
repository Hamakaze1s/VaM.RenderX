# 更新日志

[English](CHANGELOG.md) · [使用指南](GUIDE.zh-CN.md)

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
