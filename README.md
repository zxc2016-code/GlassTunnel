# GlassTunnel

> 一个用 AI 辅助开发、致敬 MSI Afterburner 思路的开源只读 Windows 游戏工具箱。
> **只读 Windows 游戏工具箱**：液态玻璃硬件监控 HUD、Minecraft 工具箱、局域网组网、下载器、插件系统。
> A read-only Windows game toolbox — hardware HUD, Minecraft tools, LAN tunneling, downloader and plugins.

![总览](docs/images/overview.jpg)

> **只读声明**：本项目不包含、也不会加入超频、电压修改、功耗墙、风扇强制调速等硬件写入功能。
> 所有监控调用 NVML / LibreHardwareMonitor / Win32 / ETW 的**读取**接口；不做游戏作弊、内存修改、网络攻击或破解。

## 下载

| 渠道 | 链接 |
|---|---|
| GitHub Release | <https://github.com/zxc2016-code/GlassTunnel/releases> |
| 蓝奏云 | <https://wwaxy.lanzoum.com/idv1S4jk2nsh>（密码 `da47`） |
| 宣传片（B 站） | <https://www.bilibili.com/video/BV16LCkz5ETr> |

- **框架依赖包**：约 7.5 MB，解压后运行 `GlassTunnel.exe`，需要 **.NET 10 Desktop Runtime**。
- **自包含便携包**：约 69 MB，`-portable.zip`，免装 .NET 运行时。
- 标准权限即可启动；CPU 温度 / ETW 帧率需要管理员，可在“设置 → 语言与权限”里一键“以管理员重启”。

---

## 这是什么

GlassTunnel（前身 Glass Monitor）是一个面向玩家的 Windows 桌面工具箱：

- **看得到**：CPU / GPU / 内存 / 显存 / 帧率 / 网络 / 游戏时长，实时 HUD 叠在游戏画面上；
- **管得住**：每项 HUD 可独立开关、独立定位、独立配色，支持整块/分项两种布局；
- **联得动**：内置局域网组网（应用层星型隧道），把异地朋友拉进同一个虚拟内网；
- **用得顺**：MC 工具箱、内置下载器、插件中心、托盘/热键、稳定性自测。

界面使用 **桌面采样 + 高斯模糊** 实现真实液态玻璃：截取窗口背后的桌面并模糊，移动/缩放窗口后自动刷新。Windows 11 26200 已禁用 WPF 分层窗口的 DWM Acrylic，因此不依赖系统 Acrylic。HUD 为普通置顶透明窗，不注入、不 Hook。

## 功能一览

### 硬件监控 HUD
- CPU 使用率/温度、GPU 使用率/温度、显存、内存、风扇（依赖 LibreHardwareMonitor / NVML）。
- 帧率、帧时间、平均帧、最低帧、1% Low、0.1% Low（ETW Present，实验性）。
- 网络延迟/丢包/上下行、磁盘占用/读写、电池、主音量、Java 进程内存、MC 服务器延迟。
- 逐项开关/标签/字号/字体/颜色/告警色/透明度/单位；排序、分组、折叠、左中右对齐。
- `Block` 整块面板与 `Free` 分项独立定位；单项拖动、边缘/项目吸附、锁定、一键重置。
- 液态玻璃：玻璃强度、背景模式（磨砂/纯色/无背景/描边文字）、外光晕、微光/流动光泽、文字描边。
- **所有管理窗口统一液态玻璃**：设置、MC 工具箱、组网隧道、插件、下载器、自测、其他游戏、图表、日志、工具直达、AI 助手（HUD 覆盖层本身保持透明）。
- 5 套配色方案（深玻璃/浅玻璃/冷蓝/暖白/暗黑）一键套用；整体缩放。
- 多显示器选择、DIP 坐标、PerMonitorV2。

### 按键 HUD
- W/A/S/D、Space、Shift、Ctrl、Alt、Tab、E、R、鼠标左右键、滚轮。
- 独立开关；自定义按键列表、大小、颜色、按下高亮、冷却淡出。
- 采集方式：`GetAsyncKeyState` 轮询 + 官方 Raw Input（滚轮），**无全局 Hook**。

### 预设与游戏识别
- 3 套内置预设：Minecraft / 3A 通用 / 竞技 FPS。
- 新建/复制/删除/导入/导出 JSON；进程绑定；识别到游戏自动切换、退出回默认。
- 游戏识别库总开关、自动切换开关；`java.exe` 仅在窗口标题含 Minecraft 时识别，避免误判。

### Minecraft 工具箱
- 快捷目录：存档 / Mods / 资源包 / 光影 / 日志 / 崩溃报告 / 根目录（Java `.minecraft` 与基岩 `com.mojang`）。
- 崩溃报告 / `latest.log` 异常提取；快捷启动配置；Java 内存/可用内存；MC 独立时长。
- 录播干净模式（关闭告警闪烁）。
- 说明：TPS / 实体 / 区块 / 坐标需要 Mod API 或屏幕 OCR，当前不实现。

