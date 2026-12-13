# Phase 2 交付说明：HUD、按键、预设、网络、计时、告警、托盘

> 本阶段严格保持“只读”：没有超频、电压、功耗墙、风扇强制调速写入。
> 所有新增设置只影响显示、日志、预设与进程监听。

![Phase 2 HUD 快照](images/phase2-hud.png)

> 上图由程序内的 `HudManager.CaptureSnapshot()` 生成，背景透明；
> 截图里的 FPS/CPU 温度为空是因为测试沙箱没有管理员 ETW / LHM 驱动权限，详见“已知限制”。

---

## 1. 本阶段交付内容

| 模块 | 已实现 |
|---|---|
| 按键 HUD | WASD/空格/Shift/Ctrl/Alt/Tab/E/R/鼠标左右键/滚轮；独立开关；拖动/坐标；吸附；字体/颜色/透明度/圆角/边框；横竖排/紧凑；按下高亮/冷却；按键过滤 |
| 预设 | 3 套内置；新建/复制/重命名（改名称字段）/删除；导入导出 JSON；损坏校验；进程绑定；自动加载/退出回默认；前台显示；设置内实时预览 |
| 主 HUD | 逐指标开关、标签、字号、字体、颜色、告警色、透明度；排序/分组；对齐；FPS/帧时间/平均/最低/1%/0.1% Low；FPS 小曲线；摄氏/华氏；自动单位；时长格式 |
| 网络 | 自定义 ping 目标/间隔/超时；平均/最低/最高/丢包；网卡选择；上下行速率；自动单位；阈值告警 |
| 游戏时长 | 进程启动/退出自动计时；后台暂停；本次/今日/累计；持久化；单游戏/全部重置；上限提醒 |
| 告警 | 多指标双阈值；黄/红/闪烁；告警 JSONL 日志；静默（保留阈值） |
| 图表 | 曲线面板；刷新 100–2000ms；历史 10/30/60/300s；单曲线开关/颜色；网格透明度；CSV 导出 |
| 托盘/后台 | 托盘菜单；关闭到托盘；开机自启；启动最小化；快速切预设；HUD 开关；截图；导出日志；时长面板；退出 |
| 多显示器/DPI | 选择显示器；全屏覆盖层/预览；PerMonitorV2；坐标使用 DIP |
| 其他 | HUD 截图；主题亮度/磨砂近似；语言字段预留；权限诊断；传感器/ping/网卡异常处理 |

### 没有做的部分

- 真正的“独占全屏游戏内叠加”：Windows 的普通 TOPMOST 窗口无法覆盖独占全屏；不注入、不 Hook 就无法可靠做到。**安全替代：无边框窗口游戏 + 桌面预览/第二屏**。
- 全局键盘/鼠标 Hook：明确不实现。
- 自动更新、云同步、插件市场（见 Phase 3 清单）。

---

## 2. 新增 / 修改文件与合并步骤

### 2.1 新增文件

