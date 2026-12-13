# Phase 3 迭代进度（增量，持续更新）

> 本轮开始按用户要求把 GlassMonitor 升级为【玩家一站式游戏工具箱】，
> 坚持只读：不超频、不调电压、不改功耗、不控风扇。全部改动为增量，不重写既有架构。

## 第 1 轮：稳定性修复 + 日志面板 + 工具链接（已完成）

### 1.1 Bug 修复

| 问题 | 修复 | 位置 |
|---|---|---|
| Ping 超时/不可达/请求失败/主机不可达导致数字消失、线程中断 | 完整捕获所有异常；按 `PingRetryCount` 重试；失败只写日志不弹窗；支持失败后短暂保留上次延迟 | `Core/Monitoring/NetworkMonitor.cs` |
| HUD 覆盖层丢失/不可见后无恢复 | 新增 `HudManager.ForceRefresh()`（销毁重建）与每秒健康检测 + 可配置自动重试 | `App/Services/HudManager.cs` |
| 配置目录 Access denied 崩溃 | 上一轮已由 `AppPaths` 修复，本轮继续沿用并接入日志 | `Core/Configuration/AppPaths.cs` |
| 各模块异常无日志可查 | 新增全局 `LogService`，网络/HUD/进程/服务生命周期统一写日志 | `Core/Diagnostics/LogService.cs` |
| 主界面缺少 HUD 控制入口 | 顶部新增【开启 HUD】【强制刷新 HUD】按钮；底部状态栏显示 HUD 状态与网络状态 | `App/MainWindow.xaml(.cs)` |

### 1.2 新增功能

- **调试日志面板**：`App/Windows/LogWindow.cs`
  - 实时显示异常 / 告警 / 进程事件 / HUD 状态 / Ping 结果；
  - 内存环形缓冲（默认 2000 条，防止后台长期运行内存上涨）；
  - 支持清空、保存/导出为 UTF-8 文本。
- **游戏工具官方链接面板**：`App/Windows/ToolLinksWindow.cs` + `Core/Configuration/ToolLink.cs`
  - 内置分类：游戏运行组件（VC++/.NET/DirectX/Vulkan）、游戏平台（Steam/WeGame/Epic）、
    Minecraft 专属（官方启动器/Fabric/Forge/Modrinth）、模组画质（CurseForge/ReShade）、辅助（OBS/NVIDIA 驱动/测速）；
  - 只做浏览器跳转，不下载、不捆绑；含“复制链接”与安全提示；
  - 支持自定义链接（持久化到 `AppSettings.ToolLinks`）。
- **Ping 容错配置**：`Core/Configuration/HudModels.cs` 新增
  - `PingRetryCount`、`KeepLastLatencyOnFailure`、`KeepLastLatencySeconds`、`VerbosePingLog`；
  - 网络设置页新增对应输入项。
- **HUD 自动重试配置**：`OverlaySettings` 新增
  - `AutoRetryEnabled`、`AutoRetryIntervalSeconds`；
  - 系统设置页新增对应开关。

### 1.3 修改位置清单

新增文件：

```text
src/GlassMonitor.Core/Diagnostics/LogService.cs
src/GlassMonitor.Core/Configuration/ToolLink.cs
src/GlassMonitor.App/Windows/LogWindow.cs
src/GlassMonitor.App/Windows/ToolLinksWindow.cs
```

