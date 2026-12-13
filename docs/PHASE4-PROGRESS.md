# Phase 4 迭代进度（增量，持续更新）

> 本阶段按用户优先级推进：先落实基础核心规则，再重构 6 大板块、实现 MC 工具箱、组网隧道、下载器、插件系统。
> 坚持只读 + 合法联机用途；红线：超频/硬件修改/作弊/网络攻击/破解。

## 第 1 轮：基础核心规则（X→托盘 / 后台降频 / 入场动画 / 性能预设）（已完成）

### 1.1 实现内容

- **X → 托盘**：右上角 X / 关闭一律隐藏到托盘、不退出进程；托盘菜单“退出”改为“**完全退出**”，只有它结束进程。
- **后台降频**：隐藏到托盘时自动把硬件采样降到 ≥2000ms，前台恢复；`AppServices.SetBackgroundMode()`。
- **启动入场动画**：淡入 + 从下方轻微滑入（450ms），结束后销毁临时 `RenderTransform`；`ThemeSettings.EnableEntryAnimation` 可关。
- **性能预设**：`PerformanceMode`（性能优先=2000ms / 均衡=按 HardwareRefreshMs / 视觉极致=500ms），映射到硬件采样间隔。

### 1.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # PerformanceMode / EnableEntryAnimation
src/GlassMonitor.Core/Configuration/SettingsService.cs # normalize
src/GlassMonitor.App/Services/AppServices.cs           # SetBackgroundMode / EffectiveHardwareMs
src/GlassMonitor.App/MainWindow.xaml.cs                # X→托盘 / ShowMain 恢复 / 入场动画
src/GlassMonitor.App/Services/TrayService.cs           # “完全退出”
src/GlassMonitor.App/SettingsWindow.xaml               # 入场动画 + 性能预设
```

### 1.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- 启动应用：入场动画不崩溃、正常显示；托盘隐藏/恢复逻辑就位。

---

## 第 2 轮：HUD 分层玻璃增强（外光晕 + 表层微光）（已完成）

### 2.1 实现内容

- **柔和外光晕**：`HudAppearance.GlowStrength` / `KeyHudSettings.GlowStrength`（0–40），主 HUD 与按键 HUD 加 `DropShadowEffect`（ShadowDepth=0 的柔光）。
- **表层微光高光**：`HudAppearance.Shine`，主 HUD 内容上叠一层不可命中的柔和白渐变高光。
- **设置页**：样式配色页新增“外光晕 / 表层微光”，按键 HUD 页新增“外光晕”。

### 2.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # GlowStrength/Shine
src/GlassMonitor.Core/Configuration/SettingsService.cs # clamp
src/GlassMonitor.App/Controls/HudVisuals.cs            # Glow()
src/GlassMonitor.App/Controls/MetricHudView.cs         # 外光晕 + 表层微光叠加
src/GlassMonitor.App/Controls/KeyHudView.cs            # 外光晕
src/GlassMonitor.App/SettingsWindow.xaml               # 设置项
```

### 2.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0

### 2.4 说明

- “云母细微噪点”和“流动光泽动画”属更细的视觉层，需要图像级验证 + 动画资源，本轮先做静态外光晕/高光；流动动画后续单独做。

---

## 第 3 轮：侧边栏 6 大板块重构（结构就位）（已完成）

### 3.1 实现内容

- 侧边导航按 6 个固定板块分组并着色：
  - 硬件监控 HUD（总览 / HUD 布局编辑 / 样式配色 / 按键 HUD / 告警设置）
  - 🟩 Minecraft 工具箱（Minecraft 专属）
  - 🟦 其他游戏辅助（预设管理 / 网络工具 / 游戏工具直达）
  - 🟨 局域网组网隧道（组网隧道，占位）
  - 🟪 插件管理中心（插件中心，占位）
  - ⚙️ 全局设置（通用设置 / 调试日志）
- “组网隧道 / 插件中心”点击提示“开发中”，模块随后续轮次填充。

### 3.2 修改位置

```text
src/GlassMonitor.App/MainWindow.xaml    # 6 板块分组
src/GlassMonitor.App/MainWindow.xaml.cs # 组网隧道/插件中心占位处理
```

