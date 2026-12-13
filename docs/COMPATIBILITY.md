# 兼容性说明

本文覆盖 Demo 1 的硬件读取，以及后续 ETW 帧率 / HUD 阶段已经确定的设计约束。

---

## 1. 实测矩阵

| 项目 | 环境 | 结果 |
|---|---|---|
| Windows 11 26200 | 桌面 | 通过；DWM Acrylic |
| Intel i5-9600KF | ASUS B360M | CPU 占用正常；温度受测试令牌限制 |
| NVIDIA GTX 1650 4GB | 驱动 32.0.15.9186 | NVML 全部通过 |
| 16 GB RAM | — | 通过 |
| Windows 10 | 未实测 | 代码有 Acrylic 兼容回退；需实机验证 |
| AMD / Intel 显卡 | 未实测 | LHM 兜底路径已实现，ADLX/IGCL 未接入 |
| 笔记本 / OEM | 未实测 | 见下文处理方案 |

---

## 2. 笔记本双显卡（Optimus / MUX）

### 现象

- NVML 只枚举 NVIDIA dGPU；Optimus 省电模式下 dGPU 可能被断电，`nvmlInit` 成功但 `nvmlDeviceGetHandleByIndex` 失败；
- 游戏实际跑在 iGPU 时，NVML 读数会显得“没负载”；
- 部分笔记本 NVML 不暴露风扇（`NVML_ERROR_NOT_SUPPORTED`）。

### 当前处理

- NVML 失败不影响 CPU/内存；
- GPU 指标由 LHM 兜底，但 LHM 选择“第一个 GPU”，可能选到 iGPU；
- 风扇不支持时隐藏（显示 `--`），不伪造 0；
- 状态栏只显示可用数据源。

### 后续方案

1. 设置里增加“GPU 选择”：自动 / 独显 / 核显；
2. 按 `nvmlDeviceGetPciInfo` 与游戏进程的 adapter LUID 匹配；
3. dGPU 休眠时定时重试 `nvmlInit` / `GetHandle`；
4. 混合输出（MUX）切换后重新枚举。

---

## 3. OEM 主板 / 风扇

### 现象

- 品牌机/笔记本的 SuperIO 或 EC 不按标准寄存器暴露；
- LHM 可能只看到 `Fan #1 = 0`，或完全看不到；
- 某些主板风扇单位是 %，不是 RPM。

### 当前处理

- `LhmProvider` 只在主板/EC/控制器硬件上找风扇，跳过 GPU；
- 0 RPM 是合法值（风扇停转），保留 0；
- 没有传感器时 `--`；
- CPU 风扇与系统风扇分开：名称含 `CPU` 的进 `CpuFanRpm`，其余进 `SystemFanRpm`。

### 后续方案

- 允许用户在设置里手动把某个 LHM 传感器映射为“CPU 风扇”；
- 为常见 OEM（联想/戴尔/惠普/华硕）增加 WMI/EC 只读插件；
- 单位自动识别：>100 视为 RPM，0–100 视为 %。

---

## 4. HVCI / 易受攻击驱动阻止列表

### 现象

Windows 11 默认开启内存完整性（HVCI）时，WinRing0 一类内核驱动可能被拦截，LHM 无法读 MSR / SuperIO：

- CPU 温度全部为空；
- 主板风扇为空；
- LHM 自身仍可用（CPU 占用通过性能计数器）。

### 当前处理

- 不绕过 HVCI，不关闭内存完整性，不加载未签名驱动；
- `PrivilegeProbe` 检测 `SeLoadDriverPrivilege`；
- UI 明确显示 `N/A` / `--`，tooltip 解释原因；
- 状态栏显示“管理员令牌受限 · 内核驱动未加载”。

### 后续方案

- 增加 `MSAcpi_ThermalZoneTemperature` 只读兜底，但 UI 必须标注“ACPI 热区（近似）”，不能冒充 CPU Package；
- 检测 HVCI 状态并在设置页显示诊断；
- 如果用户接受，可引导其自行关闭内存完整性（不代劳、不静默修改）。

---

## 5. 管理员令牌被过滤

### 现象