修改文件：

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # NetworkSettings/OverlaySettings/AppSettings 新字段
src/GlassMonitor.Core/Configuration/SettingsService.cs # 新字段 clamp + ToolLinks 归一化
src/GlassMonitor.Core/Monitoring/NetworkMonitor.cs     # Ping 重试/保留上次值/日志回调
src/GlassMonitor.App/Services/AppServices.cs           # 接入 LogService、网络/进程/生命周期日志
src/GlassMonitor.App/Services/HudManager.cs            # 强制刷新、诊断、自动重试、状态事件
src/GlassMonitor.App/ViewModels/MainViewModel.cs       # NetworkStatusText 状态栏文案
src/GlassMonitor.App/MainWindow.xaml(.cs)              # 顶部按钮、导航、状态栏、窗口入口
src/GlassMonitor.App/SettingsWindow.xaml               # 网络/HUD 新设置项
```

### 1.4 验证方法

```powershell
dotnet build GlassMonitor.sln -c Debug
.\tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --phase2test   # PASS 24 / FAIL 0
.\src\GlassMonitor.App\bin\Debug\net10.0-windows\GlassMonitor.exe --no-overlay
```

手动验证：

1. 主界面顶部出现【开启 HUD】【强制刷新 HUD】两个按钮；
2. 点击左侧【调试日志】打开日志窗口，能看到服务初始化、进程事件等条目；点“清空”“保存日志”；
3. 点击【游戏工具】打开工具链接面板，点“复制链接”“打开”，添加自定义链接后重开面板仍在；
4. 顶部【开启 HUD】点击后按钮变“关闭 HUD”，底部状态栏 HUD 状态变化；
5. 设置 → 网络：改“失败重试次数 / 保留上次延迟 / 详细 Ping 日志”后保存，Ping 失败时不再频繁跳动、日志里有每次结果；
6. 设置 → 系统与风险：改“覆盖层异常自动重试 / 重试间隔”，覆盖层被关闭时每秒检查并按间隔重建（只写日志）。

---

## 第 2 轮：HUD 分项独立自由定位（已完成）

### 2.1 实现内容

- **布局模式**：`HudAppearance.LayoutMode` 支持 `Block`（整块面板，默认，行为不变）/ `Free`（分项独立）。
- **每项独立坐标/锁定**：`HudMetricSettings` 新增 `X`、`Y`（`double?`，null 表示自动布局）、`Locked`。
- **Free 渲染**：`MetricHudView` 在 Free 模式下把每条指标渲染成独立玻璃小芯片，按各自 X/Y 摆放在画布上；未设置坐标时自动纵向排列。
- **布局编辑模式**：桌面预览新增【布局编辑】按钮；开启后单项芯片可拖动，松开自动吸附并写回坐标。
- **吸附**：支持屏幕边缘吸附 + 项目间轻微对齐；`SnapEnabled` / `SnapStrength` 可配。
- **重置**：预览工具栏【重置全部位置】；设置页【重置全部位置】按钮清空所有坐标回到自动布局。
- **锁定**：指标 DataGrid 新增“锁定”列；锁定项在编辑模式下不可拖动。
- **覆盖层联动**：游戏内覆盖层在 Free 模式下把整块控件铺满屏幕，芯片坐标即屏幕坐标，与预览一致。
- **坐标持久化**：每项 X/Y/Locked 随预设 JSON 保存；切换预设自动恢复。

### 2.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs      # LayoutMode/Snap 字段 + HudMetricSettings.X/Y/Locked(double?)
src/GlassMonitor.App/Controls/MetricHudView.cs        # Free 布局渲染 + 单项拖动/吸附/重置
src/GlassMonitor.App/Windows/HudOverlayWindow.cs      # Free 模式铺满屏幕 + 屏幕高度换算
src/GlassMonitor.App/Windows/HudPreviewWindow.cs      # 布局编辑模式、单项拖动保存、重置、吸附
src/GlassMonitor.App/Services/HudManager.cs           # ShowPreviewInEditMode()
src/GlassMonitor.App/ViewModels/SettingsViewModel.cs  # 布局编辑/重置命令
src/GlassMonitor.App/SettingsWindow.xaml              # 布局模式/吸附/编辑/重置 + 指标“锁定”列
```

### 2.3 验证

- `--phase2test`：PASS 24 / FAIL 0（新增 `double?` 坐标避免 NaN 无法 JSON 序列化的回归）。
- 桌面预览：Free 布局下 33 个指标文本正常渲染、窗口无崩溃；【布局编辑】按钮切换成功，状态栏提示进入编辑模式。
- 覆盖层/预览坐标统一：Free 模式坐标即屏幕 DIP 坐标。

