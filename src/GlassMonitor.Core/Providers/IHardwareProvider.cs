using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Providers;

/// <summary>
/// 硬件数据源抽象。每个 Provider 只负责“产生原始读数”，
/// 异常值过滤、历史曲线、UI 展示都由上层统一处理。
///
/// 新增数据源（例如 ADLX、Intel IGCL、ETW FPS）时：
///   1. 实现本接口；
///   2. 在 SensorHub 构造时按优先级注册；
///   3. 相同指标由先注册的 Provider 优先，后续 Provider 作为兜底。
/// </summary>
public interface IHardwareProvider : IDisposable
{
    /// <summary>展示用名称，例如 “NVML (NVIDIA)”。</summary>
    string Name { get; }

    /// <summary>初始化成功且当前可用。</summary>
    bool IsAvailable { get; }

    /// <summary>最近一次失败原因；成功时为 null。</summary>
    string? LastError { get; }

    /// <summary>可能耗时（加载驱动、枚举设备），应在后台线程调用一次。</summary>
    void Initialize();

    /// <summary>读取一次原始数据；不可用时返回空字典，异常由 SensorHub 捕获。</summary>
    IReadOnlyDictionary<MetricKind, double> Poll();
}
