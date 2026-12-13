using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Monitoring;
using GlassMonitor.Core.Providers;

namespace GlassMonitor.Probe;

/// <summary>
/// 无硬件依赖的自检：异常值过滤、历史缓冲、Provider 优先级合并。
/// 运行：GlassMonitor.Probe.exe --selftest
/// </summary>
internal static class SelfTest
{
    public static int Run()
    {
        var passed = 0;
        var failed = 0;

        void Check(bool condition, string name)
        {
            if (condition)
            {
                passed++;
                Console.WriteLine($"  [PASS] {name}");
            }
            else
            {
                failed++;
                Console.WriteLine($"  [FAIL] {name}");
            }
        }

        Console.WriteLine("=== Glass Monitor 自检 ===");

        var sanitizer = new ValueSanitizer();

        Check(!sanitizer.TrySanitize(MetricKind.CpuTemperature, -5, out _),
            "负数温度被拒绝");
        Check(!sanitizer.TrySanitize(MetricKind.CpuUsage, 150, out _),
            "150% 使用率被拒绝");
        Check(!sanitizer.TrySanitize(MetricKind.GpuTemperature, double.NaN, out _),
            "NaN 被拒绝");

        double clean = 0;
        var spikeRejected = true;
        foreach (var value in new[] { 50.0, 51.0, 50.0, 99.0 })
        {
            sanitizer.TrySanitize(MetricKind.CpuTemperature, value, out clean);
        }

        spikeRejected = Math.Abs(clean - 50) < 0.6;
        Check(spikeRejected, "单帧 99°C 尖刺被中位数压制");

        var history = new HistoryBuffer(3);
        history.Add(1);
        history.Add(2);
        history.Add(3);
        history.Add(4);
        var points = history.ToArray();
        Check(points.Length == 3 && points[0] == 2 && points[1] == 3 && points[2] == 4,
            "HistoryBuffer 环形覆盖顺序正确");

        using var hub = new SensorHub(new IHardwareProvider[]
        {
            new FakeProvider("高优先级", new Dictionary<MetricKind, double>
            {
                [MetricKind.CpuUsage] = 10,
            }),
            new FakeProvider("低优先级", new Dictionary<MetricKind, double>
            {
                [MetricKind.CpuUsage] = 90,
                [MetricKind.GpuTemperature] = 40,
            }),
        });
        hub.Initialize();
        var frame = hub.Poll();
        Check(frame.Snapshot.Get(MetricKind.CpuUsage) == 10,
            "重复指标采用先注册 Provider 的值");
        Check(frame.Snapshot.SourceOf(MetricKind.CpuUsage) == "高优先级",
            "指标来源标记正确");
        Check(frame.Snapshot.Get(MetricKind.GpuTemperature) == 40,
            "后续 Provider 可以补缺口");
        Check(frame.Snapshot.Get(MetricKind.MemoryUsage) is null,
            "缺失指标不会生成 0 哨兵值");

        Console.WriteLine($"=== 自检结束：PASS {passed} / FAIL {failed} ===");
        return failed == 0 ? 0 : 1;
    }

    private sealed class FakeProvider : IHardwareProvider
    {
        private readonly IReadOnlyDictionary<MetricKind, double> _values;

        public FakeProvider(string name, IReadOnlyDictionary<MetricKind, double> values)
        {
            Name = name;
            _values = values;
        }

        public string Name { get; }

        public bool IsAvailable { get; private set; }

        public string? LastError => null;

        public void Initialize() => IsAvailable = true;

        public IReadOnlyDictionary<MetricKind, double> Poll() => _values;

        public void Dispose()
        {
        }
    }
}