### 3.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- UIA 实测 6 个板块标题 + 新增导航项全部存在。

---

## 第 4 轮：Minecraft 独立工具箱（已完成）

### 4.1 实现内容

- **MC 工具箱窗口**（`McToolboxWindow`，液态玻璃）：
  - 快捷目录：存档 / Mods / 资源包 / 光影 / 日志 / 崩溃报告 / 根目录（自动识别 Java 版 `.minecraft` 与基岩版 `com.mojang`）。
  - 崩溃/错误日志解析：读取最新 `crash-reports/*.txt` 或 `logs/latest.log`，提取 Caused by / Exception / at / ERROR 行。
  - 快捷启动配置：保存多条（名称 + 程序/命令 + 参数），一键拉起、删除；持久化到 `AppSettings.McLaunchConfigs`。
  - 资源包 / 光影只读计数列表。
- **导航接入**：侧边栏“Minecraft 专属”现在打开 MC 工具箱窗口。

### 4.2 说明（诚实限制）

- TPS / 实体 / 区块 / 维度需要游戏内 Mod API 或屏幕 OCR，二者不稳定且有合规风险，暂不提供；Java 内存已用进程工作集近似。

### 4.3 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # McLaunchConfig + AppSettings.McLaunchConfigs
src/GlassMonitor.Core/Configuration/SettingsService.cs # normalize
src/GlassMonitor.App/Windows/McToolboxWindow.cs        # 新增
src/GlassMonitor.App/MainWindow.xaml.cs                # 导航接入/关闭
```

### 4.4 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- UIA 实测：点击“Minecraft 专属”打开“Minecraft 工具箱”窗口。

---

## 第 5 轮：局域网组网隧道（应用层，星型）（已完成）

### 5.1 实现内容

- **TunnelService**（`Core/Networking`）：
  - 服务端模式：TCP 监听、密钥校验、分配虚拟 IP `10.8.0.x`、节点列表广播；
  - 客户端模式：连接服务端、接收虚拟 IP、掉线自动重连（3 次）；
  - 节点间消息、Ping 延迟、踢人、密钥校验；可选 AES-CBC 加密（密钥由连接密钥 SHA256 派生）。
  - 协议：TCP + 4 字节长度前缀 + JSON；失败只置状态，不崩溃。
- **TunnelWindow**（液态玻璃）：服务端/客户端配置、节点列表、消息收发、Ping/踢出。
- **导航接入**：侧边栏“组网隧道”打开该窗口。
- **配置模型**：`TunnelSettings`（端口/密钥/加密/限速/重连/保活）+ 归一化。
- **自测**：`--tunneltest` 在本机回环起服务端+客户端，验证加入、虚拟 IP 分配、消息转发。

### 5.2 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- `--tunneltest`：`join=True clientIp=10.8.0.2 relayed=True` → PASS

### 5.3 边界说明（诚实）

- 这是**应用层星型组网**（服务端中转 + 客户端接入），**不等于内核级 TUN/TAP 虚拟网卡**；不能把游戏当成真正物理局域网透明发现。是否可用取决于游戏是否支持手动填写联机地址/端口。
- 带宽限速开关已存字段，本轮未在数据面实现令牌桶；后续补。加密为 AES-CBC（无认证），用于游戏联机基本保护，非高安全场景。
- 仅用于合法游戏联机；不做穿透攻击/违规内网访问。

### 5.4 修改位置

```text
src/GlassMonitor.Core/Networking/TunnelService.cs   # 新增
src/GlassMonitor.Core/Configuration/HudModels.cs    # TunnelSettings
src/GlassMonitor.Core/Configuration/SettingsService.cs
src/GlassMonitor.App/Windows/TunnelWindow.cs         # 新增
src/GlassMonitor.App/MainWindow.xaml.cs              # 导航接入
tools/GlassMonitor.Probe/Program.cs                  # --tunneltest
```

---

## 第 6 轮：内置高速下载器（已完成）

### 6.1 实现内容

- **DownloaderService**（`Core/Networking`）：
  - 多分片并发（4 分片 Range 下载）+ 断点续传（`.part{i}` 已下长度续传）；
  - 下载队列、暂停/恢复/删除；
  - SHA256 校验（可选）；
  - 限速（全局 + 游戏运行时自动限速）；
  - 完成事件（用于弹窗提示）。
- **DownloaderWindow**（液态玻璃）：地址/保存路径/哈希输入、进度列表、完成弹窗。
- **接入**：AppServices 创建/启动/游戏运行联动/释放；托盘菜单“打开内置高速下载器”。

### 6.2 修改位置

```text
src/GlassMonitor.Core/Networking/DownloaderService.cs  # 新增
src/GlassMonitor.App/Windows/DownloaderWindow.cs        # 新增
src/GlassMonitor.App/Services/AppServices.cs            # 接入
src/GlassMonitor.App/Services/TrayService.cs            # 托盘菜单
src/GlassMonitor.App/MainWindow.xaml.cs                 # 打开下载器
```

### 6.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0（本轮曾出现一次 notepad 计时测试的沙箱偶发抖动，重跑恢复 24/0）
- 下载器为网络功能，需在用户网络环境实测（多分片/续传/哈希/限速）。

---

## 第 7 轮：插件系统（配置化 .gtoolplugin）（已完成）

### 7.1 实现内容

- **插件格式**：`.gtoolplugin` 即 JSON（`PluginManifest`：名称/版本/作者/说明 + 动作 + 游戏识别规则）。
- **安全动作**：`OpenUrl` / `ShowMessage` / `OpenDownloader` / `OpenMcToolbox` / `OpenTunnel` / `ToggleHud`；不执行任意脚本、无危险权限。
- **插件管理中心**（`PluginsWindow`，液态玻璃）：导入/导出/启用禁用/卸载/一键暂停全部/查看说明/运行动作/导出示例模板。
- **持久化**：`AppSettings.Plugins` + `PluginsPaused`。
- **导航接入**：侧边栏“插件中心”打开该窗口（替换占位）。

### 7.2 说明（诚实）

- 采用“配置化”插件而非脚本执行：**天然沙箱隔离、无崩溃风险、无沙箱逃逸**；代价是插件不能写任意逻辑（只能声明动作/识别规则）。
- 若未来需要“自定义脚本”，只能做进程级隔离 + 白名单 API，仍非完全安全边界。

### 7.3 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # PluginManifest/PluginAction/PluginGameRule + AppSettings.Plugins
src/GlassMonitor.Core/Configuration/SettingsService.cs # normalize
src/GlassMonitor.App/Windows/PluginsWindow.cs           # 新增
src/GlassMonitor.App/MainWindow.xaml.cs                 # 导航接入 + 内部动作分发
```

