# 架构说明（Demo 1）

## 1. 数据流

```text
┌──────────────────┐
│  NvmlProvider    │  NVIDIA 官方 NVML：GPU 使用率/温度/显存/风扇
├──────────────────┤
│  LhmProvider     │  CPU 温度/风扇、主板风扇、GPU 兜底
├──────────────────┤
│  SystemMemory    │  GlobalMemoryStatusEx：内存
├──────────────────┤
│  CpuUsage        │  GetSystemTimes：CPU 占用兜底
└────────┬─────────┘
         │  IReadOnlyDictionary<MetricKind,double>
         ▼
┌─────────────────────────────────────────────┐
│ SensorHub                                   │
│  1. 按注册顺序合并（先注册者优先）          │
│  2. ValueSanitizer：范围校验 + 防尖刺       │
│  3. HistoryBuffer：每个指标 180 点         │
│  4. 生成不可变 MonitorFrame                 │
└────────┬────────────────────────────────────┘
         │  MonitorFrame（快照 + 历史）
         ▼
┌─────────────────────────────────────────────┐
│ MonitoringService                           │
│  Task.Run 后台循环，默认 1s                  │
└────────┬────────────────────────────────────┘
         │  event FrameReady
         ▼
┌─────────────────────────────────────────────┐
│ MainViewModel（Dispatcher 切回 UI 线程）    │
│  数字 / 百分比 / 曲线数组 / 状态提示        │
└────────┬────────────────────────────────────┘
         ▼
┌─────────────────────────────────────────────┐
│ WPF：MainWindow + Sparkline + Glass 样式    │
└─────────────────────────────────────────────┘
```

**关键原则**：UI 不知道数据来自 NVML 还是 LHM；Provider 不知道 UI 的存在。  
新增数据源只需要实现 `IHardwareProvider` 并注册到 `SensorHub`，不需要改 UI。

---

## 2. 模块职责

### GlassMonitor.Core

| 文件 | 职责 |
|---|---|
| `MetricKind` | 所有指标的唯一枚举 |
| `MetricDefinition` | 显示名、单位、合法范围、小数位、尖刺阈值 |
| `MetricCatalog` | 指标元数据注册表；范围同时是异常值第一道过滤器 |
| `HardwareSnapshot` | 某一时刻的不可变读数；缺失 = 字典中不存在 |
| `MonitorFrame` | 快照 + 每个指标的历史数组 |
| `HistoryBuffer` | 定长环形缓冲，NaN 表示该时刻缺失 |
| `ValueSanitizer` | NaN/Infinity/范围过滤 + 5 点中位数防尖刺 |
| `IHardwareProvider` | 数据源契约：Initialize / Poll / Dispose |
| `CpuUsageProvider` | `GetSystemTimes` 差分；不需要管理员 |
| `SystemMemoryProvider` | `GlobalMemoryStatusEx`；不需要管理员 |
| `SensorHub` | 合并、过滤、历史、快照 |
| `MonitoringService` | 初始化 + 后台采样循环 + 事件 |

### GlassMonitor.Providers

| 文件 | 职责 |
|---|---|
| `NvmlNative` | `nvml.dll` 只读函数 P/Invoke；包含 v1/v2 入口回退 |
| `NvmlProvider` | device 0 的 GPU 遥测；风扇/显存不支持时自动停用对应查询 |
| `LhmProvider` | 创建 `Computer`、递归 `Update()`、缓存传感器引用、映射指标 |
| `LhmProvider.FindCpuTemperature` | 按 `Package → Tctl/Tdie → Core Max → Core` 评分选温度 |
| `LhmProvider.FindFans` | 只在非 GPU 硬件上找风扇，避免把 GPU 风扇当系统风扇 |

### GlassMonitor.App

| 文件 | 职责 |
|---|---|
| `MainWindow` | 无边框窗口、拖拽、最小化/关闭、初始化传感器 |
| `WindowEffects` | Win11 DWM Acrylic；Win10 `SetWindowCompositionAttribute` 兼容；失败降级 |
| `PrivilegeProbe` | 检测管理员 + `SeLoadDriverPrivilege` |
| `MainViewModel` | 把 `MonitorFrame` 映射为可绑定属性，不直接调硬件 API |
| `Sparkline` | 自绘双序列曲线，支持 NaN 断点、渐变填充、网格、光晕 |
| `Theme.xaml` / `Controls.xaml` | 暗色玻璃设计令牌与控件模板 |

### tools/GlassMonitor.Probe

- 真实硬件读取探针（和主程序共用 Provider）；
- `--dump`：打印 LHM 枚举的硬件/传感器树；
- `--selftest`：无硬件依赖的 9 项核心逻辑自检；
- `--out <file>`：输出到文件，便于自动化。

---

## 3. 线程模型

```text
UI 线程
  MainWindow ctor → MainViewModel ctor（只创建对象，不碰硬件）
  Loaded → MonitoringService.StartAsync
                 │
                 ├─ Task.Run(SensorHub.Initialize)   // LHM 加载驱动可能 1-3s
                 └─ Task.Run(LoopAsync)              // 每秒 Poll
                          │
                          └─ FrameReady 事件（线程池线程）
                                   │
                                   └─ Dispatcher.BeginInvoke → ApplyFrame（UI 线程）
```

