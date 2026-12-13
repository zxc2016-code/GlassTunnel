using System.Globalization;
using System.Text;
using System.Text.Json;
using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Monitoring;

public sealed record TelemetrySample(
    DateTime TimestampLocal,
    IReadOnlyDictionary<MetricKind, double?> Values);

/// <summary>
/// Phase 2 新增：监控日志缓存与 CSV 导出。
///
/// 每个刷新周期记录一行；内存保留最近 20000 行，后台每 2 秒把新增行追加到
/// telemetry-cache.jsonl。即使程序异常退出，也最多丢 2 秒。
/// CSV 导出包含全部指标列（含延迟、网速、游戏时长）。
/// </summary>
public sealed class TelemetryLogService : IDisposable
{
    private const int MaxSamples = 20_000;

    private readonly object _gate = new();
    private readonly List<TelemetrySample> _samples = new();
    private readonly List<TelemetrySample> _pending = new();
    private readonly string _cachePath;
    private readonly Timer _flushTimer;

    public TelemetryLogService(string baseDirectory)
    {
        var directory = baseDirectory;
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch
        {
            // 受限令牌/只读目录：退回临时目录，保证监控主流程不崩。
            directory = Path.Combine(Path.GetTempPath(), "GlassMonitor");
            try
            {
                Directory.CreateDirectory(directory);
            }
            catch
            {
                // 仍然失败时只在内存中保留，Flush 会静默跳过。
            }
        }

        _cachePath = Path.Combine(directory, "telemetry-cache.jsonl");
        _flushTimer = new Timer(_ => Flush(), null, 2000, 2000);
    }

    public string CachePath => _cachePath;

    public int SampleCount
    {
        get
        {
            lock (_gate)
            {
                return _samples.Count;
            }
        }
    }

    public void Add(TelemetrySample sample)
    {
        lock (_gate)
        {
            _samples.Add(sample);
            _pending.Add(sample);

            if (_samples.Count > MaxSamples)
            {
                _samples.RemoveRange(0, _samples.Count - MaxSamples);
            }
        }
    }

    public void Flush()
    {
        try
        {
            TelemetrySample[] pending;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    return;
                }

                pending = _pending.ToArray();
                _pending.Clear();
            }

            var lines = pending.Select(sample => JsonSerializer.Serialize(new
            {
                time = sample.TimestampLocal.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                values = sample.Values.ToDictionary(
                    item => item.Key.ToString(),
                    item => item.Value),
            }));

            File.AppendAllLines(_cachePath, lines);
        }
        catch
        {
            // 缓存写入失败不影响监控；下一次 flush 会再试。
        }
    }

    public void ExportCsv(string path)
    {
        var definitions = MetricCatalog.All.OrderBy(item => item.Kind).ToArray();

        var builder = new StringBuilder();
        builder.Append("Time");
        foreach (var definition in definitions)
        {
            builder.Append(',').Append(definition.Kind);
        }

        builder.AppendLine();

        TelemetrySample[] samples;
        lock (_gate)
        {
            samples = _samples.ToArray();
        }

        foreach (var sample in samples)
        {
            builder.Append(sample.TimestampLocal.ToString("yyyy-MM-dd HH:mm:ss.fff"));
            foreach (var definition in definitions)
            {
                builder.Append(',');
                if (sample.Values.TryGetValue(definition.Kind, out var value) && value.HasValue)
                {
                    builder.Append(value.Value.ToString("F3", CultureInfo.InvariantCulture));
                }
            }

            builder.AppendLine();
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public void Clear()
    {
        lock (_gate)
        {
            _samples.Clear();
            _pending.Clear();
        }

        Flush();
    }

    public void Dispose()
    {
        _flushTimer.Dispose();
        Flush();
    }
}
