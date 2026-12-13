namespace GlassMonitor.Core.Metrics;

/// <summary>
/// 异常值过滤器。
/// 1) 丢弃 NaN / Infinity / 超出物理范围的值（驱动偶发的 -1、65535、0 温度等）。
/// 2) 对温度和转速再做一次“滑动中位数防尖刺”：单帧跳变超过阈值时，用最近 5 帧的
///    中位数替代。它只压制单帧毛刺，不会改变持续的真实变化。
/// </summary>
public sealed class ValueSanitizer
{
    private const int SpikeWindow = 5;
    private readonly Dictionary<MetricKind, Queue<double>> _windows = new();

    public bool TrySanitize(MetricKind kind, double raw, out double clean)
    {
        clean = 0;

        if (double.IsNaN(raw) || double.IsInfinity(raw))
        {
            return false;
        }

        var definition = MetricCatalog.Get(kind);
        if (raw < definition.Min || raw > definition.Max)
        {
            return false;
        }

        // 温度传感器在驱动刚初始化时常见 0，不能当作真实的 0°C。
        if (definition.IsTemperature && raw <= 0.1)
        {
            return false;
        }

        var window = GetWindow(kind);

        if (definition.HasSpikeFilter && window.Count >= 3)
        {
            var median = Median(window);
            if (Math.Abs(raw - median) > definition.SpikeThreshold)
            {
                // 采用中位数保持曲线连续，同时把中位数写回窗口，避免窗口被毛刺拖偏。
                clean = Math.Round(median, definition.Decimals, MidpointRounding.AwayFromZero);
                Push(window, clean);
                return true;
            }
        }

        clean = Math.Round(raw, definition.Decimals, MidpointRounding.AwayFromZero);
        if (definition.HasSpikeFilter)
        {
            Push(window, clean);
        }

        return true;
    }

    private Queue<double> GetWindow(MetricKind kind)
    {
        if (!_windows.TryGetValue(kind, out var window))
        {
            window = new Queue<double>(SpikeWindow);
            _windows[kind] = window;
        }

        return window;
    }

    private static void Push(Queue<double> window, double value)
    {
        window.Enqueue(value);
        while (window.Count > SpikeWindow)
        {
            window.Dequeue();
        }
    }

    private static double Median(Queue<double> window)
    {
        var values = window.ToArray();
        Array.Sort(values);
        var middle = values.Length / 2;
        return values.Length % 2 == 0
            ? (values[middle - 1] + values[middle]) / 2.0
            : values[middle];
    }
}
