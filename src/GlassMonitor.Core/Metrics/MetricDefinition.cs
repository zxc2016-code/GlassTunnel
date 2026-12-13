namespace GlassMonitor.Core.Metrics;

/// <summary>指标所属分类，仅用于 UI 分组展示。</summary>
public enum MetricCategory
{
    Cpu,
    Gpu,
    Memory,
    Fan,
    FrameRate,
    Network,
    GameTime,
    System,
    Disk,
}

/// <summary>
/// 指标元数据：显示名、单位、合法范围、小数位。
/// 合法范围同时也是“异常值过滤”的第一道门槛（例如温度 -1、占用 200% 会被丢弃）。
/// </summary>
public sealed record MetricDefinition(
    MetricKind Kind,
    string DisplayName,
    string Unit,
    MetricCategory Category,
    double Min,
    double Max,
    int Decimals,
    double SpikeThreshold = 0)
{
    public bool IsTemperature =>
        Kind is MetricKind.CpuTemperature or MetricKind.GpuTemperature;

    /// <summary>是否启用“滑动中位数防尖刺”过滤。0 表示关闭。</summary>
    public bool HasSpikeFilter => SpikeThreshold > 0;
}