---

## 第 3 轮：样式配色面板 + HUD 液态玻璃/描边（已完成）

### 3.1 实现内容

- **配色方案库**：`ThemePaletteCatalog` 内置 5 套 macOS 风格方案——深玻璃 / 浅玻璃 / 冷蓝玻璃 / 暖白玻璃 / 暗黑玻璃。
- **样式配色面板**：设置新增“样式配色”页；下拉选择方案 +【应用配色】一键套用整套 HUD 颜色与玻璃强度。
- **HUD 玻璃强度**：`HudAppearance.GlassStrength` / `KeyHudSettings.GlassStrength`（0-100），映射到背景不透明度（越接近 0 越通透）。
- **文字描边/阴影**：`TextOutline` / `TextOutlineColor` / `TextOutlineOpacity` / `TextShadowBlur`，主 HUD 与按键 HUD 文字都支持，保证亮/暗画面清晰。
- **实时预览**：改样式参数后设置页预览实时刷新（沿用 PropertyChanged → RebuildPreview）。
- **持久化**：配色只改颜色/玻璃强度，不改变布局与指标开关；随预设 JSON 保存。

### 3.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # GlassStrength/TextOutline 等字段（Appearance + KeyHud）
src/GlassMonitor.Core/Configuration/ThemePalette.cs    # 新增：配色方案目录
src/GlassMonitor.Core/Configuration/SettingsService.cs # 新字段 clamp
src/GlassMonitor.App/Controls/HudVisuals.cs            # GlassOpacity()/TextEffect() 辅助
src/GlassMonitor.App/Controls/MetricHudView.cs         # 玻璃强度 + 文字描边
src/GlassMonitor.App/Controls/KeyHudView.cs            # 玻璃强度 + 文字描边
src/GlassMonitor.App/ViewModels/SettingsViewModel.cs   # ThemePalettes/SelectedPalette/ApplyPalette
src/GlassMonitor.App/SettingsWindow.xaml               # “样式配色”页 + 按键 HUD 玻璃/描边
```

### 3.3 验证

- `--phase2test`：PASS 24 / FAIL 0
- 设置窗口新增“样式配色”页正常渲染；选择方案 +【应用配色】实测通过，状态提示“已套用配色方案：深玻璃”。

---

## 第 4 轮：通用 HUD 增强（背景模式 / 置顶等级 / 整体缩放）（已完成）

### 4.1 实现内容

- **背景模式**：`HudAppearance.BackgroundMode` / `KeyHudSettings.BackgroundMode`
  - `Glass` 磨砂玻璃（默认）· `Solid` 纯色 · `None` 无背景 · `OutlineText` 仅描边文字；
  - None / OutlineText 自动隐藏背景与边框。
- **HUD 整体缩放**：`Scale`（0.5–2.0），对主 HUD 与按键 HUD 应用 `ScaleTransform`，无需逐个改字号。
- **置顶等级**：`OverlaySettings.TopmostLevel`
  - `Normal` 普通置顶（停用高频重试）· `Aggressive` 尽量顶层（每秒重新置顶，默认）。
- **设置页**：样式配色页新增背景模式 + 整体缩放；按键 HUD 页新增背景模式 + 缩放；系统页新增置顶等级。
- **归一化**：Scale 0.5–2.0、TopmostLevel 只允许 Normal/Aggressive。

### 4.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # BackgroundMode/Scale/TopmostLevel 字段
src/GlassMonitor.Core/Configuration/SettingsService.cs # 新字段 clamp + TopmostLevel 校验
src/GlassMonitor.App/Controls/HudVisuals.cs            # HUDBackground()/ShowsBorder()
src/GlassMonitor.App/Controls/MetricHudView.cs         # 背景模式 + 整体缩放
src/GlassMonitor.App/Controls/KeyHudView.cs            # 背景模式 + 整体缩放
src/GlassMonitor.App/Windows/HudOverlayWindow.cs       # SetTopmostLevel()
src/GlassMonitor.App/SettingsWindow.xaml               # 样式/按键/系统页新控件
```

