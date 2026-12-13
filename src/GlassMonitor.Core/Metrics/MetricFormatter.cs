using System.Globalization;

namespace GlassMonitor.Core.Metrics;

public enum TemperatureUnit
{
    Celsius,
    Fahrenheit,
}

/// <summary>
/// Phase 2 新增：HUD / 图表 / 日志共用的单位格式化。
/// 不依赖 WPF，方便探针和单元测试复用。
/// </summary>
public static class MetricFormatter
{
    public static (string Value, string Unit) Format(
        MetricKind kind,
        double? value,
        TemperatureUnit temperatureUnit = TemperatureUnit.Celsius,
        bool showUnit = true)
    {
        if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
        {
            return ("--", showUnit ? UnitOf(kind, temperatureUnit) : string.Empty);
        }

        var raw = value.Value;
        var definition = MetricCatalog.Get(kind);

        return kind switch
        {
            MetricKind.CpuTemperature or MetricKind.GpuTemperature =>
                FormatTemperature(raw, temperatureUnit, showUnit),

            MetricKind.MemoryUsed or MetricKind.MemoryTotal
                or MetricKind.JavaMemoryUsed or MetricKind.JavaMemoryRemaining =>
                FormatMegabytes(raw, showUnit),

            MetricKind.GpuMemoryUsed or MetricKind.GpuMemoryTotal =>
                FormatMegabytes(raw, showUnit),

            MetricKind.DownloadSpeed or MetricKind.UploadSpeed
                or MetricKind.DiskReadSpeed or MetricKind.DiskWriteSpeed =>
                FormatBytesPerSecond(raw, showUnit),

            MetricKind.GameTime or MetricKind.TodayGameTime or MetricKind.TotalGameTime =>
                (FormatDuration(raw), showUnit ? "hh:mm:ss" : string.Empty),

            MetricKind.FrameRate or MetricKind.AverageFps or MetricKind.MinFps
                or MetricKind.OnePercentLow or MetricKind.ZeroPointOnePercentLow =>
                (raw.ToString("F1", CultureInfo.InvariantCulture), showUnit ? "FPS" : string.Empty),

            MetricKind.FrameTime =>
                (raw.ToString("F2", CultureInfo.InvariantCulture), showUnit ? "ms" : string.Empty),

            MetricKind.NetworkLatency or MetricKind.MinecraftServerPing =>
                (raw.ToString("F0", CultureInfo.InvariantCulture), showUnit ? "ms" : string.Empty),

            MetricKind.PacketLoss =>
                (raw.ToString("F1", CultureInfo.InvariantCulture), showUnit ? "%" : string.Empty),

            MetricKind.BatteryCharging =>
                (raw >= 1 ? "充电" : "放电", string.Empty),

            MetricKind.AudioMuted =>
                (raw >= 1 ? "静音" : "有声", string.Empty),

            MetricKind.BatteryRuntimeRemaining =>
                (raw.ToString("F0", CultureInfo.InvariantCulture), showUnit ? "min" : string.Empty),

            _ => (raw.ToString("F" + definition.Decimals, CultureInfo.InvariantCulture),
                showUnit ? definition.Unit : string.Empty),
        };
    }

    public static string UnitOf(MetricKind kind, TemperatureUnit temperatureUnit = TemperatureUnit.Celsius) =>
        kind switch
        {
            MetricKind.CpuTemperature or MetricKind.GpuTemperature =>
                temperatureUnit == TemperatureUnit.Celsius ? "°C" : "°F",
            MetricKind.MemoryUsed or MetricKind.MemoryTotal
                or MetricKind.JavaMemoryUsed or MetricKind.JavaMemoryRemaining
                or MetricKind.GpuMemoryUsed or MetricKind.GpuMemoryTotal => "GB",
            MetricKind.DownloadSpeed or MetricKind.UploadSpeed => "B/s",
            MetricKind.GameTime or MetricKind.TodayGameTime or MetricKind.TotalGameTime => "hh:mm:ss",
            MetricKind.FrameRate or MetricKind.AverageFps or MetricKind.MinFps
                or MetricKind.OnePercentLow or MetricKind.ZeroPointOnePercentLow => "FPS",
            MetricKind.FrameTime => "ms",
            MetricKind.NetworkLatency => "ms",
            MetricKind.PacketLoss => "%",
            _ => MetricCatalog.Get(kind).Unit,
        };

    public static string FormatDuration(double seconds, bool includeHours = true)
    {
        if (double.IsNaN(seconds) || seconds < 0)
        {
            return "--:--";
        }

        var total = (long)Math.Round(seconds);
        var hours = total / 3600;
        var minutes = total % 3600 / 60;
        var secs = total % 60;

        return includeHours
            ? $"{hours:00}:{minutes:00}:{secs:00}"
            : $"{minutes:00}:{secs:00}";
    }

    private static (string, string) FormatTemperature(
        double celsius,
        TemperatureUnit unit,
        bool showUnit)
    {
        var value = unit == TemperatureUnit.Celsius
            ? celsius
            : celsius * 9.0 / 5.0 + 32.0;

        var suffix = showUnit
            ? unit == TemperatureUnit.Celsius ? "°C" : "°F"
            : string.Empty;

        return (value.ToString("F0", CultureInfo.InvariantCulture), suffix);
    }

    private static (string, string) FormatMegabytes(double megabytes, bool showUnit)
    {
        if (megabytes >= 1024)
        {
            return ((megabytes / 1024.0).ToString("F1", CultureInfo.InvariantCulture),
                showUnit ? "GB" : string.Empty);
        }

        return (megabytes.ToString("F0", CultureInfo.InvariantCulture),
            showUnit ? "MB" : string.Empty);
    }

    private static (string, string) FormatBytesPerSecond(double bytesPerSecond, bool showUnit)
    {
        var value = Math.Max(0, bytesPerSecond);
        string text;
        string unit;

        if (value >= 1024 * 1024)
        {
            text = (value / 1024 / 1024).ToString("F1", CultureInfo.InvariantCulture);
            unit = "MB/s";
        }
        else if (value >= 1024)
        {
            text = (value / 1024).ToString("F1", CultureInfo.InvariantCulture);
            unit = "KB/s";
        }
        else
        {
            text = value.ToString("F0", CultureInfo.InvariantCulture);
            unit = "B/s";
        }

        return (text, showUnit ? unit : string.Empty);
    }
}