```text
src/GlassMonitor.Core/Configuration/
  HudModels.cs                 # HUD、按键、网络、计时、告警、图表、主题、托盘配置
  DefaultSettings.cs           # 3 套内置预设 + 默认值
  SettingsService.cs           # 配置/预设读写、导入导出、损坏回退

src/GlassMonitor.Core/Input/
  InputMonitor.cs              # GetAsyncKeyState 轮询，无 Hook

src/GlassMonitor.Core/Metrics/
  MetricFormatter.cs           # 温度/流量/时长/单位格式化

src/GlassMonitor.Core/Monitoring/
  NetworkMonitor.cs            # Ping + 网卡吞吐
  GameTimeService.cs           # 游戏时长持久化
  AlertService.cs              # 双阈值告警 + 日志
  TelemetryLogService.cs       # 监控缓存 + CSV

src/GlassMonitor.Providers/Etw/
  EtwFrameMonitor.cs           # ETW Present 帧率（实验性）

src/GlassMonitor.App/Services/
  AppServices.cs               # 服务容器/生命周期
  GameProcessWatcher.cs         # 绑定进程/前后台轮询
  HudManager.cs                 # 覆盖层/预览/截图
  TrayService.cs                # 托盘
  AutostartService.cs           # HKCU Run 开机自启

src/GlassMonitor.App/Controls/
  HudVisuals.cs                 # 颜色/字体解析
  MetricHudView.cs              # 主 HUD 渲染
  KeyHudView.cs                 # 按键 HUD 渲染

src/GlassMonitor.App/Windows/
  HudOverlayWindow.cs           # 透明置顶点击穿透覆盖层
  HudPreviewWindow.cs           # 可拖动桌面预览（安全模式）
  ChartsWindow.cs               # 可配置曲线面板
  HudPositioning.cs             # 对齐换算

src/GlassMonitor.App/Interop/
  RawInputWheelSource.cs        # 官方 Raw Input 滚轮

src/GlassMonitor.App/ViewModels/
  SettingsViewModel.cs
  RelayCommand.cs

src/GlassMonitor.App/SettingsWindow.xaml / .xaml.cs

tools/GlassMonitor.Probe/
  EtwProbe.cs                   # --etw 诊断
  Phase2Tests.cs                # --phase2test 24 项自检

docs/PHASE2.md
docs/images/phase2-hud.png
```

### 2.2 修改文件

| 文件 | 修改 |
|---|---|
| `MetricKind.cs` | 新增 AverageFps/MinFps、网络、时长指标 |
| `MetricDefinition.cs` | 新增 Network/GameTime 分类 |
| `MetricCatalog.cs` | 新指标范围/单位/分类 |
| `SensorHub.cs` | 历史容量 180 → 3000（5 分钟 × 100ms） |
| `Providers.csproj` | 增加 `Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2` |
| `App.csproj` | `UseWindowsForms`、移除 WinForms 隐式 using、WFO0003 抑制 |
| `App.xaml` | `ShutdownMode=OnExplicitShutdown`（托盘后台） |
| `App.xaml.cs` | 创建/释放 `AppServices`，启动异常兜底 |
| `MainWindow.xaml` | 导航启用、图表“展开”按钮、主题层、HUD 入口 |
| `MainWindow.xaml.cs` | HudManager/Tray/Settings/CLI/主题/关闭到托盘 |
| `MainViewModel.cs` | 订阅网络/FPS/时长/输入/设置，扩展属性 |
| `Sparkline.cs` | `GridOpacity` 可调 |
| `Probe.csproj` | TraceEvent 引用 |
| `Probe/Program.cs` | `--etw`、`--phase2test`、`--network` |
| `README.md` | Phase 2 入口与使用说明 |

### 2.3 合并步骤（从 Demo 1 升级）

1. **备份**当前可运行版本（源码 + `artifacts`）。
2. 将上面“新增文件”复制到相同相对路径。
3. 用本仓库的 `GlassMonitor.App.csproj`、`GlassMonitor.Providers.csproj`、`GlassMonitor.Probe.csproj` 覆盖旧文件（或只合并其中 PackageReference / UseWindowsForms）。
4. 合并 `MetricKind/MetricCatalog/MetricDefinition/SensorHub/Sparkline/App.xaml/MainWindow` 的修改；确认 `App.xaml` 的 `ShutdownMode` 为 `OnExplicitShutdown`，否则托盘关闭窗口会退出。
5. `dotnet restore`：会新增 TraceEvent 及其依赖。
6. `dotnet build GlassMonitor.sln -c Debug`。
7. 先跑 `GlassMonitor.Probe.exe --phase2test`，再启动主程序。
8. 若只想直接用成品，解压 `GlassMonitor-demo2-source.zip` 覆盖空目录即可，不需要手工合并。

---

## 3. 数据流与模块关系