### 4.3 验证

- `--phase2test`：PASS 24 / FAIL 0
- 桌面预览 `--preview`：窗口正常、渲染无崩溃（背景/缩放改动为纯视觉，不改变布局逻辑）。

---

## 第 5 轮：主界面导航重构 + 常用操作区（已完成）

### 5.1 实现内容

- **侧边导航 11 项**：总览监控 / HUD 布局编辑 / 样式配色 / 按键 HUD / 网络工具 / Minecraft 专属 / 游戏工具直达 / 预设管理 / 告警设置 / 通用设置 / 调试日志。
- **导航映射**：样式配色→设置页 2；按键 HUD→3；网络工具→4；Minecraft 专属→预设页（内置 MC 预设，MC 专属页待补）；预设管理→0；告警设置→5；通用设置→7；游戏工具直达/调试日志→独立窗口；HUD 布局编辑→预览编辑模式。
- **顶部常用操作区**：新增【切换预设】下拉、【布局编辑】按钮，与已有【开启 HUD】【强制刷新 HUD】并列。
- **预设下拉**：显示所有预设名，选中即切换并刷新 HUD；设置变更后自动同步。

### 5.2 修改位置

```text
src/GlassMonitor.App/MainWindow.xaml       # 侧边栏 11 项 + 顶部预设下拉/布局编辑按钮
src/GlassMonitor.App/MainWindow.xaml.cs    # Nav_Click 映射、预设下拉逻辑、布局编辑入口
```

### 5.3 验证

- `--phase2test`：PASS 24 / FAIL 0
- 主窗口 UIA 验证：11 个导航项全部存在；顶部预设下拉、布局编辑/强制刷新/开启 HUD 按钮齐全。

---

## 第 6 轮：电池 + 磁盘占用监控 + MC 基岩版识别（已完成）

### 6.1 实现内容

- **电池监控**：`BatteryProvider`（官方 `GetSystemPowerStatus`，只读）
  - `BatteryPercent` 电量、`BatteryCharging` 充电状态、`BatteryRuntimeRemaining` 剩余续航（分钟）；
  - 台式机/无电池时 `IsAvailable=false`，HUD 显示 `--`，不崩溃。
- **磁盘占用监控**：`DiskProvider`（`DriveInfo`，只读）
  - `DiskUsage` 占用率、`DiskUsed` 已用 GB、`DiskFree` 剩余 GB；默认监控系统盘；
  - 实时读写速度留待下一轮（WMI 性能计数器），避免高频 WMI 拖累游戏。
- **指标接入**：新增 6 个 `MetricKind` + 分类 `System/Disk` + 元数据 + 格式化（充电状态文本、续航 min）。
- **主窗口传感器矩阵**：新增“电池电量”“磁盘占用”两行。
- **MC 基岩版识别**：MC 预设进程名新增 `Minecraft.Windows`（Java 版 `javaw.exe`/`minecraft.exe` 保留）。

### 6.2 修改位置

```text
src/GlassMonitor.Core/Metrics/MetricKind.cs       # 6 个新指标
src/GlassMonitor.Core/Metrics/MetricDefinition.cs # 分类 System/Disk
src/GlassMonitor.Core/Metrics/MetricCatalog.cs    # 元数据
src/GlassMonitor.Core/Metrics/MetricFormatter.cs  # 充电状态/续航格式化
src/GlassMonitor.Core/Providers/BatteryProvider.cs  # 新增
src/GlassMonitor.Core/Providers/DiskProvider.cs     # 新增
src/GlassMonitor.Core/Configuration/DefaultSettings.cs # MC 基岩版进程名
src/GlassMonitor.App/Services/AppServices.cs      # 注册 Provider
src/GlassMonitor.App/ViewModels/MainViewModel.cs  # 传感器矩阵两行
```

### 6.3 验证

- `--phase2test`：PASS 24 / FAIL 0
- 主窗口传感器矩阵出现“电池电量”“磁盘占用”；磁盘占用实测约 40%（C:），电池在台式机显示 `--`（无电池，符合预期）。