### GlassTunnel 局域网组网（应用层）
- 服务端模式：TCP 监听、连接密钥校验、分配虚拟 IP `10.8.0.x`、节点列表。
- 客户端模式：输入地址/端口/密钥接入，掉线自动重连（可配次数）。
- 节点消息、Ping 延迟、踢人；可选 AES-CBC 加密；带宽限速字段。
- 边界：这是**应用层星型转发**，不是内核级 TUN/TAP 虚拟网卡；是否可用取决于游戏是否支持手动填写联机地址/端口。仅限合法游戏联机。

### 下载器 / 插件 / 自测 / 托盘
- 下载器：4 分片并发、断点续传、队列、SHA256 校验、游戏运行时自动限速、完成弹窗。
- 插件：`.gtoolplugin`（JSON）配置化插件，导入/导出/启停/卸载/一键暂停/示例模板；**不执行任意脚本**，天然隔离。
- 稳定性自测：1/3/5 分钟高频刷新，采样工作集与 GC，输出内存增长报告；只测软件自身。
- 托盘：显示/隐藏 HUD、设置、下载器、MC 工具箱、组网、插件、自测、重置 HUD、开关动画/光泽/热键、完全退出。
- 关闭窗口隐藏到托盘；后台自动降采样；全局热键（官方 `RegisterHotKey`）。
- 自动更新：GitHub Releases 检查、SHA256 校验、退出后解压覆盖并重启；可在设置里关闭启动检查。
- 代码签名：`sign.ps1` + CI 可选步骤已就绪；证书需自行申请，详见 [SIGNING](docs/SIGNING.md)。
- AI 助手：OpenAI 兼容接口、可选屏幕截图、逐条确认的桌面操作；Key 用 DPAPI 本机加密，详见 [AI-ASSISTANT](docs/AI-ASSISTANT.md)。

## 截图

| | |
|---|---|
| ![HUD](docs/images/hud.png) | ![Minecraft](docs/images/mc-toolbox.png) |
| 液态玻璃 HUD（逐项独立定位） | Minecraft 工具箱 |
| ![设置](docs/images/settings.png) | ![组网](docs/images/glass-tunnel.png) |
| 样式配色 / 布局编辑 | GlassTunnel 组网隧道 |

## 技术栈

- **.NET 10** / **WPF** / C# 14，x64。
- **NVIDIA NVML**（官方公开 C API）、**LibreHardwareMonitorLib 0.9.6**、**Windows ETW**（TraceEvent 4.0.2）、Win32（`GlobalMemoryStatusEx`、`GetSystemTimes`、DWM、Raw Input）。
- 无 WebView、无 Electron、无后台服务；WPF 自绘 HUD 与图表。
- 配置为本地 JSON；无账号、无遥测、无云同步。

## 目录结构

```text
src/
  GlassTunnel.Core/          # 指标、Provider、监控、配置、网络、插件模型
  GlassTunnel.Providers/     # NVML / LHM / ETW
  GlassTunnel.App/           # WPF 界面、HUD、托盘、设置
tools/
  GlassTunnel.Probe/         # 控制台探针：读取/自检/ETW/隧道
docs/                         # 架构、兼容性、测试、Phase 记录
```

## 构建与运行

