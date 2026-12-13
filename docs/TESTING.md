# 测试手册（Demo 1）

## 0. 前置

- Windows 10/11 x64
- .NET 10 SDK
- 管理员权限
- NVIDIA 驱动（可选，但建议；否则 GPU 走 LHM 兜底）

---

## 1. 编译测试

```powershell
dotnet restore
dotnet build GlassMonitor.sln -c Debug
```

期望：`0 个警告，0 个错误`。

Release：

```powershell
dotnet build GlassMonitor.sln -c Release
```

---

## 2. 核心逻辑自检（不需要硬件）

```powershell
.\tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --selftest
```

覆盖：

1. 负温度拒绝；
2. 150% 使用率拒绝；
3. NaN 拒绝；
4. 温度尖刺 `99°C` 被中位数压回约 `50°C`；
5. `HistoryBuffer` 环形覆盖顺序；
6. 多 Provider 同指标时先注册者优先；
7. 指标来源标记；
8. 后注册 Provider 补缺口；
9. 缺失指标返回 `null` 而不是 0。

期望：`PASS 9 / FAIL 0`，进程退出码 0。

---

## 3. 真实硬件读取

```powershell
.\tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe
```

检查：

- NVML / LHM / Win32 四个 Provider 的 OK/FAIL；
- 连续 8 帧数值是否稳定；
- GPU 数据与 `nvidia-smi` 对比：

```powershell
nvidia-smi --query-gpu=utilization.gpu,temperature.gpu,memory.used,fan.speed --format=csv
```

允许 1 秒采样差；显存单位换算：`MiB = MB`（本工具按 1024×1024 换算）。

### 传感器转储

```powershell
.\tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --dump
```

用于确认：

- CPU 是否有 `CPU Package` / `Core (Tctl/Tdie)`；
- 主板是否有 `Fan` 传感器；
- GPU 的 `Control GPU Fan` 与 `Fan GPU Fan` 区别。

---

## 4. 主窗口

```powershell
Start-Process .\src\GlassMonitor.App\bin\Debug\net10.0-windows\GlassMonitor.exe -Verb RunAs
```

检查清单：

- [ ] UAC 提示出现（正常双击）；
- [ ] 窗口无边框、圆角、暗色玻璃；
- [ ] CPU/GPU/内存数字每秒变化；
- [ ] 三张卡片曲线持续滚动；
- [ ] 拖动顶部可移动；
- [ ] 拖动边缘可缩放；
- [ ] 右上角最小化/关闭正常；
- [ ] 底部状态栏显示数据源、版本、权限诊断、模糊模式；
- [ ] 鼠标悬停 CPU 温度胶囊有 tooltip；
- [ ] 关闭后进程退出（任务管理器无残留）。

---

## 5. CPU 温度专项

1. 以**完整管理员**启动（右键 → 以管理员身份运行；或 `Start-Process -Verb RunAs`）；
2. 状态栏应显示 `管理员 · 温度传感器就绪`；
3. CPU 卡片温度胶囊应显示 `xx °C`，传感器矩阵 `CPU 温度` 应有数值；
4. 用 AIDA64 / HWiNFO / BIOS 交叉对比，允许几度差异（不同传感器：Package vs Core Max）。

如果显示 `N/A`：

- 状态栏是 `管理员令牌受限` → 令牌缺 `SeLoadDriverPrivilege`；
- 状态栏是 `管理员 · ...` 但仍无温度 → HVCI/驱动阻止列表/安全软件拦截，见 `COMPATIBILITY.md`；
- 运行 `--dump` 看 LHM 是否枚举到 `Temperature` 传感器但 `Value=--`。

**不要**为了测试关闭 HVCI 或卸载安全软件；在受控测试机上自行决定。

---

## 6. 异常值过滤验证

运行 `--selftest` 即可，不需要制造真实故障。

如果想做集成验证：

- 在 GPU 空闲/满载之间切换（运行 3D 负载），温度应平滑上升，不应出现单帧 0 或 200；
- 睡眠/唤醒后，第一帧异常值应被丢弃，曲线不应出现垂直掉到 0 的尖刺。

---

## 7. 玻璃效果验证

- Win11：状态栏 `Windows 11 Acrylic`；窗口后面放一张高对比图片，应该能看到模糊而不是清晰穿透；
- Win10：`Acrylic（兼容模式）`；
- 远程桌面/虚拟机可能不支持 DWM 模糊，会显示 `暗色玻璃（无系统模糊）`，属预期降级。

---

## 8. 发布包测试

```powershell
dotnet publish src\GlassMonitor.App\GlassMonitor.App.csproj `
  -c Release -r win-x64 --self-contained false `
  -o artifacts\GlassMonitor
```

在一台**没有 SDK、只装 .NET 10 Desktop Runtime** 的机器上运行 `GlassMonitor.exe`：

- 应正常启动；
- 应弹出 UAC；
- 硬件读取与开发机一致。

自包含版本在干净机器上无需装 .NET，但体积更大。

---

## 9. 常见失败

| 现象 | 原因 | 处理 |
|---|---|---|
| 启动报 side-by-side 配置错误 | app.manifest 含无效 assemblyIdentity/兼容性节点 | 本项目已简化 manifest；不要随意加回 |
| CPU 温度 N/A | 令牌缺 SeLoadDriverPrivilege / HVCI | 看状态栏与 `whoami /priv` |
| GPU 全 N/A | 无 NVIDIA 卡 / 驱动未装 / dGPU 休眠 | 装驱动；笔记本切独显模式 |
| 系统风扇 `--` | 主板不支持 SuperIO/EC | 正常，后续加 OEM 插件 |
| 窗口全黑/透明 | DWM 组合被禁用 / 远程桌面 | 检查 `WindowEffects` 返回值；功能不受影响 |
| `dotnet restore` 失败 | 网络/NuGet 源 | 配置镜像或代理；只需 1 个包 |
| 无法加载 LHM 驱动 | 安全软件拦截 | 添加信任或接受降级，不绕过 |

---

## 10. 回归清单（每次改动后）

- [ ] `dotnet build` 0 warning / 0 error
- [ ] `--selftest` 9/9
- [ ] 探针 4 个 Provider 状态符合预期
- [ ] 主窗口 1 分钟不崩、不泄漏（任务管理器内存稳定）
- [ ] 关闭窗口后进程退出
- [ ] CPU/GPU/RAM 至少各有一项真实读数
- [ ] 状态栏诊断与实际权限一致
