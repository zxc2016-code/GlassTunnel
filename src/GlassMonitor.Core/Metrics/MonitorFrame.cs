namespace GlassMonitor.Core.Metrics;

/// <summary>
/// 交给 UI 的一帧数据：当前快照 + 每个指标最近 N 个点的历史（用于曲线）。
/// 历史里可能包含 double.NaN，表示该时刻没有有效读数，曲线控件会跳过这些点。
/// </summary>
public sealed class MonitorFrame
{
    public MonitorFrame(
        HardwareSnapshot snapshot,
        IReadOnlyDictionary<MetricKind, double[]> history)
    {
        Snapshot = snapshot;
        History = history;
    }

    public HardwareSnapshot Snapshot { get; }

    public IReadOnlyDictionary<MetricKind, double[]> History { get; }

    public double[] HistoryOf(MetricKind kind) =>
        History.TryGetValue(kind, out var values) ? values : Array.Empty<double>();
}