`WindowsPrincipal.IsInRole(Administrator) == true`，但进程令牌缺少 `SeLoadDriverPrivilege`（常见于受限启动器、部分远程会话、安全软件、本项目的开发沙箱）。

### 当前处理

- 启动清单 `requireAdministrator`，正常双击会 UAC 提权；
- `PrivilegeProbe` 检查权限是否在令牌中；
- 缺权限时 CPU 温度 `N/A`，其余指标正常；
- 状态栏给出“管理员令牌受限”。

### 排查

```powershell
whoami /priv
```

正常提升后的管理员应能看到 `SeLoadDriverPrivilege`。如果只有 `SeChangeNotifyPrivilege`，说明令牌被过滤，需要换一个正常的提权方式（例如重新登录、检查组策略/安全软件）。

---

## 6. Windows 10 玻璃效果

| 系统 | 方案 | 状态栏文案 |
|---|---|---|
| Win11 22H2+ | DWM `DWMWA_SYSTEMBACKDROP_TYPE = 3`（Acrylic） | `Windows 11 Acrylic` |
| Win10 1809+ | `SetWindowCompositionAttribute` + Acrylic | `Acrylic（兼容模式）` |
| 都不支持 | 暗色半透明卡片 | `暗色玻璃（无系统模糊）` |

Windows 10 的兼容 API 属于未公开壳层接口，但只影响窗口外观，不触碰游戏/硬件；失败会自动降级。

---

## 7. 多显卡 / 多显示器

- 当前 NVML 固定 device 0；
- LHM 选择第一个 GPU；
- 多显示器下窗口 `CenterScreen` 只在主屏居中；HUD 阶段需要 `PerMonitorV2` + 工作区计算；
- 后续增加 GPU 选择与每显示器 HUD 配置。

---

## 8. ETW 帧率（Phase 2 设计约束）

这部分尚未实现，但方案已经确定，避免走 Hook 路线。

### 数据源

- `Microsoft-Windows-DxgKrnl` 的 Present 事件；
- `Microsoft-Windows-DXGI` / `Microsoft-Windows-D3D9` 的 Present 事件；
- 通过 `ProcessId`、`SwapChainAddress` 等字段关联进程与交换链。

### 准确性风险

| 风险 | 影响 | 处理 |
|---|---|---|
| DXGI 与 DxgKrnl 对同一帧各报一次 | FPS 翻倍 | 按 swapchain + 时间窗口去重 |
| 帧生成（DLSS FG / FSR FG） | Presented 帧数大于渲染帧数 | UI 明确标注 `Presented FPS`，另算 `Render FPS`（若事件可区分） |
| 独占全屏 | 覆盖层/HUD 无法显示 | 推荐无边框窗口；HUD 阶段给出提示 |
| VRR / 高刷 | 瞬时 FPS 波动大 | 用帧时间数组统计，不用固定窗口计数 |
| Alt-Tab / 最小化 | 没有 Present 事件 | 超时清零，避免显示陈旧 FPS |
| 多进程同时 Present | 桌面合成器也 Present | 只统计目标 PID；排除 `dwm.exe` |

### 1% Low / 0.1% Low

- 保存最近 N 帧的帧时间（例如 1000 帧）；
- 升序排序，取第 99% / 99.9% 分位的帧时间；
- `Low FPS = 1000 / 该帧时间(ms)`；
- 不要用“平均帧时间”反推 Low。

### 反作弊

- ETW 是系统级只读事件，不注入、不修改游戏内存、不 Hook `Present`；
- 仍需在目标游戏的反作弊 policy 下自行确认；
- 本项目不会提供任何隐藏/绕过检测的功能。

---

## 9. 已知限制（Demo 1）

- 没有 ETW FPS / HUD / 按键 / 托盘 / 配置 / 日志导出（按阶段交付）。
- CPU 温度依赖 LHM 驱动；HVCI/安全软件可能拦截。
- AMD/Intel GPU 没有直接接 ADLX/IGCL，只能走 LHM。
- 只支持 x64。
- 暗色单主题。
- 采样频率固定 1s（可在 `MonitoringService.Interval` 调整）。
