# RenderX 安装与使用

[English](GUIDE.md) · [反馈模板](.github/ISSUE_TEMPLATE/bug.md) · [依赖及许可](THIRD_PARTY_NOTICES.md)

## 准备工作

- Windows x64 电脑，以及 VaM 1.x x64。
- 游戏目录里的 `VaM_Data/Plugins/openvr_api.dll` 须为游戏原版。如果装过 OpenComposite 或其他 OpenVR 替换，先用原来的工具还原。不认识的 DLL 不要随手删除。
- 通过 [Virtual Desktop](https://www.vrdesktop.net/) 连接电脑的 VR 头显。
- 使用 DLSS NR 需要 NVIDIA RTX 显卡，运行库的选择见[显卡与运行库](#显卡与运行库)。
- 第一次使用时，建议先复制一份独立的 VaM 来试，确认没问题再装到常用副本。
## 首次安装

1. 从[发布页](https://github.com/Hamakaze1s/VaM.RenderX/releases)下载最新的 Windows x64 ZIP，解压到游戏目录之外的文件夹，并保留这个文件夹，以后启动、升级和卸载都要用它。安装器未签名，ZIP 内附各文件的 SHA-256 清单。
2. 退出所有 VaM（包括桌面模式），运行 `RenderX.Setup.exe`，点击**选择 VaM.exe**。
   - 如果游戏已有 BepInEx 5 x64，安装器会直接沿用；没有的话，确认后会自动安装。
3. 选择一套 NR 运行库，也可以先跳过，以后随时补装。
4. 点击**安装 RenderX**，核对目录和组件后确认。安装器会备份原版 OpenVR，再换成 RenderX 使用的版本，并安装插件。

## 启动 VR

1. 打开 Virtual Desktop 并连接电脑。建议在 Virtual Desktop 里关闭 SSW（与插帧重复）。
2. 在安装器里点击**启动 VR**。

插帧和 NR 只在通过安装器启动时生效，因为安装器会为这次游戏进程单独加载插帧组件，不影响电脑上的其他游戏。直接双击 `VaM.exe`、使用游戏自带的 bat 或从 Virtual Desktop 的游戏列表启动时，RenderX 的插帧和 NR 都不会工作。不需要另外运行 OFXR 托盘。

想省去每次打开安装器，可以在桌面新建快捷方式，目标填写：

```
"<安装器所在文件夹>\RenderX.Setup.exe" launch "<VaM 所在文件夹>"
```

这种方式启动失败时不会弹出提示。如果点了没有反应，请打开安装器窗口，再点击**启动 VR**查看原因。

## 游戏内设置

第一次进入 VaM 时，先完成游戏自身的引导。之后按 B 或 Y 打开 VaM 菜单，点击右侧的 **RenderX**。

- **插帧**：先用混合插帧，再按需试 DLSS FG。倍数默认 2 倍。游戏帧率达不到头显刷新率的一半时，可以试 3 倍，代价是操作延迟更高。镜头运动补偿数据中断时，会自动退回混合插帧。
- **DLSS NR**：安装运行库后不会自动开启，需要手动打开。建议先用较低的处理分辨率。
- **悬浮窗**：显示游戏帧率、输出帧率和运行状态。其中头显刷新率是显示目标，不是实际帧率。

## 升级

1. 退出 VaM 和旧版安装器。从[发布页](https://github.com/Hamakaze1s/VaM.RenderX/releases)下载新版 ZIP，解压到一个新文件夹。旧版文件夹先留着，方便退回。
2. 运行新版 `RenderX.Setup.exe`，选择原来的 `VaM.exe`。只想更新插件时，NR 选**跳过，保留现有选择**，已有的运行库和设置都会保留。
3. 点击**升级到…**并确认，完成后点击**检查**。之后改用新版安装器启动 VR。

- 如果按钮显示的是**安装 RenderX**而不是**升级到…**，先确认选对了游戏副本。安装器仍不认识已装的版本时，请查看[更新日志](CHANGELOG.zh-CN.md)里该版本的说明，不要手动覆盖 DLL。
- **升级中途被打断**：保留游戏目录里的 `RenderX-stage-*` 文件夹，关闭 VaM，用执行这次升级的安装器选择同一目录，点击**中断恢复**，然后重新升级。
- **退回旧版**：先用当前版本的安装器点击**卸载**，再用旧版安装器重新安装。卸载会保留设置和 NR 运行库。
## 桌面模式

运行游戏自带的 `VaM (Desktop Mode).bat` 可直接进入桌面模式。双击 `VaM.exe` 时，如果找不到可用头显，游戏也可以回退到桌面模式。

桌面模式下，RenderX 会自动停用插帧和 DLSS NR。我们计划在后续版本中适配桌面模式。

## Touch 手柄

使用原版 Touch 绑定时，RenderX 默认沿用 VaM 保存的 Oculus 摇杆偏好。如果按下摇杆只会抓取世界，想改为交换移动轴，首次运行后退出游戏，在 `BepInEx/config/local.renderx.cfg` 的 `[Input]` 下设置 `Thumbstick = SwapAxis`，再启动游戏。也可以选 `GrabWorld`（抓取世界）、`Both`（两者兼用）或 `VaM`（默认，跟随游戏）。任一摇杆长按只切换一次。

兼容项还包括移动偏好、滑块、抓取与扳机互换、组合键切手。快捷传送需要系统把左手菜单键送到游戏。自定义动作清单或 Touch 绑定文件会跳过兼容处理。想保留 VaM 的 OpenVR 操作，可设置 `TouchCompatibility = false` 并重启。

## 显卡与运行库

| 显卡 | 建议 | 验证范围 |
|---|---|---|
| RTX 50 | NVIDIA 310.9.16 | RTX 5070 Ti、Quest 3、VDXR 验证了开发版渲染链路 |
| RTX 40 | ShortFuse | 依据社区资料，未实测 |
| RTX 30 / A3000 Laptop | ShortFuse | A3000 12 GB 独立推理通过，未验证该机 VR |
| RTX 20 | ShortFuse | 社区兼容性资料，未实测 |
| 其他或无法识别 | 跳过 NR | 不保证其他显卡、头显或串流路径兼容 |

目前的测试范围：VaM 1.22，Quest 3 经 Virtual Desktop（VDXR 和 SteamVR OpenXR 两种运行时），RTX 5070 Ti。其他 Virtual Desktop 支持的头显理论上同样可用，但尚未实测。Link、Air Link、Steam Link 等其他串流方式和有线头显不在当前支持范围内。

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