### 7.4 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0

---

## 第 8 轮：快速稳定性自测 + 托盘菜单扩展（已完成）

### 8.1 实现内容

- **快速稳定性自测**（`SelfTestWindow`）：
  - 1 / 3 / 5 分钟可选；250ms 高频刷新监控/UI；采样工作集与 GC 托管内存；
  - 结束输出简短报告（起始/结束/峰值内存、GC 增长、结论）；仅测软件自身，不烤机。
- **托盘菜单扩展**：打开 Minecraft 工具箱 / 局域网组网隧道 / 插件中心 / 快速稳定性自测 / 重置 HUD 位置 / 开关入场动画 / 开关玻璃光泽 / 开关全局热键。

### 8.2 修改位置

```text
src/GlassMonitor.App/Windows/SelfTestWindow.cs   # 新增
src/GlassMonitor.App/Services/TrayService.cs     # 菜单扩展 + command 回调
src/GlassMonitor.App/MainWindow.xaml.cs          # HandleTrayCommand / OpenSelfTest
```

### 8.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- 应用启动正常（托盘/窗口不崩溃）。

---

## 第 9 轮：其他游戏辅助板块（已完成）

### 9.1 实现内容

- **GamesWindow**（“其他游戏辅助”，液态玻璃）：
  - 当前识别游戏：进程名/PID/窗口/前台/本次·今日·累计时长；
  - 单游戏时长记录列表（来自 GameTimeService，只读）；
  - 游戏目录快速跳转（填写路径 → 打开资源管理器）；
  - 明确红线：不做作弊/内存修改/透视/脚本。
