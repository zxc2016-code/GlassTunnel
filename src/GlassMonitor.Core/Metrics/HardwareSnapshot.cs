namespace GlassMonitor.Core.Metrics;

/// <summary>
/// 某一采样时刻的不可变快照。缺失的指标不会出现哨兵值，而是直接不在字典里，
/// 这样 UI 可以明确显示 “--”，而不是把 0 误当作真实读数。
/// </summary>
public sealed class HardwareSnapshot
{
    private readonly IReadOnlyDictionary<MetricKind, MetricSample> _values;

    public HardwareSnapshot(
        DateTime timestampUtc,
        IReadOnlyDictionary<MetricKind, MetricSample> values)
    {
        TimestampUtc = timestampUtc;
        _values = values;
    }

    public DateTime TimestampUtc { get; }

    public IReadOnlyDictionary<MetricKind, MetricSample> Values => _values;

    public bool Has(MetricKind kind) => _values.ContainsKey(kind);

    public double? Get(MetricKind kind) =>
        _values.TryGetValue(kind, out var sample) ? sample.Value : null;

    public string? SourceOf(MetricKind kind) =>
        _values.TryGetValue(kind, out var sample) ? sample.Source : null;
}
