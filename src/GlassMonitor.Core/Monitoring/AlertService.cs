using System.Text.Json;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Monitoring;

public enum AlertLevel
{
    None,
    Warning,
    Danger,
}

public sealed record AlertState(
    MetricKind Kind,
    AlertLevel Level,
    double? Value,
    double Threshold,
    bool Blink,
    DateTime TimestampUtc);

/// <summary>
/// Phase 2 新增：多指标两级阈值告警。
///
/// - 预警/危险阈值来自配置；
/// - 只在等级变化时写日志，避免每秒刷屏；
/// - Silence 只抑制提醒（闪烁/日志），不删除阈值；
/// - 所有文件写入失败都静默，不影响监控主流程。
/// </summary>
public sealed class AlertService
{
    private readonly object _gate = new();
    private readonly Dictionary<MetricKind, AlertLevel> _levels = new();
    private readonly string _logDirectory;

    private AlertSettings _settings = new();

    public AlertService(string baseDirectory)
    {
        _logDirectory = Path.Combine(baseDirectory, "logs");
    }

    public bool IsSilenced
    {
        get
        {
            lock (_gate)
            {
                return _settings.Silence;
            }
        }
    }

    public IReadOnlyDictionary<MetricKind, AlertLevel> Levels
    {
        get
        {
            lock (_gate)
            {
                return new Dictionary<MetricKind, AlertLevel>(_levels);
            }
        }
    }

    public event Action<AlertState>? AlertRaised;

    public void UpdateSettings(AlertSettings settings)
    {
        lock (_gate)
        {
            _settings = new AlertSettings
            {
                Enabled = settings.Enabled,
                Silence = settings.Silence,
                BlinkByDefault = settings.BlinkByDefault,
                LogEnabled = settings.LogEnabled,
                Rules = settings.Rules
                    .Where(rule => rule is not null)
                    .Select(rule => new AlertRule
                    {
                        Kind = rule.Kind,
                        Enabled = rule.Enabled,
                        Warning = rule.Warning,
                        Danger = rule.Danger,
                        Blink = rule.Blink,
                    })
                    .ToList(),
            };

            _levels.Clear();
        }
    }

    public IReadOnlyDictionary<MetricKind, AlertLevel> Evaluate(
        IReadOnlyDictionary<MetricKind, double?> values)
    {
        List<AlertState> raised = new();

        lock (_gate)
        {
            var next = new Dictionary<MetricKind, AlertLevel>();

            if (!_settings.Enabled || _settings.Silence)
            {
                // 静默期间不产生颜色/闪烁/日志，但规则配置原样保留。
                _levels.Clear();
                return next;
            }

            foreach (var rule in _settings.Rules)
            {
                if (!rule.Enabled || !values.TryGetValue(rule.Kind, out var value) || !value.HasValue)
                {
                    continue;
                }

                var level = AlertLevel.None;
                var threshold = 0.0;

                if (rule.Danger > 0 && value.Value >= rule.Danger)
                {
                    level = AlertLevel.Danger;
                    threshold = rule.Danger;
                }
                else if (rule.Warning > 0 && value.Value >= rule.Warning)
                {
                    level = AlertLevel.Warning;
                    threshold = rule.Warning;
                }

                next[rule.Kind] = level;

                _levels.TryGetValue(rule.Kind, out var previous);
                if (level != AlertLevel.None && level != previous)
                {
                    raised.Add(new AlertState(
                        rule.Kind,
                        level,
                        value,
                        threshold,
                        rule.Blink && _settings.BlinkByDefault,
                        DateTime.UtcNow));
                }
            }

            _levels.Clear();
            foreach (var (kind, level) in next)
            {
                _levels[kind] = level;
            }
        }

        if (!_settings.Silence)
        {
            foreach (var alert in raised)
            {
                if (_settings.LogEnabled)
                {
                    WriteLog(alert);
                }

                AlertRaised?.Invoke(alert);
            }
        }

        return new Dictionary<MetricKind, AlertLevel>(_levels);
    }

    public bool ShouldBlink(MetricKind kind)
    {
        lock (_gate)
        {
            if (!_settings.Enabled || _settings.Silence)
            {
                return false;
            }

            var rule = _settings.Rules.FirstOrDefault(item => item.Kind == kind);
            return rule is { Blink: true } && _settings.BlinkByDefault;
        }
    }

    private void WriteLog(AlertState alert)
    {
        try
        {
            Directory.CreateDirectory(_logDirectory);
            var path = Path.Combine(_logDirectory, $"alerts-{DateTime.Now:yyyyMMdd}.jsonl");
            var line = JsonSerializer.Serialize(new
            {
                time = alert.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                metric = alert.Kind.ToString(),
                level = alert.Level.ToString(),
                value = alert.Value,
                threshold = alert.Threshold,
            });
            File.AppendAllText(path, line + Environment.NewLine);
        }
        catch
        {
            // 日志失败不影响告警显示。
        }
    }
}
