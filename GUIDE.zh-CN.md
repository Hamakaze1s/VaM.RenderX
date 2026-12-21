# RenderX 安装与使用

[English](GUIDE.md) · [反馈模板](.github/ISSUE_TEMPLATE/bug.md) · [依赖及许可](THIRD_PARTY_NOTICES.md)

## 首次安装

从 [发布页](https://github.com/Hamakaze1s/VaM.RenderX/releases) 下载 Windows x64 ZIP 并解压。包内有安装器及组件的 SHA-256 清单。安装器未签名。

建议先用独立 VaM 1.x x64 副本。退出所有 VaM 实例，包括桌面版。保留安装器，安装、启动 VR、升级、恢复和卸载都用它。当前只识别测试过的原版 OpenVR（SHA256 前八位 74EEB0C9）。已有其他 OpenComposite、来历不明的代理或被修改的插件时先用原工具恢复。不要删除不认识的 DLL。

1. 运行 `RenderX.Setup.exe`，点击**选择 VaM.exe**。安装器保留现有兼容 BepInEx 5 x64。缺失时会在确认后安装共享加载器。
2. 可选一套 NR，也可跳过。已有运行库不会重复下载。点击**安装 RenderX**，核对目标目录和组件后确认。安装器会备份并替换该目录的 OpenVR，部署插件。核心装好之后才处理 NR。
3. 用 Quest 3 连接 Virtual Desktop，先关闭 SSW。点击**启动 VR**，等待游戏打开。通过安装器启动才能配置本次进程的专用 OpenXR 层。直接启动 VaM 或通过其他启动器运行不在此流程的验证范围。不要另开 OFXR 托盘。
4. 首次使用 VaM 时，请先完成游戏自身的引导，再打开正常游戏菜单。按 B 或 Y 打开 VaM 菜单，点击右侧 **RenderX**。在“插帧”先试混合模式，再按需测试 DLSS FG。镜头补偿数据中断时可能回退到混合模式。进入“DLSS NR”手动开启神经渲染，先用较低处理分辨率。安装运行库不会自动启用 NR。用“悬浮窗”查看游戏帧率、输出帧率和运行状态。头显刷新率表示显示目标。

## 升级

从 alpha.1 升级到 alpha.2 无需先卸载。保留旧安装器，便于退回旧版。

1. 关闭所有 VaM 窗口和旧安装器。下载 [alpha.2 的 Windows x64 ZIP](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.2)，解压到游戏目录外的新文件夹。
2. 运行新文件夹中的 `RenderX.Setup.exe`，选择上次安装时的 `VaM.exe`。应看到**升级到 v0.1.0-alpha.2**。若只显示**安装 RenderX**，先确认是否选对了游戏副本。
3. 只更新插件时选**跳过，保留现有选择**。已安装的 NR 运行库、配置和共享 BepInEx 会保留。点击**升级到 v0.1.0-alpha.2**并确认。
4. 完成后点击**检查**。以后用新版安装器**启动 VR**。若文件被其他插件修改，先备份并排查冲突，不要手动覆盖 DLL。

**升级被中断**时保留 `RenderX-stage-*`，关闭 VaM，用发生中断的安装器选择同一目录，点击**中断恢复**。恢复后可重试升级。

**升级成功后想退回 alpha.1**，先用 alpha.2 安装器**卸载**，再用 [alpha.1 安装器](https://github.com/Hamakaze1s/VaM.RenderX/releases/tag/v0.1.0-alpha.1) 重装。配置与 NR 文件保留。旧安装器无法直接覆盖新版。

## 桌面模式

要直接进入桌面，请用游戏自带的 `VaM (Desktop Mode).bat`。从 alpha.2 起，双击 `VaM.exe` 时若 OpenXR 找不到头显，Unity 可以回退到桌面。alpha.1 用户遇到 `XR_ERROR_FORM_FACTOR_UNAVAILABLE` 时先用桌面脚本。VR 插帧需要通过安装器启动 VR。

## 显卡与运行库

| 显卡 | 建议 | 验证范围 |
|---|---|---|
| RTX 50 | NVIDIA 310.9.16 | RTX 5070 Ti、Quest 3、VDXR 验证了开发版渲染链路 |
| RTX 40 | ShortFuse | 依据社区资料，未实测 |
| RTX 30 / A3000 Laptop | ShortFuse | A3000 12 GB 独立推理通过，未验证该机 VR |
| RTX 20 | ShortFuse | 社区兼容性资料，未实测 |
| 其他或无法识别 | 跳过 NR | 不保证其他显卡、头显或串流路径兼容 |

安装器只推荐选项，多显卡电脑请核对实际渲染显卡。社区版来自第三方，未签名，仅在信任来源时选择。NR 兼容性不能说明 DLSS FG 是否可用。退出后可再次运行安装器，选择另一套并点击**更新或应用设置**。保留两套后也可在游戏里切换，重启游戏生效。跳过不会移除原有选择。

## 离线安装

网络不通时，先在能访问 GitHub 的设备上下载所需文件，原样传到本机。无需运行第三方安装器。打开 RenderX 安装器，先选 VaM.exe，再选择对应本地文件。

| 组件 | 上游发布页及文件名 | 操作 |
|---|---|---|
| BepInEx | [5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) 的 `BepInEx_win_x64_5.4.23.6.zip` | 缺失时点击**本地 BepInEx** |
| NVIDIA NR | [RTX Remix 1.6.1](https://github.com/NVIDIAGameWorks/rtx-remix/releases/tag/remix-1.6.1) 的 `rtx-remix-for-x64-games-release-remix-1.6.1.zip` | 选 NVIDIA，再点**本地 ZIP / DLL** |
| ShortFuse NR | [社区运行库 310.9.16](https://github.com/janblade/dlssnr-runtimes/releases/tag/310.9.16) 的 `nvngx_dlssnr_310.9.16-shortfuse.zip` | 选 ShortFuse，再点**本地 ZIP / DLL** |

两套 NR 均可直接选对应 ZIP 根目录中的 `nvngx_dlssnr.dll`。不要把整个 Remix 解压到游戏。点击安装或更新，确认后自动处理。也可在 PowerShell 用 `Get-FileHash -Algorithm SHA256 -LiteralPath '文件路径'` 核对。

| File / 文件 | SHA-256 |
|---|---|
| BepInEx ZIP | `6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755` |
| RTX Remix ZIP | `7DD1D44492A609050E44B0E3581CEC31135D1ED88B4A91123B4FAAE91955716A` |
| NVIDIA DLL | `2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F` |
| ShortFuse ZIP | `4D0966C87676312B6468CC513EC7EE28618BE068104FD97AF9FE58CA663A8437` |
| ShortFuse DLL | `CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED` |

### 手动放置 NR

已安装核心时，可在关闭游戏后将核对过的 DLL 分别放到下列路径，均相对于 VaM.exe。遇到同名文件先备份到游戏目录外。不要改游戏或系统目录里的其他 NVIDIA 文件。

- `BepInEx/RenderX.NR/NVIDIA/nvngx_dlssnr.dll`
- `BepInEx/RenderX.NR/ShortFuse/nvngx_dlssnr.dll`

首次只装 ShortFuse 时，在 `BepInEx/RenderX.NR/` 新建名为 `use-shortfuse` 的空文件，无扩展名。移除此标记可切回 NVIDIA。推荐用安装器选择以自动处理标记。通过**导出诊断**检查对应项为 verified。检查只能确认文件，显卡是否支持仍以运行结果为准。

## 排障与卸载

- 网络超时可重试。国内用户可能需要 VPN。第三方发布物可能移动、修改或下架。404、分段下载失败时用上表指定版本离线导入。哈希或签名不匹配时停止使用该文件。可跳过 NR，保留核心功能。缓存位于 `%LOCALAPPDATA%/VaM.RenderX/Downloads`，退出安装器后可以删除其中的下载文件。
- 启动前先退出其他 VaM 实例。NR 置灰时检查运行库、重启状态与游戏内提示。高负载时先关闭 NR 或降低分辨率。曾遇到高负载设备丢失及加载场景偶发崩溃，原因未定。遇到异常停止重试，记录操作和错误码。
- 核心安装中断时按[升级](#升级)中的恢复步骤操作。BepInEx 安装中断时保留 `RenderX-loader.pending`，重试同版本安装。发生文件冲突请先备份并反馈。
- 选择**卸载**恢复原版 OpenVR 并移除受管插件。共享 BepInEx、运行库及配置保留。如需清除个人设置，先备份 `BepInEx/config/local.renderx.cfg`、`BepInEx/config/RenderX` 和 `BepInEx/RenderX.NR`，仅移除确定不需要的 RenderX 文件。
- 关闭 VaM 后点击**导出诊断**，保存为新文件，检查后按反馈模板提交。诊断不自动上传，不包含原始日志。请勿附带游戏文件、场景、转储或私人截图。