```text
AppServices
 ├─ MonitoringService(SensorHub)  → CPU/GPU/内存/风扇（Phase 1）
 ├─ NetworkMonitor                → 延迟/丢包/上下行
 ├─ EtwFrameMonitor               → FPS/帧时间/1%/0.1% Low
 ├─ GameTimeService               → 本次/今日/累计时长
 ├─ GameProcessWatcher            → 绑定进程/前台状态/自动预设
 ├─ InputMonitor + RawInputWheel  → 按键/滚轮状态
 ├─ AlertService                  → 阈值/等级/日志
 └─ TelemetryLogService           → 缓存/CSV
        │
        ▼
MainViewModel（UI 线程映射）
 ├─ 主窗口数字/曲线/传感器矩阵
 ├─ SettingsWindow（设置 + 实时预览）
 ├─ ChartsWindow（可配置曲线）
 └─ HudManager
      ├─ HudOverlayWindow（游戏内覆盖层）
      └─ HudPreviewWindow（桌面预览/拖动定位）
```

- 所有服务读取失败都返回空值/错误文本，不抛出到 UI。
- ETW 只在检测到绑定游戏时启动；退出/进程结束立即 `Stop + Dispose`。
- 配置写入使用临时文件 + Move；损坏文件备份到 `settings.corrupt-*.json`。

---

## 4. 配置说明

### 4.1 路径

| 内容 | 路径 |
|---|---|
| 主配置 | `%LOCALAPPDATA%\GlassMonitor\settings.json` |
| 时长 | `%LOCALAPPDATA%\GlassMonitor\gametime.json` |
| 告警日志 | `%LOCALAPPDATA%\GlassMonitor\logs\alerts-yyyyMMdd.jsonl` |
| 监控缓存 | `%LOCALAPPDATA%\GlassMonitor\telemetry-cache.jsonl` |
| 默认截图目录 | `%USERPROFILE%\Pictures\GlassMonitor`（可改） |

> 受限令牌/只读配置目录时，程序回退到 `%TEMP%\GlassMonitor`，保证能启动。

### 4.2 预设页

- **名称**：预设显示名。
- **绑定进程**：逗号分隔，例如 `javaw.exe, minecraft.exe`；可点“选择 exe…”从文件选择器加入。
- **仅游戏在前台时显示 HUD**：切后台隐藏覆盖层（不停止计时，计时由“后台暂停”控制）。
- **设为当前预设**：立即生效。
- **设为默认预设**：游戏退出/未绑定进程时回到此预设。
- **指标 DataGrid**：
  - 显示：是否加入 HUD；
  - 指标：内部枚举名；
  - 自定义标签：例如把 `GpuTemperature` 改成“显卡温度”；
  - 分组：同组会显示组标题；
  - 顺序：越小越靠前；也可用 ↑/↓；
  - 字号：0 表示继承外观字号；
  - 文字色/警告色/危险色：`#RRGGBB` 或 `#AARRGGBB`；
  - 单位：是否显示单位。
- **新建/复制/删除/导入/导出/重置内置**：立即写盘；导入会校验 JSON，损坏文件弹窗说明，不崩溃。

### 4.3 HUD 外观

| 设置 | 作用 |
|---|---|
| X/Y | 相对所选显示器左上角的 DIP 坐标 |
| 显示器 | 覆盖层/预览使用哪块屏 |
| 对齐 | Left/Center/Right；X 作为距锚点偏移 |
| 排列 | Vertical 逐行；Horizontal 行内横排 |
| 字体/字号/文字颜色 | 全局默认 |
| 背景颜色/透明度 | 玻璃背景；`ShowBackground` 可关 |
| 边框颜色/粗细/圆角/内边距/行距 | 卡片外观 |
| 紧凑模式 | 更小内边距/行距 |
| 显示背景/显示 FPS 曲线/吸附边缘 | 视觉与定位 |

### 4.4 按键 HUD

- **启用按键 HUD**：独立于主 HUD；关闭后即使主 HUD 开着也不显示按键。
- **X/Y/显示器/排列/紧凑**：与主 HUD 独立定位。
- **字体/字号/文字色/背景色/透明度/边框/圆角**：按键胶囊样式。
- **按下颜色/按下文字色**：高亮。
- **冷却 ms / 冷却淡出**：松开后短暂保留高亮，0 表示关闭。
- **显示鼠标左右键/滚轮**：单独开关。
- **DataGrid**：每个按键是否显示、标签、顺序。
- 采集方式：`GetAsyncKeyState` 轮询；滚轮用官方 Raw Input（`RIDEV_INPUTSINK`），**无全局 Hook**。

