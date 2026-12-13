using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Providers;

namespace GlassMonitor.Core.Monitoring;

/// <summary>
/// 采样中枢：按优先级合并多个 Provider 的读数，统一做异常值过滤、写入历史环形缓冲区，
/// 最后生成不可变快照交给 UI。UI 与 Provider 之间不直接耦合。
/// </summary>
public sealed class SensorHub : IDisposable
{
    // Phase 2：曲线历史最长 5 分钟、最快 100ms，需要 3000 点。
    private const int HistoryCapacity = 3000;

    private readonly List<IHardwareProvider> _providers;
    private readonly List<ProviderState> _states = new();
    private readonly Dictionary<MetricKind, HistoryBuffer> _history = new();
    private readonly ValueSanitizer _sanitizer = new();
    private readonly object _gate = new();

    public SensorHub(IEnumerable<IHardwareProvider> providers)
    {
        _providers = providers.ToList();
        foreach (var definition in MetricCatalog.All)
        {
            _history[definition.Kind] = new HistoryBuffer(HistoryCapacity);
        }
    }

    public IReadOnlyList<ProviderState> Providers => _states;

    /// <summary>在后台线程调用一次。单个 Provider 失败不会影响其它数据源。</summary>
    public void Initialize()
    {
        lock (_gate)
        {
            _states.Clear();
            foreach (var provider in _providers)
            {
                try
                {
                    provider.Initialize();
                }
                catch
                {
                    // Provider 内部通常已捕获；这里只做最后一道保险，
                    // 失败后仍会记录 IsAvailable/LastError 供 UI 展示。
                }

                _states.Add(new ProviderState(provider.Name, provider.IsAvailable, provider.LastError));
            }
        }
    }

    /// <summary>读取一帧。只在采样线程调用；加锁用于防御未来多线程调用。</summary>
    public MonitorFrame Poll()
    {
        lock (_gate)
        {
            var timestamp = DateTime.UtcNow;
            var samples = new Dictionary<MetricKind, MetricSample>(MetricCatalog.All.Count);

            foreach (var provider in _providers)
            {
                if (!provider.IsAvailable)
                {
                    continue;
                }

                IReadOnlyDictionary<MetricKind, double> raw;
                try
                {
                    raw = provider.Poll();
                }
                catch
                {
                    continue;
                }

                foreach (var (kind, value) in raw)
                {
                    // 先注册的 Provider 优先；后来者只补缺口（例如 NVML 失败时用 LHM 的 GPU 数据）。
                    if (samples.ContainsKey(kind))
                    {
                        continue;
                    }

                    if (_sanitizer.TrySanitize(kind, value, out var clean))
                    {
                        samples[kind] = new MetricSample(kind, clean, provider.Name, timestamp);
                    }
                }
            }

            foreach (var definition in MetricCatalog.All)
            {
                _history[definition.Kind].Add(
                    samples.TryGetValue(definition.Kind, out var sample) ? sample.Value : double.NaN);
            }

            var snapshot = new HardwareSnapshot(timestamp, samples);
            var history = new Dictionary<MetricKind, double[]>(_history.Count);
            foreach (var (kind, buffer) in _history)
            {
                history[kind] = buffer.ToArray();
            }

            return new MonitorFrame(snapshot, history);
        }
    }

    public void Dispose()
    {
        for (var i = _providers.Count - 1; i >= 0; i--)
        {
            try
            {
                _providers[i].Dispose();
            }
            catch
            {
                // 退出阶段忽略清理异常。
            }
        }

        _providers.Clear();
    }
}