要求：Windows 10/11 x64、[.NET 10 SDK](https://dotnet.microsoft.com/download)。

```powershell
dotnet restore
dotnet build GlassTunnel.sln -c Release
dotnet run --project src/GlassTunnel.App
```

发布便携版：

```powershell
# 框架依赖（体积小，用户需装 .NET 10 Desktop Runtime）
dotnet publish src/GlassTunnel.App -c Release -r win-x64 --self-contained false -o artifacts/GlassTunnel

# 自包含便携版（不依赖用户装 .NET，体积大）
dotnet publish src/GlassTunnel.App -c Release -r win-x64 --self-contained true -o artifacts/GlassTunnel-portable
```

也可以直接运行仓库根目录的 `publish.ps1`（加 `-Portable` 生成自包含包），会输出 ZIP、SHA256 和 Inno Setup 安装包输入目录。

> CPU 温度/风扇依赖 LibreHardwareMonitor 内核驱动，需要**管理员权限**；部分机器受 HVCI/驱动阻止列表/安全软件影响会显示 `N/A`。
> 程序默认以标准权限启动；需要温度/ETW 时在设置里点“以管理员重启”，不会一启动就弹 UAC。
> 游戏内 HUD 需要“启用覆盖层”，默认关闭；更安全的替代是“桌面预览”。

## 测试

```powershell
tools/GlassTunnel.Probe/bin/Debug/net10.0/GlassTunnel.Probe.exe --selftest      # 9 项核心自检
tools/GlassTunnel.Probe/bin/Debug/net10.0/GlassTunnel.Probe.exe --phase2test   # 24 项配置/告警/时长
tools/GlassTunnel.Probe/bin/Debug/net10.0/GlassTunnel.Probe.exe --tunneltest   # 本机回环组网
```

## 数据与隐私

- 配置/时长/日志写入 `%LOCALAPPDATA%\GlassTunnel`；目录不可写时回退到程序目录 `GlassTunnelData` 或临时目录。
- 首次启动会自动把旧 `GlassMonitor` 目录的配置迁移到 `GlassTunnel`。
- 工程命名空间、项目目录、解决方案均已统一为 `GlassTunnel.*`。
- 不上传任何数据；组网隧道仅在你主动开启时建立 TCP 连接。
- 插件为 JSON 声明式配置，不执行代码。

## 已知限制与风险

- **ETW 帧率**为实验性：需要管理员权限，事件 ID 随 Windows 版本可能变化；独占全屏不可覆盖。
- **覆盖层**是普通 TOPMOST 透明窗，不注入/不 Hook，但少数反作弊仍可能误判；默认关闭并提供桌面预览。
- **GlassTunnel** 是应用层转发，不是 TUN/TAP 虚拟网卡；需要游戏支持手动联机地址。
- **插件**为配置化方案；若将来支持脚本，只能进程级隔离 + 白名单 API，仍非完全安全边界。
- 音频/WMI/电池/CPU 温度依赖具体硬件与权限；沙箱环境可能不可用。

## 常见问题

**Q：为什么 CPU 温度显示 `N/A`？**
A：CPU 温度/风扇需要 LibreHardwareMonitor 内核驱动和管理员令牌；HVCI、驱动阻止列表、安全软件、远程会话都可能拦截。GPU 温度走 NVML，通常不需要管理员。

**Q：为什么一启动没有 UAC？**
A：默认标准权限启动。需要 CPU 温度/ETW 时，打开“设置 → 语言与权限 → 以管理员重启”；只做 GPU/内存/网络/HUD 时不需要提权。

**Q：游戏里看不到 HUD？**
A：HUD 是普通置顶透明窗，不支持独占全屏。请把游戏改成“无边框窗口/窗口化”；反作弊环境请用“桌面预览”并关闭覆盖层。

**Q：组网隧道为什么游戏里搜不到房间？**
A：GlassTunnel 是应用层星型转发，不是 TUN/TAP 虚拟网卡。需要游戏支持手动填写联机地址/端口，或由房主在游戏内开放到本机端口。

**Q：杀毒软件报毒？**
A：程序会读取硬件传感器、使用 Raw Input、创建置顶窗口，可能被启发式误报；项目开源，可自行编译。发布包暂未做代码签名，Windows SmartScreen 可能提示“未知发布者”。

**Q：配置和数据在哪里？**
A：`%LOCALAPPDATA%\GlassTunnel`；不可写时回退到程序目录 `GlassTunnelData` 或 `%TEMP%\GlassTunnel`。删除该目录即可恢复默认。

## 路线图

- [x] 真实液态玻璃（桌面采样 + 高斯模糊，而非系统 Acrylic）
- [x] 标准权限启动 + 按需提权
- [x] GitHub Actions 构建、Issue/PR 模板、发布脚本与安装包脚本
- [x] 自动更新（GitHub Releases + SHA256 校验 + 解压重启）
- [x] AI 助手（OpenAI 兼容、屏幕截图、逐条确认的控制动作）
- [ ] 代码签名（`sign.ps1` 与 CI 已就绪，需申请证书）
- [ ] 云母噪点纹理、更多玻璃预设
- [ ] GlassTunnel TCP/UDP 端口映射（见 [设计](docs/TUNNEL-PORT-MAPPING.md)）
- [ ] 插件规则 DSL / 进程级脚本沙箱（见 [边界说明](docs/PLUGIN-SANDBOX.md)）
- [ ] 更多游戏识别库与本地化

## 贡献

欢迎 Issue / PR。提交前请至少跑通 `--selftest` 与 `--phase2test`，并说明是否涉及只读边界。
安全相关问题请勿公开提交可利用细节，先通过 Issue 联系维护者。

## License

[MIT](LICENSE) © 2026 GlassTunnel contributors

> 第三方组件：LibreHardwareMonitorLib（MPL-2.0）、Microsoft.Diagnostics.Tracing.TraceEvent（MIT）、NVIDIA NVML（随驱动分发）。详见 `docs/COMPATIBILITY.md`。
## 作者
该项目是一个5年级的小孩用ai做的不好勿喷
## 赞助
爱发电：https://afdian.com/a/wgzxc
