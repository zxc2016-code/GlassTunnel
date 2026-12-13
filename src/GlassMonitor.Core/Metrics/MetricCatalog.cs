namespace GlassMonitor.Core.Metrics;

/// <summary>
/// 指标元数据的唯一来源。范围不是“猜测”，而是传感器可能输出的物理区间：
/// 低于/高于该区间的值一律视为驱动异常并丢弃，避免曲线被 -1、65535 之类的哨兵值污染。
/// </summary>
public static class MetricCatalog
{
    private static readonly IReadOnlyDictionary<MetricKind, MetricDefinition> Definitions =
        new Dictionary<MetricKind, MetricDefinition>
        {
            [MetricKind.CpuUsage] = new(MetricKind.CpuUsage, "CPU 使用率", "%", MetricCategory.Cpu, 0, 100, 0),
            [MetricKind.CpuTemperature] = new(MetricKind.CpuTemperature, "CPU 温度", "°C", MetricCategory.Cpu, 1, 115, 0, SpikeThreshold: 12),
            [MetricKind.CpuFanRpm] = new(MetricKind.CpuFanRpm, "CPU 风扇", "RPM", MetricCategory.Fan, 0, 8000, 0, SpikeThreshold: 1500),
            [MetricKind.SystemFanRpm] = new(MetricKind.SystemFanRpm, "系统风扇", "RPM", MetricCategory.Fan, 0, 8000, 0, SpikeThreshold: 1500),

            [MetricKind.GpuUsage] = new(MetricKind.GpuUsage, "GPU 使用率", "%", MetricCategory.Gpu, 0, 100, 0),
            [MetricKind.GpuTemperature] = new(MetricKind.GpuTemperature, "GPU 温度", "°C", MetricCategory.Gpu, 1, 110, 0, SpikeThreshold: 12),
            [MetricKind.GpuMemoryUsed] = new(MetricKind.GpuMemoryUsed, "显存占用", "MB", MetricCategory.Gpu, 0, 262_144, 0),
            [MetricKind.GpuMemoryTotal] = new(MetricKind.GpuMemoryTotal, "显存总量", "MB", MetricCategory.Gpu, 0, 262_144, 0),
            [MetricKind.GpuFanPercent] = new(MetricKind.GpuFanPercent, "GPU 风扇", "%", MetricCategory.Fan, 0, 100, 0, SpikeThreshold: 35),

            [MetricKind.MemoryUsed] = new(MetricKind.MemoryUsed, "内存占用", "MB", MetricCategory.Memory, 0, 4_194_304, 0),
            [MetricKind.MemoryTotal] = new(MetricKind.MemoryTotal, "内存总量", "MB", MetricCategory.Memory, 0, 4_194_304, 0),
            [MetricKind.MemoryUsage] = new(MetricKind.MemoryUsage, "内存使用率", "%", MetricCategory.Memory, 0, 100, 1),

            [MetricKind.FrameRate] = new(MetricKind.FrameRate, "帧率", "FPS", MetricCategory.FrameRate, 0, 2000, 1),
            [MetricKind.FrameTime] = new(MetricKind.FrameTime, "帧时间", "ms", MetricCategory.FrameRate, 0, 1000, 2),
            [MetricKind.AverageFps] = new(MetricKind.AverageFps, "平均帧", "FPS", MetricCategory.FrameRate, 0, 2000, 1),
            [MetricKind.MinFps] = new(MetricKind.MinFps, "最低帧", "FPS", MetricCategory.FrameRate, 0, 2000, 1),
            [MetricKind.OnePercentLow] = new(MetricKind.OnePercentLow, "1% Low", "FPS", MetricCategory.FrameRate, 0, 2000, 1),
            [MetricKind.ZeroPointOnePercentLow] = new(MetricKind.ZeroPointOnePercentLow, "0.1% Low", "FPS", MetricCategory.FrameRate, 0, 2000, 1),

            [MetricKind.NetworkLatency] = new(MetricKind.NetworkLatency, "网络延迟", "ms", MetricCategory.Network, 0, 5000, 0),
            [MetricKind.PacketLoss] = new(MetricKind.PacketLoss, "丢包率", "%", MetricCategory.Network, 0, 100, 1),
            [MetricKind.DownloadSpeed] = new(MetricKind.DownloadSpeed, "下载速度", "B/s", MetricCategory.Network, 0, 1_000_000_000, 0),
            [MetricKind.UploadSpeed] = new(MetricKind.UploadSpeed, "上传速度", "B/s", MetricCategory.Network, 0, 1_000_000_000, 0),

            [MetricKind.GameTime] = new(MetricKind.GameTime, "本次游戏时长", "s", MetricCategory.GameTime, 0, 86_400_000, 0),
            [MetricKind.TodayGameTime] = new(MetricKind.TodayGameTime, "今日游戏时长", "s", MetricCategory.GameTime, 0, 86_400_000, 0),
            [MetricKind.TotalGameTime] = new(MetricKind.TotalGameTime, "累计游戏时长", "s", MetricCategory.GameTime, 0, 86_400_000, 0),

            [MetricKind.BatteryPercent] = new(MetricKind.BatteryPercent, "电池电量", "%", MetricCategory.System, 0, 100, 0),
            [MetricKind.BatteryCharging] = new(MetricKind.BatteryCharging, "充电状态", "", MetricCategory.System, 0, 1, 0),
            [MetricKind.BatteryRuntimeRemaining] = new(MetricKind.BatteryRuntimeRemaining, "剩余续航", "min", MetricCategory.System, 0, 60_000, 0),
            [MetricKind.DiskUsage] = new(MetricKind.DiskUsage, "磁盘占用", "%", MetricCategory.Disk, 0, 100, 0),
            [MetricKind.DiskUsed] = new(MetricKind.DiskUsed, "磁盘已用", "GB", MetricCategory.Disk, 0, 1_000_000, 1),
            [MetricKind.DiskFree] = new(MetricKind.DiskFree, "磁盘剩余", "GB", MetricCategory.Disk, 0, 1_000_000, 1),
            [MetricKind.DiskReadSpeed] = new(MetricKind.DiskReadSpeed, "磁盘读取", "B/s", MetricCategory.Disk, 0, 10_000_000_000, 0),
            [MetricKind.DiskWriteSpeed] = new(MetricKind.DiskWriteSpeed, "磁盘写入", "B/s", MetricCategory.Disk, 0, 10_000_000_000, 0),

            [MetricKind.AudioVolume] = new(MetricKind.AudioVolume, "主音量", "%", MetricCategory.System, 0, 100, 0),
            [MetricKind.AudioMuted] = new(MetricKind.AudioMuted, "静音状态", "", MetricCategory.System, 0, 1, 0),

            [MetricKind.JavaMemoryUsed] = new(MetricKind.JavaMemoryUsed, "Java 内存占用", "MB", MetricCategory.Memory, 0, 4_194_304, 0),
            [MetricKind.JavaMemoryRemaining] = new(MetricKind.JavaMemoryRemaining, "Java 可用内存", "MB", MetricCategory.Memory, 0, 4_194_304, 0),
            [MetricKind.MinecraftServerPing] = new(MetricKind.MinecraftServerPing, "MC 服务器延迟", "ms", MetricCategory.Network, 0, 5000, 0),
        };

    public static IReadOnlyCollection<MetricDefinition> All => Definitions.Values.ToArray();

    public static MetricDefinition Get(MetricKind kind) =>
        Definitions.TryGetValue(kind, out var definition)
            ? definition
            : throw new ArgumentOutOfRangeException(nameof(kind), kind, "未登记的指标类型");
}
