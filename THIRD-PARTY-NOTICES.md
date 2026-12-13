# Third-party notices

GlassTunnel 使用以下第三方组件，均通过官方 NuGet / 驱动接口分发：

| 组件 | 用途 | 许可证 |
|---|---|---|
| [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | CPU / GPU / 主板传感器读取 | MPL-2.0 |
| [Microsoft.Diagnostics.Tracing.TraceEvent](https://github.com/microsoft/perfview) | ETW Present 事件（帧率） | MIT |
| [NVIDIA NVML](https://developer.nvidia.com/nvidia-management-library-nvml) | NVIDIA GPU 指标 | 随 NVIDIA 驱动分发 |
| [.NET 10](https://github.com/dotnet/runtime) / WPF | 运行时与界面 | MIT |

本项目自身以 MIT 许可证发布，见 [LICENSE](LICENSE)。
LibreHardwareMonitorLib 以独立 NuGet 包形式引用，未修改其源码；其 MPL-2.0 义务由原项目承担。