### 4.5 网络

- **启用网络监控**：总开关。
- **Ping 延迟 / 网卡吞吐**：可分别关闭。
- **Ping 目标**：IP/域名/游戏服务器；建议公共 DNS 或游戏登录服。
- **间隔/超时**：1–60s / 100–10000ms。
- **网卡**：自动会跳过 VPN/虚拟网卡；多网卡可手动选择。
- **预警/危险延迟、丢包阈值**：首次保存会创建告警规则；更细的闪烁/静默到“计时与告警”调整。
- **实时数据**：平均/最低/最高延迟、丢包、上下行、网卡名、错误原因。

> 有些游戏服务器屏蔽 ICMP，Ping 会显示 `--`/100% loss；这不是程序崩溃。安全替代是 ping 公共 DNS 或改用 TCP 探测（Phase 3）。

### 4.6 计时与告警

- **启用时长统计**：总开关。
- **切后台暂停计时**：默认开启；关闭则后台继续累计。
- **每日上限/提前提醒**：达到后 HUD 的游戏时长行变黄/红；上限只提示，不强制退出游戏。
- **游戏记录 DataGrid**：进程、累计秒、最近游玩。
- **重置选中游戏/清空全部**：持久化文件同步更新。
- **告警规则 DataGrid**：指标、启用、预警值、危险值、闪烁。
- **静默**：暂时不产生颜色/闪烁/日志，阈值配置保留。
- **告警闪烁/写日志**：全局开关。

### 4.7 图表与日志

- **刷新间隔**：100–2000ms；硬件驱动实际最低 250ms（避免过度轮询）。
- **历史长度**：10/30/60/300s。
- **网格/透明度**：曲线面板网格。
- **ChartSeries DataGrid**：FPS/GPU 温度/CPU 使用率/下载/延迟等，单曲线开关+颜色。
- **打开曲线面板**：可独立窗口查看/放大。
- **导出 CSV**：包含时间戳 + `MetricCatalog` 全部指标（含延迟、网速、时长）。
- **截图目录**：HUD 快照保存位置。
- **HUD 截图**：需要当前有可见预览/覆盖层。

### 4.8 系统与风险

- **启用游戏内透明覆盖层**：默认关闭；开启前请阅读风险说明。
- **窗口置顶/仅前台显示/安全桌面预览优先**。
- **HUD 显示器**：覆盖层所在屏。
- **开机自启**：写 HKCU Run（无需管理员）。
- **启动后最小化到托盘**、**关闭窗口时最小化到托盘**。
- **语言**：当前只有配置字段，界面优先中文；Phase 3 做资源化。
- **玻璃主题**：主题名、磨砂强度、亮度、强调色。DWM 模糊半径由系统控制，磨砂/亮度是近似。

---

## 5. 逐项测试流程

### 5.1 构建 / 自检

```powershell
dotnet restore
dotnet build GlassMonitor.sln -c Debug

.\tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --selftest
.\tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --phase2test
```

预期：

- `--selftest`：PASS 9 / FAIL 0；
- `--phase2test`：PASS 24 / FAIL 0（含配置导入、损坏回退、告警阈值、CSV、时长进程测试）。

### 5.2 按键 HUD

1. 启动主程序 → “悬浮 HUD”或“设置 → 按键 HUD”。
2. 勾选“启用按键 HUD”，选择 Minecraft 预设（WASD/Space/Shift/Ctrl/LMB/RMB）。
3. 点“打开桌面预览（可拖动定位）”，拖动按键条到目标位置，松开后自动吸附；关闭预览会保存。
4. 在预览窗口打开时按下 W/A/S/D/Space/Shift/Ctrl；对应键应高亮，松开后冷却淡出。
5. 滚动鼠标滚轮：滚轮↑/↓键短暂高亮；若没反应，看设置提示（Raw Input 被远程桌面/安全软件限制时会失败）。
6. 取消勾选某些按键（DataGrid 的“显示”），确认键帽消失。
7. 关闭“启用按键 HUD”，主 HUD 仍显示，但按键条隐藏（独立开关验证）。