---

## 第 7 轮：音频监控 + 静默模式 + 版本面板（已完成）

### 7.1 实现内容

- **音频监控**（CoreAudio 官方 COM，只读）：`AudioVolume` 主音量（%）、`AudioMuted` 静音状态（静音/有声）。
  - 只调用 GetMasterVolumeLevelScalar / GetMute，不 Set、不改音频；无设备/COM 失败时 IsAvailable=false。
- **静默模式**：`AppSettings.SilentMode`；顶部【静默】按钮一键隐藏全部 HUD（覆盖层+预览），后台继续采集；再点恢复。
- **版本面板**：系统设置页新增“关于与版本”，显示 `v0.3.0 · PHASE 3`，更新提示入口预留。
- **指标接入**：新增 2 个 MetricKind + 元数据 + 格式化；主窗口传感器矩阵新增“主音量”。

### 7.2 修改位置

```text
src/GlassMonitor.Core/Metrics/MetricKind.cs / MetricCatalog.cs / MetricFormatter.cs  # AudioVolume/AudioMuted
src/GlassMonitor.Core/Providers/AudioProvider.cs    # 新增：CoreAudio 只读
src/GlassMonitor.Core/Configuration/HudModels.cs    # AppSettings.SilentMode
src/GlassMonitor.App/Services/AppServices.cs        # 注册 AudioProvider
src/GlassMonitor.App/Services/HudManager.cs         # 静默模式隐藏 HUD
src/GlassMonitor.App/MainWindow.xaml(.cs)           # 顶部【静默】按钮
src/GlassMonitor.App/SettingsWindow.xaml            # “关于与版本”面板
src/GlassMonitor.App/ViewModels/MainViewModel.cs    # 传感器矩阵“主音量”
```

### 7.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- 主窗口出现“主音量”行；顶部【静默】点击后变“静默中”，状态栏显示“HUD · 静默模式（后台采集中）”，未崩溃。

---

## 第 8 轮：Minecraft 专属 HUD 深化（Java 内存 + 干净录制模式）（已完成）

### 8.1 实现内容

- **Java 内存监控**：`JavaMemoryUsed`（绑定 Java 进程工作集，MB/GB）、`JavaMemoryRemaining`（系统剩余可用内存，近似）。
  - 由 `GameProcessWatcher` 每轮枚举时读取 `WorkingSet64`，识别 `javaw/java/Minecraft.Windows` 时生效。
- **录播干净模式**：`MinecraftSettings.CleanRecordingMode`，开启后 HUD 关闭告警闪烁，只保留稳定数据颜色。
- **设置页**：系统页新增“Minecraft 专属”区块（干净模式 + 自动降低刷新预留 + 识别说明）。
- **指标接入**：新增 2 个 MetricKind + 元数据 + 格式化；传感器矩阵新增“Java 内存”。

### 8.2 说明（诚实限制）

- “Java 可用内存”用系统剩余内存近似；JVM 堆内精确值需要 JMX 或模组接口，不做注入/读游戏内存。
- 维度/坐标需要游戏内 Mod API 或屏幕 OCR，二者都不稳定且有误判/合规风险，**暂不实现**，留待用户确认是否接受 OCR 方案。