- 侧边栏 🟦 板块新增“其他游戏辅助”入口。

### 9.2 修改位置

```text
src/GlassMonitor.App/Windows/GamesWindow.cs   # 新增
src/GlassMonitor.App/MainWindow.xaml          # 导航项
src/GlassMonitor.App/MainWindow.xaml.cs       # 入口/关闭
```

### 9.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0

---

## 第 10 轮：设置项补充 + 流动光泽动画（已完成）

### 10.1 实现内容

- **设置面板新增**：
  - 局域网组网隧道：启用/端口/密钥/带宽限速/自动重连/保活/加密/游戏时限速；
  - 插件系统：自动加载/安全校验/一键暂停/插件目录；
  - 游戏识别：识别库开关/自动切换预设（关闭后不再轮询进程）。
- **游戏识别生效**：`GameProcessWatcher` 支持总开关；`AutoSwitchPreset` 控制自动切换/回默认。
- **流动光泽动画**：HUD 表层高光改为从左向右循环扫过（`Shine` 开关控制），不再只是静态高光。

### 10.2 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0

### 10.3 剩余说明

- **云母细微噪点**需要纹理资源 + 图像级验证，暂未实现（视觉细节，不影响功能）。
- 其余 Phase 4 需求均已落地。

---

## 第 11 轮：Minecraft 专属 Bug 修复（已完成）

### 修复清单

1. **快捷目录在未安装 MC 时会创建假目录**：`OpenDir` 现在先检测 `.minecraft` / 基岩 `com.mojang`，不存在时弹提示，不再 `Directory.CreateDirectory` 伪造目录。
2. **读崩溃报告 / latest.log 可能抛未处理异常**：全部加 try/catch，失败在日志框显示原因，不再触发全局异常弹窗。
3. **资源包/光影计数可能因权限/占用抛异常**：`ListDir` 加容错；新增“刷新”按钮。
4. **错误日志解析太宽**：不再匹配任意 `at `（会刷屏），只保留 Caused by / Exception / ERROR / FATAL 并附带最多 6 行栈帧；无异常时显示“未发现明显异常”。
5. **MC 服务器地址支持 `host:port`**：ICMP Ping 不支持端口，现已自动剥离端口/协议/路径，`mc.example.com:25565` 也能 Ping 主机；地址变更时清空旧延迟。
6. **`java.exe` 误识别**：重新支持 `java.exe`，但仅当窗口标题含 “Minecraft” 时才当作 MC，避免任意 Java 程序误触发。
7. **MC 预设缺少 MC 专属项**：内置 MC 预设补齐 1%/0.1% Low、Java 内存、网络延迟、丢包、MC 服务器延迟；并做一次性迁移（SchemaVersion 3），旧配置也会自动打开这些项。
8. **MC 工具箱新增独立时长**：显示本次/今日/累计（识别 MC 进程时）。
9. **启动配置容错**：用户把参数写进“程序/命令”时自动拆分；带引号路径可识别。

### 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- MC 工具箱窗口正常打开；本机 `.minecraft` 存在时目录逻辑正常。

---

## 第 12 轮：修复左侧工作台无法滚动（已完成）

### 问题

侧边栏导航 StackPanel 放在 Auto 行且没有 ScrollViewer，6 大板块 + 全部导航项在窗口较矮时超出可视区，无法滚动。

### 修复

- 导航区包进 `ScrollViewer`（`Grid.Row=1`、`VerticalScrollBarVisibility=Auto`、`PanningMode=VerticalOnly`）；
- 底部“只读监测”卡片保持在 `Grid.Row=2`，不随导航滚动。

### 验证

- Debug / Release 构建：0 warning / 0 error
- 主窗口出现垂直滚动条；组网隧道/插件中心/通用设置/调试日志等底部入口仍存在。

---

## 待办（按优先级）

1. 云母噪点 + 流动光泽动画（外光晕/微光已完成）
2. 云母细微噪点（需纹理资源 + 图像级验证；外光晕/微光/流动光泽已完成）