**注意**：桌面预览是安全的；游戏内覆盖层才涉及反作弊风险，默认关闭。

### 5.3 预设自动加载

1. 设置 → 预设 → 新建一个“测试游戏”预设。
2. 绑定进程填 `notepad.exe`（或用“选择 exe…”选 `C:\Windows\System32\notepad.exe`）。
3. 勾选“仅游戏在前台时显示 HUD”，设 HUD 坐标到显眼位置。
4. 保存并应用；打开记事本。
5. 主窗口底部/预设名应切到“测试游戏”；若覆盖层已启用且“仅前台”，记事本前台时 HUD 出现；切到浏览器应隐藏。
6. 关闭记事本 → 自动回到“默认预设”（在预设页点“设为默认预设”可改）。
7. 导出该预设为 JSON；删除预设；再导入；检查名称/指标/绑定进程恢复。
8. 用文本编辑器把 JSON 改坏（删一个引号）再导入，应弹“导入失败”而不是崩溃。

### 5.4 温度告警（无真实高温时用内存阈值替代）

CPU/GPU 温度不方便人为加热，建议用**内存使用率**做确定性验证：

1. 设置 → 计时与告警 → 添加规则：指标 `MemoryUsage`，预警 `1`，危险 `2`，启用。
2. 保存并应用；HUD/主窗口内存指标应立即变红（因为当前内存 > 2%）。
3. 打开 `%LOCALAPPDATA%\GlassMonitor\logs\alerts-yyyyMMdd.jsonl`（或 `%TEMP%\GlassMonitor\logs`），应看到一条 MemoryUsage/Danger 记录。
4. 勾选“临时静默”，保存；颜色/闪烁/日志应停止；取消静默后恢复。
5. 把规则改回 MemoryUsage 95/99，确认不再误报。

温度本身可把 CPU 温度预警设为 1/2（只要 LHM 有温度）做同样验证。

### 5.5 Ping 延迟

1. 设置 → 网络：目标 `223.5.5.5`（阿里 DNS）或本地网关。
2. 间隔 1s、超时 1000ms；保存。
3. 设置页实时网络数据显示平均/最低/最高/丢包；HUD 加 `NetworkLatency`/`PacketLoss` 指标。
4. 若显示 `--` 且错误是 ICMP 失败：说明网络/安全策略屏蔽 ICMP；换目标或等 Phase 3 TCP 探测。
5. 拔网线/禁用网卡再恢复，确认不崩溃、错误文本更新。

### 5.6 网速

1. 网络页选择真实“以太网/Wi-Fi”网卡（不要选 VPN/虚拟网卡）。
2. 下载一个大文件/更新游戏；下行的 B/s、KB/s、MB/s 应变化。
3. HUD 加 `DownloadSpeed`/`UploadSpeed`；确认单位自动。
4. 手动选一个错误的虚拟网卡，确认仍是 0 或错误提示；切回自动选择恢复。

### 5.7 游戏计时

1. 绑定 `notepad.exe` 的预设设为当前；打开记事本。
2. HUD/设置页“本次时长”开始增长；“今日/累计”包含本次。
3. 切到后台：默认“后台暂停”应停止增长；取消该选项后应继续。
4. 关闭记事本；记录写入 `gametime.json`。
5. 重启程序，设置 → 计时与告警，累计时长仍在。
6. 点“重置选中游戏”/“清空全部时长”，确认记录归零。
7. 把每日上限设为 1 分钟、提醒设为 0，玩 1 分钟后游戏时长行变红（只提示）。

### 5.8 图表/CSV

