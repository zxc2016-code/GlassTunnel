namespace GlassMonitor.Core.Metrics;

/// <summary>一次成功采集到的指标值，带来源名称，便于 UI 显示/排障。</summary>
public readonly record struct MetricSample(
    MetricKind Kind,
    double Value,
    string Source,
    DateTime TimestampUtc);