### 8.3 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # MinecraftSettings + AppSettings.Minecraft
src/GlassMonitor.Core/Configuration/SettingsService.cs # normalize Minecraft
src/GlassMonitor.Core/Metrics/MetricKind.cs / MetricCatalog.cs / MetricFormatter.cs  # Java 内存指标
src/GlassMonitor.App/Services/GameProcessWatcher.cs    # CurrentWorkingSetBytes
src/GlassMonitor.App/ViewModels/MainViewModel.cs       # Java 内存映射 + 传感器行
src/GlassMonitor.App/Controls/MetricHudView.cs         # 干净模式关闭闪烁
src/GlassMonitor.App/SettingsWindow.xaml               # Minecraft 专属区块
```

### 8.4 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- 主窗口传感器矩阵出现“Java 内存”行（非 MC 进程时显示 `--`，符合预期）。

---

## 第 9 轮：Minecraft 服务器 Ping + 高延迟提示（已完成）

### 9.1 实现内容

- **MC 服务器单独 Ping**：新增 `MinecraftServerPingService`（独立线程，只读）。
  - 单独填写 MC 服务器地址、高延迟阈值、Ping 间隔；延迟超过阈值时 HUD 该项变黄（Warning）。
- **指标接入**：新增 `MinecraftServerPing`（ms）+ 元数据 + 格式化。
- **设置页**：Minecraft 专属区块新增服务器地址 / 高延迟阈值 / Ping 间隔输入。
- **服务接入**：AppServices 创建/启动/应用设置/释放；MainViewModel 映射延迟与高延迟标志。

### 9.2 修改位置

```text
src/GlassMonitor.Core/Monitoring/MinecraftServerPingService.cs  # 新增
src/GlassMonitor.Core/Configuration/HudModels.cs                # MinecraftSettings.ServerAddress/HighLatencyMs/PingIntervalSeconds
src/GlassMonitor.Core/Configuration/SettingsService.cs          # clamp
src/GlassMonitor.Core/Metrics/MetricKind.cs / MetricCatalog.cs / MetricFormatter.cs  # MinecraftServerPing
src/GlassMonitor.App/Services/AppServices.cs                    # 服务接入
src/GlassMonitor.App/ViewModels/MainViewModel.cs                # 映射 + 高延迟标志
src/GlassMonitor.App/Controls/MetricHudView.cs                  # 高延迟变黄
src/GlassMonitor.App/SettingsWindow.xaml                        # MC 服务器设置
```

### 9.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- 未设置服务器地址时 `MinecraftServerPingService` 返回“未设置”且不崩溃；应用正常启动。

---

## 第 10 轮：模组风格可视化条（能量/流体/容量条）（已完成）

### 10.1 实现内容

- **显示模式**：`HudMetricSettings.DisplayMode`（Text / Bar）。Bar 模式把任意指标渲染成横条（能量条/流体条/容量条），文字值仍显示在旁边。
- **条样式**：`BarColor`（条颜色）、`BarMax`（条满值；0=用指标默认范围上限）。
- **告警联动**：条颜色随告警等级（黄/红）变化，闪烁受干净模式控制。
- **三种布局均支持**：Block 垂直 / Block 横向 / Free 独立芯片。
- **设置页**：指标 DataGrid 新增“模式 / 条颜色 / 条满值”三列（模式填 `Bar` 即启用）。

### 10.2 说明

- 建议把“CPU/GPU 使用率、内存使用率、磁盘占用、帧率、延迟”等绑定为条；超大范围指标（如内存 MB）建议用百分比指标或手动设 BarMax。

### 10.3 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs   # DisplayMode/BarColor/BarMax
src/GlassMonitor.App/Controls/MetricHudView.cs     # Bar 渲染 + 更新
src/GlassMonitor.App/SettingsWindow.xaml           # 指标 DataGrid 新列
```

### 10.4 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0

---

## 第 11 轮：HUD 分组折叠（已完成）

### 11.1 实现内容

- **分组折叠**：`HudAppearance.CollapsedGroups`（分组名列表）；折叠组在 HUD 中只显示标题（带 `▸` 前缀），不渲染条目。
- **设置页**：HUD 外观页新增“折叠分组（逗号分隔）”输入框，实时预览。
- **归一化**：CollapsedGroups 空值兜底。