1. 设置 → 图表与日志：刷新 500ms、历史 60s、显示网格、透明度 0.1。
2. ChartSeries 勾选 FPS/GPU 温度/CPU 使用率/下载/延迟，改颜色。
3. 点“打开曲线面板”；曲线应按颜色显示，网格透明度变化。
4. 点“导出 CSV”，用 Excel 打开，确认列包含 FrameRate、NetworkLatency、DownloadSpeed、GameTime 等。
5. 让程序运行几分钟后直接结束进程（任务管理器），检查 `telemetry-cache.jsonl` 有最近数据（最多丢 2s）。

### 5.9 托盘/自启/截图

1. 关闭主窗口：应隐藏到托盘（默认开启），监控继续。
2. 右键托盘：打开主界面、显示/隐藏 HUD、HUD 截图、切换预设、游戏时长、打开设置、导出日志、退出。
3. 设置 → 系统与风险：勾选“开机自启”，保存；检查注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 有 `GlassMonitor`。
4. 勾选“启动后最小化到托盘”，注销/重启（或手动运行 `GlassMonitor.exe --minimized`）验证。
5. 打开桌面预览 → 托盘“HUD 截图”，检查 `Pictures\GlassMonitor\HUD-*.png`。
6. 从托盘退出，确认进程结束、时长/缓存已保存。

### 5.10 主题/多屏/DPI

1. 设置 → 系统与风险：亮度 80/120、磨砂 30/90，观察玻璃背景变化（DWM 模糊半径不变，属预期）。
2. 多显示器：在 HUD 外观/按键 HUD/覆盖层分别选择显示器，确认坐标相对各自屏幕。
3. 125%/150% 缩放：HUD 文字不应明显模糊；位置以 DIP 保存，跨 DPI 可能需重新微调。

---

## 6. 已知限制

1. **ETW 帧率未在本测试沙箱验证**：沙箱令牌无管理员 ETW 权限，`--etw` 返回 Access Denied；代码已做异常降级。需要在正常提权的桌面/游戏上验证事件 ID 178 是否持续出现。
2. **独占全屏**：普通 TOPMOST 透明窗口不能覆盖；只支持无边框/窗口化。不要为此做注入/Hook。
3. **反作弊**：覆盖层可能被部分反作弊判定为可疑；默认关闭并提供桌面预览。ETW/LHM 也可能被安全软件拦截。
4. **LHM 内核驱动**：HVCI/易受攻击驱动阻止列表/安全软件会拦截；CPU 温度/风扇 N/A。程序不绕过。
5. **ETW 事件量**：DxgKrnl Verbose 全量开启，事件量较大；只在绑定游戏时启动，退出即停。后续应用事件 ID 过滤/更精细 keyword。
6. **帧生成**：DLSS/FSR Frame Generation 会计入 Presented FPS，可能高于真实渲染帧。
7. **Ping**：只支持 ICMP；服务器屏蔽 ICMP 时无延迟。Phase 3 加 TCP/HTTP 探测。
8. **网速**：.NET `NetworkInterface` 只提供 IPv4 统计；IPv6 流量可能不计入。自动模式会跳过 VPN/虚拟网卡。
9. **按键**：`GetAsyncKeyState` 轮询看到的是系统键状态；某些全屏/独占/受保护输入可能不更新。滚轮依赖 Raw Input，远程桌面/安全桌面可能失败。
10. **游戏时长**：按进程名匹配，不区分同一 exe 的多开窗口；绑定 `javaw.exe` 这类通用进程会误计。
11. **拖拽排序**：当前用 ↑/↓ 按钮，不是拖拽；功能等价且更稳定。
12. **颜色选择**：使用 `#RRGGBB` 文本输入，没有调色板。
13. **语言**：只有配置字段与中文界面，尚未做资源化。
14. **主题磨砂强度**：DWM 模糊半径不可调，设置是背景透明度近似。
15. **权限提示**：清单使用 requireAdministrator，UAC 由 Windows 弹出；没有额外的自定义说明窗口。

---

## 7. 风险评估