- LHM `Computer` 不是线程安全的，因此 `SensorHub.Poll()` 用 `_gate` 串行化；当前只有一个采样线程。
- UI 线程永远不调用 `Computer.Update()` 或 NVML，避免驱动阻塞造成界面卡死。
- 关闭窗口时先取消采样循环，再 `SensorHub.Dispose()` 释放 LHM/NVML。

---

## 4. 异常值过滤

两道防线：

1. **物理范围**（`MetricCatalog`）
   - CPU 温度：1–115 °C
   - GPU 温度：1–110 °C
   - 使用率：0–100 %
   - 风扇：0–8000 RPM / 0–100 %
   - 显存/内存：0–上限
   - 温度 ≤ 0.1 直接判为驱动未就绪，不用 0°C 污染曲线。

2. **滑动中位数防尖刺**（`ValueSanitizer`）
   - 只对温度、风扇启用，窗口 5 点；
   - 新值偏离中位数超过阈值（温度 12 °C、风扇 1500 RPM / 35%）时，用中位数代替；
   - 持续的真实变化会在 2-3 帧后进入窗口，不会被永久压住。

缺失值用 `double.NaN` 进入历史，`Sparkline` 遇到 NaN 会断开线段，而不是画到 0。

---

## 5. UI 分层与玻璃效果

```text
DWM Acrylic（桌面模糊）
  └─ WindowTintBrush（深色半透明渐变，保证文字可读）
       └─ 玻璃卡片（#1CFFFFFF → #0BFFFFFF 渐变 + 1px 高光边框）
            └─ 内容（数字 / 曲线 / 状态）
```

- `WindowStyle=None` + `WindowChrome`：保留边缘缩放和 DWM 阴影；
- `CompositionTarget.BackgroundColor=Transparent`：让 WPF 合成背景透明；
- Win11：`DWMWA_SYSTEMBACKDROP_TYPE = DWMSBT_TRANSIENTWINDOW`；
- Win10：`SetWindowCompositionAttribute` + `ACCENT_ENABLE_ACRYLICBLURBEHIND`；
- 两者都失败：保留暗色半透明卡片，不影响任何功能。

---

## 6. 如何扩展

### 新增一个指标

1. `MetricKind` 加枚举；
2. `MetricCatalog` 加范围/单位/小数位；
3. 在某个 Provider 的 `Poll()` 里返回该指标；
4. UI 里加卡片/行/绑定。

不需要改 `SensorHub` / `MonitoringService`。

### 新增一个 Provider（例如 ADLX / IGCL）

```csharp
public sealed class AdlxProvider : IHardwareProvider
{
    public string Name => "ADLX (AMD)";
    public bool IsAvailable { get; private set; }
    public string? LastError { get; private set; }

    public void Initialize() { /* 加载 SDK、创建 GPU */ }
    public IReadOnlyDictionary<MetricKind, double> Poll() { /* 只读查询 */ }
    public void Dispose() { /* 释放 SDK */ }
}
```

在 `MainViewModel` 构造 `SensorHub` 时按优先级注册：

```csharp
new SensorHub(new IHardwareProvider[]
{
    new AdlxProvider(),      // 先注册，AMD 卡优先
    new NvmlProvider(),      // NVIDIA
    new LhmProvider(),       // 温度/风扇/兜底
    new SystemMemoryProvider(),
    new CpuUsageProvider(),
});
```

### 接入 ETW 帧率（Phase 2）

- 新增 `GlassMonitor.Providers/Etw/`，实现 `IHardwareProvider` 或独立的 `IFrameSource`；
- 帧率是“按进程”的，而当前 `SensorHub` 是全局的，建议为 FPS 单独建 `FrameMonitorService`，再合并进 `MonitorFrame`；
- 不要把 ETW 会话放在 UI 线程；实时会话需要管理员权限。

### 接入 HUD（Phase 3）

- `MainWindow` 保持普通窗口；HUD 用独立的 `HudWindow`：
  - `WindowStyle=None`、`AllowsTransparency=True`（或分层窗口 + Direct2D）
  - `Topmost=True`
  - `ShowInTaskbar=False`
  - `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`
- HUD 渲染复用 `Sparkline` 和 `MetricCatalog`，不要复制采样逻辑。

---

## 7. 已知设计取舍

- **统一采样 1s**：CPU/GPU 驱动读取有开销，1s 足够监控；ETW FPS 会单独用更高频率。
- **全局指标而非按进程**：Demo 1 只做整机；游戏进程绑定在 Phase 2/5。
- **固定 NVML device 0**：多卡/双显笔记本后续加选择器。
- **暗色单主题**：Demo 1 先固定暗色；后续加主题切换。
- **WPF 而非 WinUI 3**：无 Windows App SDK 依赖，单 exe 部署简单；Acrylic 通过 DWM 实现。