### 11.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs        # CollapsedGroups
src/GlassMonitor.Core/Configuration/SettingsService.cs  # normalize
src/GlassMonitor.App/Controls/MetricHudView.cs          # 折叠渲染
src/GlassMonitor.App/ViewModels/SettingsViewModel.cs    # CollapsedGroupsText
src/GlassMonitor.App/SettingsWindow.xaml                # 折叠分组输入
```

### 11.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0

---

## 第 12 轮：磁盘实时读写速度（WMI）（已完成）

### 12.1 实现内容

- **磁盘实时读写速度**：`DiskProvider` 通过 WMI `Win32_PerfFormattedData_PerfDisk_LogicalDisk` 读取系统盘 `DiskReadBytesPerSec` / `DiskWriteBytesPerSec`，按 2 秒缓存避免高频 WMI 拖累游戏。
- **指标接入**：新增 `DiskReadSpeed` / `DiskWriteSpeed`（B/s，自动 MB/s 格式化）。
- **依赖**：Core 新增 `System.Management 10.0.2`（本地 NuGet 源恢复成功）。
- **容错**：WMI 被禁用/无权限时读写速度为 0，占用率仍正常，不崩溃。

### 12.2 修改位置

```text
src/GlassMonitor.Core/GlassMonitor.Core.csproj            # System.Management 10.0.2
src/GlassMonitor.Core/Metrics/MetricKind.cs / MetricCatalog.cs / MetricFormatter.cs  # 磁盘读写速度
src/GlassMonitor.Core/Providers/DiskProvider.cs           # WMI 速度采样
```

### 12.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- WMI 采样在 try/catch 内，失败降级为 0，不影响启动。

---

## 第 13 轮：全局热键 + 刷新分组（已完成）

### 13.1 实现内容

- **全局热键**（官方 `RegisterHotKey`，无键盘 Hook）：
  - `HotkeySettings`：开关 HUD / 截图 / 静默 / 暂停计时（预留）四个组合键，格式 `Ctrl+Alt+H`。
  - `HotkeyService`：解析修饰键（Ctrl/Alt/Shift/Win）+ 按键（字母/数字/F1-F12），注册/注销/消息分发。
  - 设置页新增“全局热键”区块；保存后热键即时重注册。
- **刷新分组**：
  - `AppSettings.HardwareRefreshMs`（250–2000，默认 1000）独立配置硬件采样；
  - 帧率走 ETW 事件驱动、网络走 `PingIntervalSeconds`，三者不再共用同一频率。
  - 图表刷新仍为 `Charts.RefreshMs`。

### 13.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # HotkeySettings + AppSettings.Hotkeys/HardwareRefreshMs
src/GlassMonitor.Core/Configuration/SettingsService.cs # normalize
src/GlassMonitor.App/Interop/HotkeyService.cs          # 新增
src/GlassMonitor.App/MainWindow.xaml.cs                # 注册/消息分发/设置重载
src/GlassMonitor.App/Services/AppServices.cs           # 硬件间隔改用 HardwareRefreshMs
src/GlassMonitor.App/SettingsWindow.xaml               # 热键 + 硬件采样间隔
```

### 13.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0
- 热键默认留空不注册，不影响启动；解析失败不注册、不崩溃。

---

## 第 14 轮：主题模式预留 + 收尾（已完成）

### 14.1 实现内容

- **应用壳主题模式**：`ThemeSettings.ThemeMode`（Dark 深色玻璃默认 / Light 浅色玻璃预留），持久化 + 设置页选择。
- **说明**：浅色“应用壳”全量切换需要把全部 XAML 的 `StaticResource` 迁移为 `DynamicResource` 并补一套浅色资源字典，改动面大、回归风险高；本轮先落字段与入口。**HUD 浅色玻璃已可用**（“样式配色”方案库一键套用）。

### 14.2 修改位置

```text
src/GlassMonitor.Core/Configuration/HudModels.cs       # ThemeMode
src/GlassMonitor.Core/Configuration/SettingsService.cs # normalize
src/GlassMonitor.App/SettingsWindow.xaml               # 主题模式选择
```

### 14.3 验证

- Debug / Release 构建：0 warning / 0 error
- `--phase2test`：PASS 24 / FAIL 0

---

## 待办（后续轮次）

- 浅色“应用壳”玻璃主题全量切换（需 StaticResource→DynamicResource 迁移 + 浅色资源字典；HUD 浅色已可用）

（以上按用户优先级继续增量实现。）