| 功能 | 风险 | 当前缓解 |
|---|---|---|
| 游戏内覆盖层 | 反作弊可能把 TOPMOST 透明窗视为可疑；独占全屏无效 | 默认关闭；桌面预览；不注入/不 Hook；设置里红字风险提示 |
| 按键采集 | 全局 Hook 风险高；Raw Input 也可能被某些反作弊关注 | 不使用 Hook；键盘用 `GetAsyncKeyState`；滚轮用官方 Raw Input；可完全关闭按键 HUD |
| ETW 帧率 | 需要管理员；事件量较大；少数受保护进程无事件 | 只在游戏运行时启动；异常降级；不注入；文档标注实验性 |
| LHM 驱动 | 内核驱动可能被拦截/标记 | 只读；失败显示 N/A；不绕过 HVCI |
| 网络 Ping | 低风险；ICMP 可能被屏蔽 | 可关闭；错误文本；Phase 3 TCP |
| 进程监听 | 低风险；只读进程名/标题 | 不读游戏内存、不注入 |

**安全替代方案**：桌面预览窗口 / 第二块屏幕 / 无边框窗口游戏 + 普通覆盖层。  
如果目标游戏反作弊严格，建议关闭覆盖层，只保留主窗口或桌面预览。

---

## 8. Phase 3 可选功能清单（含难度）

| 功能 | 难度 | 说明 |
|---|---|---|
| TCP/HTTP 延迟探测 | 低 | ICMP 被屏蔽时替代；`TcpClient.ConnectAsync` 计时 |
| AMD ADLX / Intel IGCL Provider | 中高 | 需要引入官方 SDK，COM/原生 DLL 打包 |
| 多 GPU/笔记本 iGPU 选择 | 中 | NVML device 枚举 + LUID/进程适配器匹配 |
| LHM 传感器手动映射 | 中 | 允许把 “Fan #2” 指定为 CPU 风扇 |
| 拖拽排序指标 | 中低 | WPF DragDrop/InsertionAdorner |
| 颜色选择器/主题编辑器 | 中 | 自绘 HSV 面板或第三方 ColorPicker |
| 动画/更精致的 HUD | 中 | Direct2D 或 WPF 动画；注意游戏内性能 |
| 预设按窗口标题/Steam AppID 匹配 | 中 | 进程 + 标题 + Steam 库解析 |
| 游戏库/自动封面 | 中 | 扫描 Steam/Epic 库 |
| 自动更新 | 中 | 签名/版本清单/下载器 |
| 云同步配置 | 中 | 用户账号/加密上传 |
| 本地化资源 | 低 | `.resx` / JSON 语言包 |
| 插件 SDK（自定义数据源） | 高 | 接口版本化、加载隔离、崩溃隔离 |
| 真正独占全屏覆盖 | 极高/不建议 | 需要注入/DXGI Hook，违反本项目安全边界 |
| FPS 与 PresentMon 对齐/帧生成区分 | 高 | Present 去重、swapchain、FG 标记，需要实机验证 |
| 性能计数器/功耗只读 | 中 | LHM 部分支持；需要按硬件验证 |

---

## 9. 本次实测结果

| 项目 | 结果 |
|---|---|
| Debug/Release 构建 | 0 warning / 0 error |
| `--phase2test` | PASS 24 / FAIL 0 |
| 游戏计时 | 用 notepad 真实进程验证启动/累计/退出/持久化 |
| 配置导入导出/损坏回退 | 通过 |
| 告警阈值/静默/日志 | 通过 |
| 网速 | 真实以太网约 7 KB/s 下行、70 KB/s 上行（空闲流量） |
| Ping | 沙箱网络屏蔽 ICMP，程序正确显示 `--`/100% loss，不崩溃 |
| HUD 渲染/拖动/截图 | 通过（见上方截图） |
| 设置/曲线/托盘 | 窗口创建与交互通过 |
| ETW FPS | **未验证**：沙箱无管理员 ETW 权限，代码已降级 |

> 建议你在正常提权的桌面环境补测：ETW 帧率、游戏内覆盖层、按键实际高亮、CPU 温度。
